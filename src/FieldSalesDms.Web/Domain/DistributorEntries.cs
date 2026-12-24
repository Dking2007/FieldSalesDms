namespace FieldSalesDms.Web.Domain;

/// <summary>Phiếu công ty xuất cho nhà phân phối (BR-188).</summary>
public class DistributorShipment : IAudited
{
    public int Id { get; set; }
    public int DistributorId { get; set; }
    public Distributor Distributor { get; set; } = null!;
    public DateOnly ShippedOn { get; set; }
    /// <summary>Số phiếu xuất của công ty, không trùng trong cùng nhà phân phối.</summary>
    public string CompanyDocNo { get; set; } = "";
    public string? PhotoPath { get; set; }
    public Guid CreatedById { get; set; }
    public DateTime CreatedAtUtc { get; set; }
    public bool IsDeleted { get; set; }
    public DateTime? DeletedAtUtc { get; set; }
    public Guid? DeletedById { get; set; }
    public List<DistributorShipmentLine> Lines { get; } = [];

    string IAudited.AuditKey => CompanyDocNo;
}

public class DistributorShipmentLine : IAudited
{
    public int Id { get; set; }
    public int DistributorShipmentId { get; set; }
    public DistributorShipment DistributorShipment { get; set; } = null!;
    public int ProductId { get; set; }
    public Product Product { get; set; } = null!;
    public int Quantity { get; set; }

    string IAudited.AuditKey => $"{DistributorShipment?.CompanyDocNo}, {Product?.Name}";
}

/// <summary>Nhà phân phối báo đã bán ra trong một kỳ (BR-189). Bán 0 bao cũng là một báo cáo.</summary>
public class DistributorSalesReport : IAudited
{
    public int Id { get; set; }
    public int DistributorId { get; set; }
    public Distributor Distributor { get; set; } = null!;
    public DateOnly FromDate { get; set; }
    public DateOnly ToDate { get; set; }
    public DateOnly ReceivedOn { get; set; }
    public string? PhotoPath { get; set; }
    public Guid CreatedById { get; set; }
    public DateTime CreatedAtUtc { get; set; }
    public bool IsDeleted { get; set; }
    public DateTime? DeletedAtUtc { get; set; }
    public Guid? DeletedById { get; set; }
    public List<DistributorSalesReportLine> Lines { get; } = [];

    string IAudited.AuditKey => $"{Distributor?.Name}, {FromDate:dd/MM/yyyy} – {ToDate:dd/MM/yyyy}";
}

public class DistributorSalesReportLine : IAudited
{
    public int Id { get; set; }
    public int DistributorSalesReportId { get; set; }
    public DistributorSalesReport DistributorSalesReport { get; set; } = null!;
    public int ProductId { get; set; }
    public Product Product { get; set; } = null!;
    public int Quantity { get; set; }

    string IAudited.AuditKey => $"{DistributorSalesReport?.Distributor?.Name}, {Product?.Name}";
}
