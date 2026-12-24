using FieldSalesDms.Web.Domain;
using Microsoft.EntityFrameworkCore;

namespace FieldSalesDms.Web.Services.Import;

/// <summary>Nhiều phiếu công ty xuất một lần (BR-188). Mỗi dòng là một phiếu.</summary>
public class ShipmentImporter(ScopeService scope, DistributorEntryService entries, IClock clock) : IRowImporter
{
    public ImportKind Kind => ImportKind.DistributorShipments;
    public bool HasProductColumns => true;

    public IReadOnlyList<ImportField> Fields { get; } =
    [
        new("Distributor", "Nhà phân phối", "Bắt buộc. Đúng tên trong sổ nhà phân phối.", "Đại lý Hoàng Long", "npp", "tên nhà phân phối", "đại lý"),
        new("Date", "Ngày xuất", "Bắt buộc, ngày/tháng/năm.", "14/12/2026", "ngày"),
        new("DocNo", "Số phiếu", "Bắt buộc. Số phiếu xuất của công ty.", "PX-2026-1184", "số phiếu xuất", "số chứng từ"),
    ];

    public async Task CheckAsync(UserScope s, ImportBatch batch)
    {
        var today = clock.BusinessDate(clock.UtcNow);
        var byName = (await scope.Distributors(s).AsNoTracking().ToListAsync()).ToLookup(d => TextSearch.Fold(d.Name));
        var old = (await entries.Shipments(s).Select(x => new { x.DistributorId, x.CompanyDocNo, x.ShippedOn }).ToListAsync()).ToDictionary(x => (x.DistributorId, x.CompanyDocNo.ToLower()), x => x.ShippedOn);
        var seen = new Dictionary<(int, string), int>();
        foreach (var r in batch.Rows)
        {
            var date = ExcelSheetReader.Date(r.Get("Date"));
            if (date is null) r.Review("Ngày xuất chưa đúng");
            else if (date > today) r.Error("Ngày xuất không được sau hôm nay.");
            if (r.Get("DocNo").Length is 0 or > 40) r.Review("Thiếu số phiếu, hoặc số phiếu dài quá 40 ký tự");
            if (batch.Columns.All(c => c.Confirmed) && ImportService.Quantities(batch, r).Count == 0) r.Review("Chưa có số bao của sản phẩm nào");
            if (r.FindByName(byName, "Distributor", "nhà phân phối") is not { } d) continue;
            if (d.Status != DistributorStatus.Active) r.Error("Chỉ nhà phân phối đang hoạt động mới được ghi số.");
            r.Ids["DistributorId"] = d.Id;
            var key = (d.Id, r.Get("DocNo").ToLower());
            if (old.TryGetValue(key, out var on)) r.Error($"Số phiếu {r.Get("DocNo")} đã ghi ngày {on:dd/MM/yyyy}.");
            else if (!seen.TryAdd(key, r.No)) r.Error($"Trùng số phiếu với dòng {seen[key]}");
        }
    }

    public async Task<int> CommitAsync(UserScope s, ImportBatch batch, IReadOnlyList<ImportRow> rows)
    {
        foreach (var r in rows)
            (await entries.SaveShipmentAsync(s, new(null, r.Ids["DistributorId"], ExcelSheetReader.Date(r.Get("Date")), r.Get("DocNo"), ImportService.Quantities(batch, r).ToDictionary(x => x.ProductId, x => x.Quantity)))).OrThrow(r);
        return rows.Count;
    }
}
