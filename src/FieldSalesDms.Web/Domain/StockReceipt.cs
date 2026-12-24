namespace FieldSalesDms.Web.Domain;

public enum ReceiptCheckStatus { Pending, Checked, NeedsSupplement }

/// <summary>
/// Phiếu nhận hàng chuyên viên lập khi lấy hàng ở kho nhà phân phối (BR-22). Lưu xong là cộng vào hàng trên tay (BR-21).
/// ClientId sinh trên máy trước khi gửi: gửi lại bao nhiêu lần cũng chỉ một phiếu (BR-199).
/// </summary>
public class StockReceipt : IAudited, ITimestamped, IRepOwned, IMonthLocked
{
    public int Id { get; set; }
    public Guid ClientId { get; set; }
    /// <summary>Mã máy gửi phiếu, để kiểm giờ máy đi lùi như phiếu đơn (BR-202).</summary>
    public string? DeviceId { get; set; }
    public Guid RepId { get; set; }
    public AppUser Rep { get; set; } = null!;
    public int DistributorId { get; set; }
    public Distributor Distributor { get; set; } = null!;
    public int DistributorWarehouseId { get; set; }
    public DistributorWarehouse DistributorWarehouse { get; set; } = null!;
    public DateTime ReceivedAtUtc { get; set; }
    public DateOnly BusinessDate { get; set; }
    public string? DocumentNo { get; set; }
    /// <summary>Ảnh phiếu xuất hoặc hóa đơn của nhà phân phối, bắt buộc.</summary>
    public Guid DocumentPhotoId { get; set; }
    public Photo DocumentPhoto { get; set; } = null!;
    public string? Note { get; set; }
    public ReceiptCheckStatus CheckStatus { get; set; } = ReceiptCheckStatus.Pending;
    public Guid? CheckedById { get; set; }
    public DateTime? CheckedAtUtc { get; set; }
    /// <summary>Bộ phận tổng hợp ghi cần bổ sung gì; chuyên viên thấy ở màn Hàng trên tay.</summary>
    public string? CheckNote { get; set; }
    public DateTime CreatedAtUtc { get; set; }
    public DateTime UpdatedAtUtc { get; set; }
    public bool IsDeleted { get; set; }
    public DateTime? DeletedAtUtc { get; set; }
    public Guid? DeletedById { get; set; }
    public List<StockReceiptLine> Lines { get; } = [];

    /// <summary>Lúc ghi nhật ký phiếu mới chưa có Id nên khóa dựa vào ClientId.</summary>
    public string AuditKey => Key(ClientId);

    public static string Key(Guid clientId) => "PN-" + clientId.ToString("N")[..8];

    DateOnly IMonthLocked.LockDate => BusinessDate;
}

public class StockReceiptLine : IAudited
{
    public int Id { get; set; }
    public int StockReceiptId { get; set; }
    public StockReceipt StockReceipt { get; set; } = null!;
    public int ProductId { get; set; }
    public Product Product { get; set; } = null!;
    /// <summary>Số bao, luôn lớn hơn 0.</summary>
    public int Quantity { get; set; }

    string IAudited.AuditKey => $"{StockReceipt?.ClientId:N}/{ProductId}";
}
