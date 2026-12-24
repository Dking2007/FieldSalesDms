using FieldSalesDms.Web.Domain;
using Microsoft.EntityFrameworkCore;

namespace FieldSalesDms.Web.Services.Import;

/// <summary>Nhà phân phối (BR-184 bước 2). Nạp xong vẫn ở Đang đăng ký, duyệt từng nơi như đăng ký tay (BR-187).</summary>
public class DistributorImporter(ScopeService scope, DistributorService distributors) : IRowImporter
{
    public ImportKind Kind => ImportKind.Distributors;

    public IReadOnlyList<ImportField> Fields { get; } =
    [
        new("Name", "Nhà phân phối", "Bắt buộc.", "Đại lý Hoàng Long", "tên nhà phân phối", "npp", "tên", "đại lý"),
        new("Branch", "Phân hiệu", "Bắt buộc. Đúng tên trong danh mục, tỉnh lấy theo phân hiệu.", "Phân hiệu Lạng Sơn"),
        new("Address", "Địa chỉ kho", "Không bắt buộc.", "Chợ Trung tâm", "địa chỉ"),
        new("Contact", "Người liên hệ", "Không bắt buộc.", "Nguyễn Văn Long"),
        new("Phone", "Điện thoại", "Cần có trước khi duyệt.", "0912 345 678", "sđt", "số điện thoại", "đt"),
        new("License", "Số giấy phép", "Cần có trước khi duyệt.", "12/GP-BCT", "giấy phép"),
        new("Expires", "Hết hạn", "Ngày hết hạn giấy phép, ngày/tháng/năm.", "31/12/2028", "ngày hết hạn", "giấy phép đến"),
    ];

    public async Task CheckAsync(UserScope s, ImportBatch batch)
    {
        var branches = (await scope.Branches(s).AsNoTracking().ToListAsync()).ToLookup(b => TextSearch.Fold(b.Name));
        var old = (await scope.Distributors(s).AsNoTracking().ToListAsync()).ToLookup(d => TextSearch.Fold(d.Name));
        var seen = new Dictionary<string, int>();
        foreach (var r in batch.Rows)
        {
            var key = TextSearch.Fold(r.Get("Name"));
            if (r.Get("Name").Length is 0 or > 100) r.Review("Tên nhà phân phối từ 1 đến 100 ký tự");
            else if (!seen.TryAdd(key, r.No)) r.Error($"Trùng tên với dòng {seen[key]}");
            if (old[key].FirstOrDefault() is { } d) { r.Ids["DistributorId"] = d.Id; r.Duplicate("Đã có nhà phân phối này, nhập thì chỉ điền chỗ còn trống"); }
            if (r.FindByName(branches, "Branch", "phân hiệu") is { } b) r.Ids["BranchId"] = b.Id;
            r.CheckPhone("Phone");
            if (r.Get("Expires") != "" && ExcelSheetReader.Date(r.Get("Expires")) is null) r.Review("Ngày hết hạn chưa đúng");
        }
    }

    public async Task<int> CommitAsync(UserScope s, ImportBatch batch, IReadOnlyList<ImportRow> rows)
    {
        foreach (var r in rows)
        {
            var d = r.Ids.TryGetValue("DistributorId", out var id) ? await distributors.FindAsync(s, id) : null;
            (await distributors.SaveAsync(s, new(d?.Id, d?.Name ?? r.Get("Name"), d?.BranchId ?? r.Ids["BranchId"], d?.Address ?? r.Get("Address"), d?.ContactName ?? r.Get("Contact"), d?.Phone ?? r.Get("Phone"),
                GeoPoint.Text(d?.Lat), GeoPoint.Text(d?.Lng), d?.LicenseNo ?? r.Get("License"), d?.LicenseExpiresOn ?? ExcelSheetReader.Date(r.Get("Expires")), d?.Note))).OrThrow(r);
        }
        return rows.Count;
    }
}
