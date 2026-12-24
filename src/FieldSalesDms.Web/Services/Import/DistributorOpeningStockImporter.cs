using FieldSalesDms.Web.Data;
using FieldSalesDms.Web.Domain;
using Microsoft.EntityFrameworkCore;

namespace FieldSalesDms.Web.Services.Import;

/// <summary>Tồn đầu tại nhà phân phối (BR-184 bước 6). Mỗi dòng một nhà phân phối.</summary>
public class DistributorOpeningStockImporter(AppDbContext db, ScopeService scope, DistributorService distributors, IClock clock) : IRowImporter
{
    public ImportKind Kind => ImportKind.DistributorOpeningStock;
    public bool HasProductColumns => true;

    public IReadOnlyList<ImportField> Fields { get; } =
    [
        new("Distributor", "Nhà phân phối", "Bắt buộc. Đúng tên trong sổ nhà phân phối.", "Đại lý Hoàng Long", "npp", "tên nhà phân phối", "đại lý"),
        new("Date", "Ngày kiểm", "Bắt buộc. Số bao còn lúc cuối ngày này.", "30/11/2026", "ngày"),
    ];

    public async Task CheckAsync(UserScope s, ImportBatch batch)
    {
        var today = clock.BusinessDate(clock.UtcNow);
        var byName = (await scope.Distributors(s).AsNoTracking().ToListAsync()).ToLookup(d => TextSearch.Fold(d.Name));
        var old = (await db.DistributorOpeningStocks.Select(x => new { x.DistributorId, x.AsOf }).Distinct().ToListAsync()).Select(x => (x.DistributorId, x.AsOf)).ToHashSet();
        var seen = new Dictionary<(int, DateOnly), int>();
        foreach (var r in batch.Rows)
        {
            var date = ExcelSheetReader.Date(r.Get("Date"));
            if (date is null) r.Review("Ngày kiểm chưa đúng");
            else if (date > today) r.Error("Ngày kiểm không được sau hôm nay.");
            if (batch.Columns.All(c => c.Confirmed) && ImportService.Quantities(batch, r).Count == 0) r.Review("Chưa có số bao của sản phẩm nào");
            if (r.FindByName(byName, "Distributor", "nhà phân phối") is not { } d) continue;
            r.Ids["DistributorId"] = d.Id;
            if (date is not { } day) continue;
            if (!seen.TryAdd((d.Id, day), r.No)) r.Error($"Trùng nhà phân phối và ngày với dòng {seen[(d.Id, day)]}");
            else if (old.Contains((d.Id, day))) r.Duplicate("Đã có tồn đầu ngày này, nhập thì ghi đè số bao");
        }
    }

    public async Task<int> CommitAsync(UserScope s, ImportBatch batch, IReadOnlyList<ImportRow> rows)
    {
        foreach (var r in rows)
            if (await distributors.SetOpeningStockAsync(s, r.Ids["DistributorId"], ExcelSheetReader.Date(r.Get("Date")), ImportService.Quantities(batch, r).ToDictionary(x => x.ProductId, x => x.Quantity)) is { } error)
                throw new ImportFileException($"Dòng {r.No}: {error}");
        return rows.Count;
    }
}
