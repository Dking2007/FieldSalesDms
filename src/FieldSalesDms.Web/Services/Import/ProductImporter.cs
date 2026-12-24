using FieldSalesDms.Web.Data;
using FieldSalesDms.Web.Domain;
using Microsoft.EntityFrameworkCore;

namespace FieldSalesDms.Web.Services.Import;

/// <summary>Sản phẩm và giá (BR-184 bước 3). Mã đã có thì chỉ đổi giá, có nhật ký (BR-62).</summary>
public class ProductImporter(AppDbContext db, ProductService products) : IRowImporter
{
    public ImportKind Kind => ImportKind.Products;

    public IReadOnlyList<ImportField> Fields { get; } =
    [
        new("Code", "Mã sản phẩm", "Bắt buộc, không trùng.", "WSLIM", "mã", "mã sp"),
        new("Name", "Tên sản phẩm", "Bắt buộc với mã mới.", "Sản phẩm B", "tên", "tên sp", "sản phẩm"),
        new("ShortName", "Tên ngắn", "Tên cột trong báo cáo. Trống thì lấy tên sản phẩm.", "Sản phẩm B"),
        new("Aliases", "Tên gọi khác", "Tên trong sổ cũ, cách nhau bằng dấu chấm phẩy.", "Win slim; Sản phẩm B vàng"),
        new("Unit", "Đơn vị", "Trống thì là bao.", "bao", "đvt", "đơn vị tính"),
        new("PackSize", "Số bao một cây", "Trống thì là 10.", "10", "quy cách"),
        new("Price", "Giá một bao", "Số nguyên đồng. Bắt buộc với mã mới.", "12.000", "giá", "giá bán", "đơn giá"),
        new("Launch", "Ngày ra mắt", "Chỉ ghi với sản phẩm mới ra, ngày/tháng/năm.", "01/12/2026"),
    ];

    public async Task CheckAsync(UserScope s, ImportBatch batch)
    {
        var old = (await db.Products.AsNoTracking().ToListAsync()).ToDictionary(p => p.Code.ToLower());
        var seen = new Dictionary<string, int>();
        foreach (var r in batch.Rows)
        {
            var code = r.Get("Code").ToLower();
            if (code.Length is 0 or > 20) r.Review("Mã sản phẩm từ 1 đến 20 ký tự");
            else if (!seen.TryAdd(code, r.No)) r.Error($"Trùng mã với dòng {seen[code]}");
            var price = ExcelSheetReader.Whole(r.Get("Price"));
            if (price is -1 or > 100_000_000) r.Review($"Giá chưa đúng: {r.Get("Price")}");
            if (old.TryGetValue(code, out var p))
            {
                r.Ids["ProductId"] = p.Id;
                r.Duplicate(price is null || price == p.Price ? "Đã có mã này, giá không đổi" : $"Đã có mã này, nhập thì đổi giá từ {p.Price:N0} đ");
                continue;
            }
            if (r.Get("Name").Length is 0 or > 100) r.Review("Tên sản phẩm từ 1 đến 100 ký tự");
            if (price is null) r.Review("Chưa có giá");
            if (ExcelSheetReader.Whole(r.Get("PackSize")) is < 1) r.Review("Số bao một cây chưa đúng");
            if (r.Get("Launch") != "" && ExcelSheetReader.Date(r.Get("Launch")) is null) r.Review("Ngày ra mắt chưa đúng");
        }
    }

    public async Task<int> CommitAsync(UserScope s, ImportBatch batch, IReadOnlyList<ImportRow> rows)
    {
        var reason = "Nạp từ file " + batch.FileName;
        var order = await db.Products.MaxAsync(p => (int?)p.SortOrder) ?? 0;
        foreach (var r in rows)
        {
            var price = ExcelSheetReader.Whole(r.Get("Price"));
            if (r.Ids.TryGetValue("ProductId", out var id))
            {
                if (price is { } p && await products.UpdatePriceAsync(s, id, p, reason) is { } error) throw new ImportFileException($"Dòng {r.No}: {error}");
                continue;
            }
            (await products.SaveAsync(s, new(null, r.Get("Code"), r.Get("Name"), r.Get("ShortName"), r.Get("Aliases").Replace(';', '\n'), r.Get("Unit"), ExcelSheetReader.Whole(r.Get("PackSize")) ?? 10,
                price ?? 0, reason, false, ExcelSheetReader.Date(r.Get("Launch")), null, null, null, ++order, null))).OrThrow(r);
        }
        return rows.Count;
    }
}
