using FieldSalesDms.Web.Data;
using FieldSalesDms.Web.Domain;
using Microsoft.EntityFrameworkCore;

namespace FieldSalesDms.Web.Services;

/// <summary>Một dòng phiếu công ty xuất (BR-188). Dựng bằng gán thuộc tính để EF dịch được phép chiếu.</summary>
public sealed record ShipFact
{
    public int ShipmentId { get; init; }
    public int DistributorId { get; init; }
    public int ProvinceId { get; init; }
    public int ProductId { get; init; }
    public DateOnly Date { get; init; }
    public string DocNo { get; init; } = "";
    public int Qty { get; init; }
}

/// <summary>Một dòng phiếu nhận hàng (BR-22). Tỉnh là tỉnh của nhà phân phối.</summary>
public sealed record ReceiptFact
{
    public int LineId { get; init; }
    public int ReceiptId { get; init; }
    public Guid RepId { get; init; }
    public int DistributorId { get; init; }
    public int WarehouseId { get; init; }
    public int ProvinceId { get; init; }
    public int ProductId { get; init; }
    public DateOnly Date { get; init; }
    public DateTime AtUtc { get; init; }
    public int Qty { get; init; }
}

/// <summary>Một dòng phiếu đơn có bán, đã vào sổ, chưa hủy (BR-21, BR-29). Tỉnh là tỉnh của điểm bán.</summary>
public sealed record SaleFact
{
    public int LineId { get; init; }
    public int VisitId { get; init; }
    public Guid RepId { get; init; }
    public int OutletId { get; init; }
    public int CommuneId { get; init; }
    public int ProvinceId { get; init; }
    public int ProductId { get; init; }
    public DateOnly Date { get; init; }
    public DateTime AtUtc { get; init; }
    public int Qty { get; init; }
    public decimal Amount { get; init; }
}

/// <summary>Một dòng báo cáo bán ra của nhà phân phối (BR-189), theo kỳ nhà phân phối báo.</summary>
public sealed record ReportFact
{
    public int ReportId { get; init; }
    public int DistributorId { get; init; }
    public int ProvinceId { get; init; }
    public int ProductId { get; init; }
    public DateOnly From { get; init; }
    public DateOnly To { get; init; }
    public int Qty { get; init; }
}

/// <summary>
/// Một nguồn số cho chuỗi hàng (BR-222): Chuỗi hàng, Truy xuất hàng, Báo cáo tùy chọn đều cộng từ đây, không ai tự viết lại câu truy vấn.
/// Công ty xuất và bán ra theo nhà phân phối trong phạm vi; chuyên viên nhập theo nhà phân phối trong phạm vi (như sổ nhà phân phối, BR-190);
/// chuyên viên bán theo chuyên viên trong phạm vi (BR-53).
/// </summary>
public class ChainFacts(AppDbContext db, ScopeService scope)
{
    public IQueryable<ShipFact> Shipments(UserScope s) =>
        from l in db.Set<DistributorShipmentLine>()
        where !l.DistributorShipment.IsDeleted && scope.Distributors(s).Any(d => d.Id == l.DistributorShipment.DistributorId)
        select new ShipFact
        {
            ShipmentId = l.DistributorShipmentId, DistributorId = l.DistributorShipment.DistributorId, ProvinceId = l.DistributorShipment.Distributor.ProvinceId,
            ProductId = l.ProductId, Date = l.DistributorShipment.ShippedOn, DocNo = l.DistributorShipment.CompanyDocNo, Qty = l.Quantity,
        };

    public IQueryable<ReportFact> Reports(UserScope s) =>
        from l in db.Set<DistributorSalesReportLine>()
        where !l.DistributorSalesReport.IsDeleted && scope.Distributors(s).Any(d => d.Id == l.DistributorSalesReport.DistributorId)
        select new ReportFact
        {
            ReportId = l.DistributorSalesReportId, DistributorId = l.DistributorSalesReport.DistributorId, ProvinceId = l.DistributorSalesReport.Distributor.ProvinceId,
            ProductId = l.ProductId, From = l.DistributorSalesReport.FromDate, To = l.DistributorSalesReport.ToDate, Qty = l.Quantity,
        };

    public IQueryable<ReceiptFact> Receipts(UserScope s) =>
        from l in db.StockReceiptLines
        where !l.StockReceipt.IsDeleted && scope.Distributors(s).Any(d => d.Id == l.StockReceipt.DistributorId)
        select new ReceiptFact
        {
            LineId = l.Id, ReceiptId = l.StockReceiptId, RepId = l.StockReceipt.RepId, DistributorId = l.StockReceipt.DistributorId,
            WarehouseId = l.StockReceipt.DistributorWarehouseId, ProvinceId = l.StockReceipt.Distributor.ProvinceId, ProductId = l.ProductId,
            Date = l.StockReceipt.BusinessDate, AtUtc = l.StockReceipt.ReceivedAtUtc, Qty = l.Quantity,
        };

    public IQueryable<SaleFact> Sales(UserScope s) =>
        from v in scope.ByRep(s, db.Visits)
        where !v.IsCancelled && v.Status == VisitStatus.Saved
        from l in v.Lines
        select new SaleFact
        {
            LineId = l.Id, VisitId = v.Id, RepId = v.RepId, OutletId = v.OutletId, CommuneId = v.Outlet.CommuneId, ProvinceId = v.Outlet.Commune.ProvinceId,
            ProductId = l.ProductId, Date = v.BusinessDate, AtUtc = v.VisitedAtUtc, Qty = l.Quantity, Amount = l.Amount,
        };

    /// <summary>Báo cáo bán ra nằm trọn trong [from, to] thì tính; nằm một phần thì không tính, chỉ đếm số báo cáo (câu hỏi mở 13, BR-183).</summary>
    public static bool Inside(ReportFact r, DateOnly from, DateOnly to) => r.From >= from && r.To <= to;

    public static bool Partial(ReportFact r, DateOnly from, DateOnly to) => r.From <= to && r.To >= from && !Inside(r, from, to);

    /// <summary>Dòng báo cáo chạm vào [from, to]; nơi gọi tách phần nằm trọn và phần nằm một phần bằng Inside / Partial.</summary>
    public Task<List<ReportFact>> ReportsTouchingAsync(UserScope s, DateOnly from, DateOnly to, int? provinceId = null, int? productId = null, int? distributorId = null) =>
        Reports(s).Where(r => r.From <= to && r.To >= from && (provinceId == null || r.ProvinceId == provinceId) && (productId == null || r.ProductId == productId)
            && (distributorId == null || r.DistributorId == distributorId)).ToListAsync();
}
