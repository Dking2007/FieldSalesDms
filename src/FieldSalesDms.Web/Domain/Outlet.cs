namespace FieldSalesDms.Web.Domain;

public enum OutletType { Wholesaler2, Grocery, Store }

/// <summary>Giai đoạn mua hàng (BR-130). Closed và Archived chỉ đặt tay.</summary>
public enum LifecycleStage { Prospect, New, Active, AtRisk, Dormant, Lost, Closed, Archived }
public enum OutletTier { None, Bronze, Silver, Gold, Diamond }
public enum Regularity { Regular, Irregular, Random }

/// <summary>Điểm bán. Văn phòng sửa phần liên hệ, vị trí, phân công; phần chỉ số do việc chạy đêm ghi (BR-103).</summary>
public class Outlet : IAudited, ITimestamped
{
    public int Id { get; set; }
    /// <summary>DB và 6 chữ số, lấy từ outlet_code_seq.</summary>
    public string Code { get; set; } = "";
    public string Name { get; set; } = "";
    public string? OwnerName { get; set; }
    public string? Phone { get; set; }
    public string? SecondaryPhone { get; set; }
    public string? Address { get; set; }
    public int CommuneId { get; set; }
    public Commune Commune { get; set; } = null!;
    public OutletType Type { get; set; } = OutletType.Grocery;
    public double? Latitude { get; set; }
    public double? Longitude { get; set; }
    public string? FrontPhotoPath { get; set; }
    /// <summary>Ảnh mặt tiền chụp trên điện thoại (Photo loại OutletFront hoặc ảnh phiếu đơn đầu tiên, BR-161).</summary>
    public Guid? FrontPhotoId { get; set; }
    public string? RetailLicenseNo { get; set; }
    public DateOnly? RetailLicenseExpiry { get; set; }
    public Guid? AssignedRepId { get; set; }
    public AppUser? AssignedRep { get; set; }

    public bool IsVerified { get; set; }
    public Guid? VerifiedById { get; set; }
    public DateTime? VerifiedAtUtc { get; set; }
    /// <summary>Đã gộp vào điểm khác (BR-57) thì không hiện ở đâu nữa.</summary>
    public int? MergedIntoId { get; set; }
    public string? ClosedReason { get; set; }
    public DateTime? ClosedAtUtc { get; set; }

    public LifecycleStage LifecycleStage { get; set; }
    public DateTime? FirstSaleAtUtc { get; set; }
    public DateTime? StageChangedAtUtc { get; set; }
    public LifecycleStage? PendingStage { get; set; }
    public DateTime? PendingSinceUtc { get; set; }
    public OutletTier Tier { get; set; }
    public decimal Revenue90d { get; set; }
    public DateTime? LastVisitAtUtc { get; set; }
    public DateTime? LastSaleAtUtc { get; set; }
    public int? OrderCycleDays { get; set; }
    public DateOnly? NextExpectedSaleAt { get; set; }
    public int? HealthScore { get; set; }
    public Regularity? Regularity { get; set; }
    /// <summary>Quay lại mua sau Ngủ đông hoặc Mất: hiện nhãn "Quay lại" tới ngày này (BR-132).</summary>
    public DateOnly? ComebackUntil { get; set; }
    /// <summary>Đã có sản phẩm đang MỚI nào chưa (job đêm ghi, nhãn "Chưa có sản phẩm mới").</summary>
    public bool HasCurrentNewProduct { get; set; }
    /// <summary>Ngày job đề xuất lưu trữ điểm Tiềm năng lâu không mua (BR-137).</summary>
    public DateOnly? ArchiveSuggestedOn { get; set; }
    /// <summary>Số lượt Không bán khi còn Tiềm năng (job đêm ghi, BR-137).</summary>
    public int UnsoldVisitCount { get; set; }

    /// <summary>AuditInterceptor tự tính mỗi lần lưu (BR-92).</summary>
    public string SearchText { get; set; } = "";
    public string? CustomFields { get; set; }
    public Guid? CreatedById { get; set; }
    /// <summary>Mã sinh trên máy khi chuyên viên thêm điểm (BR-199), duy nhất theo người tạo.</summary>
    public Guid? ClientId { get; set; }
    /// <summary>Chủ điểm đồng ý cho lưu thông tin (BR-207): lúc nào, ai ghi nhận, phiên bản nội dung đã đọc.</summary>
    public DateTime? OwnerConsentAtUtc { get; set; }
    public Guid? OwnerConsentById { get; set; }
    public string? OwnerConsentVersion { get; set; }
    public DateTime CreatedAtUtc { get; set; }
    public DateTime UpdatedAtUtc { get; set; }

    string IAudited.AuditKey => Code;
}
