namespace FieldSalesDms.Web.Domain;

/// <summary>Số liệu từ sổ cũ (BR-152): chỉ làm nền cho thói quen mua, không tính doanh số, KPI, tồn.</summary>
public class LegacyMonthlySale
{
    public int Id { get; set; }
    public int OutletId { get; set; }
    public Outlet Outlet { get; set; } = null!;
    /// <summary>Ngày 1 của tháng.</summary>
    public DateOnly Month { get; set; }
    public int ProductId { get; set; }
    public int Quantity { get; set; }
    public int VisitCount { get; set; }
    public int ImportBatchId { get; set; }
}
