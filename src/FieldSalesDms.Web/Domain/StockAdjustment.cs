namespace FieldSalesDms.Web.Domain;

public enum AdjustmentReason { ReturnToDistributor, Damaged, CountCorrection, Other }

/// <summary>Phiếu điều chỉnh hàng trên tay do bộ phận tổng hợp lập, bắt buộc ghi lý do (BR-26).</summary>
public class StockAdjustment : IAudited, ITimestamped, IRepOwned, IMonthLocked
{
    public int Id { get; set; }
    public Guid ClientId { get; set; }
    public Guid RepId { get; set; }
    public AppUser Rep { get; set; } = null!;
    public DateTime AdjustedAtUtc { get; set; }
    public DateOnly BusinessDate { get; set; }
    public AdjustmentReason Reason { get; set; }
    public string Note { get; set; } = "";
    public Guid CreatedById { get; set; }
    /// <summary>Lập từ đối chiếu tháng (M7 thêm khóa ngoại).</summary>
    public int? MonthlySettlementId { get; set; }
    public DateTime CreatedAtUtc { get; set; }
    public DateTime UpdatedAtUtc { get; set; }
    public bool IsDeleted { get; set; }
    public DateTime? DeletedAtUtc { get; set; }
    public Guid? DeletedById { get; set; }
    public List<StockAdjustmentLine> Lines { get; } = [];

    public string AuditKey => "DC-" + ClientId.ToString("N")[..8];

    DateOnly IMonthLocked.LockDate => BusinessDate;
}

public class StockAdjustmentLine : IAudited
{
    public int Id { get; set; }
    public int StockAdjustmentId { get; set; }
    public StockAdjustment StockAdjustment { get; set; } = null!;
    public int ProductId { get; set; }
    public Product Product { get; set; } = null!;
    /// <summary>Số bao thêm (dương) hoặc bớt (âm), khác 0.</summary>
    public int Quantity { get; set; }

    string IAudited.AuditKey => $"{StockAdjustment?.ClientId:N}/{ProductId}";
}
