namespace FieldSalesDms.Web.Domain;

public enum VisitResult { Sold, NotSold }

/// <summary>Tại chỗ (có GPS, giờ máy) hay nhập bù (chuyên viên chọn giờ, không GPS, BR-34).</summary>
public enum EntryMode { OnSite, Backfilled }

/// <summary>Saved: tính vào tồn và số liệu. NeedsFix: máy chủ giữ phiếu nhưng chưa tính (BR-185, BR-202).</summary>
public enum VisitStatus { Saved, NeedsFix }

/// <summary>Vì sao phiếu đang "cần sửa": thiếu tồn khi gửi từ hàng đợi, hoặc giờ lập rơi vào ngày đã chốt.</summary>
public enum NeedsFixReason { InsufficientStock, DayClosed }

/// <summary>Cờ để Giám sát xem (BR-16, 32, 33, 161, 201, 202). Chỉ gắn cờ, không chặn lưu. Nhãn tiếng Việt ở VisitFlagLabels.</summary>
[Flags]
public enum VisitFlags
{
    None = 0,
    FarFromOutlet = 1,
    NoGps = 2,
    OffPlan = 4,
    PhotoFallback = 8,
    PhotoDuplicate = 16,
    PhotoStale = 32,
    ClockSkew = 64,
    ImpossibleSpeed = 128,
    SameCoords = 256,
    OddAccuracy = 512,
    PhotoFarFromOutlet = 1024,
}

/// <summary>
/// Phiếu đơn: một lượt ghé điểm bán, có bán (kèm dòng hàng) hoặc không bán (kèm lý do) (BR-29..38).
/// ClientId sinh trên máy: gửi lại bao nhiêu lần cũng chỉ một phiếu (BR-199). Không xóa cứng, hủy = IsCancelled + lý do (BR-56).
/// </summary>
public class Visit : IAudited, ITimestamped, IRepOwned, IMonthLocked
{
    public int Id { get; set; }
    public Guid ClientId { get; set; }
    public string? DeviceId { get; set; }
    public Guid RepId { get; set; }
    public AppUser Rep { get; set; } = null!;
    public int OutletId { get; set; }
    public Outlet Outlet { get; set; } = null!;

    /// <summary>Lúc mở phiếu trên máy (BR-122), không sau VisitedAtUtc.</summary>
    public DateTime StartedAtUtc { get; set; }
    /// <summary>Giờ máy lúc lưu (tại chỗ) hoặc giờ chuyên viên chọn (nhập bù). Ngày nghiệp vụ tính từ cột này (BR-202).</summary>
    public DateTime VisitedAtUtc { get; set; }
    /// <summary>Giờ máy chủ nhận phiếu.</summary>
    public DateTime ReceivedAtUtc { get; set; }
    public DateOnly BusinessDate { get; set; }

    public VisitResult Result { get; set; }
    public int? NoSaleReasonId { get; set; }
    public NoSaleReason? NoSaleReason { get; set; }
    public string? Note { get; set; }

    public EntryMode EntryMode { get; set; }
    public double? Latitude { get; set; }
    public double? Longitude { get; set; }
    public double? AccuracyMeters { get; set; }
    public int? DistanceMeters { get; set; }

    public VisitFlags Flags { get; set; }
    public VisitStatus Status { get; set; }
    public NeedsFixReason? NeedsFixReason { get; set; }

    /// <summary>Ảnh hàng hoặc ảnh mặt tiền (BR-37, 161, 193). Giờ chụp, GPS, mã băm nằm trên Photo.</summary>
    public Guid? PhotoId { get; set; }
    public Photo? Photo { get; set; }
    /// <summary>Giải trình khi được yêu cầu (M7).</summary>
    public string? Explanation { get; set; }

    public bool IsCancelled { get; set; }
    public string? CancelReason { get; set; }
    public DateTime? CancelledAtUtc { get; set; }
    public Guid? CancelledById { get; set; }

    public decimal TotalAmount { get; set; }
    public DateTime CreatedAtUtc { get; set; }
    public DateTime UpdatedAtUtc { get; set; }
    public List<VisitLine> Lines { get; } = [];
    public List<VisitFeedback> Feedback { get; } = [];

    /// <summary>Lúc ghi nhật ký phiếu mới chưa có Id nên khóa dựa vào ClientId.</summary>
    public string AuditKey => Key(ClientId);

    public static string Key(Guid clientId) => "PD-" + clientId.ToString("N")[..8];

    DateOnly IMonthLocked.LockDate => BusinessDate;
}

/// <summary>Một sản phẩm bán trong phiếu đơn. Đơn giá chụp lại lúc lưu (BR-35).</summary>
public class VisitLine : IAudited
{
    public int Id { get; set; }
    public int VisitId { get; set; }
    public Visit Visit { get; set; } = null!;
    public int ProductId { get; set; }
    public Product Product { get; set; } = null!;
    /// <summary>Số bao, luôn lớn hơn 0.</summary>
    public int Quantity { get; set; }
    public decimal UnitPrice { get; set; }
    public decimal Amount { get; set; }

    string IAudited.AuditKey => $"{Visit?.ClientId:N}/{ProductId}";
}

public enum ProductFeedback { Interested, TooExpensive, NotAware, NoDemand }

/// <summary>Phản hồi về sản phẩm mới điểm bán không mua (BR-86). Không bắt buộc.</summary>
public class VisitFeedback
{
    public int Id { get; set; }
    public int VisitId { get; set; }
    public Visit Visit { get; set; } = null!;
    public int ProductId { get; set; }
    public ProductFeedback Feedback { get; set; }
}
