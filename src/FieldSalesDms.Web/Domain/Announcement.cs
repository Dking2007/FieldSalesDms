namespace FieldSalesDms.Web.Domain;

public enum AnnouncementType { CompanyNews, NewProduct, PriceChange, Urgent }

/// <summary>"Hết hạn" (ExpiresAtUtc đã qua) và "Lưu trữ" (90 ngày sau hết hạn) là trạng thái tính, không lưu.</summary>
public enum AnnouncementStatus { Draft, Published }

/// <summary>
/// Thông báo văn phòng gửi chuyên viên (BR-80..84). Không có dòng AnnouncementBranch nào = toàn phòng.
/// Đã đăng thì không sửa nội dung, chỉ gỡ (ExpiresAtUtc = lúc gỡ). Không xóa cứng.
/// </summary>
public class Announcement : IAudited, ITimestamped
{
    public int Id { get; set; }
    public string Title { get; set; } = "";
    public string Body { get; set; } = "";
    /// <summary>Ảnh qua UploadService (thư mục notices), mở bằng /uploads/{path}.</summary>
    public string? ImagePath { get; set; }
    public AnnouncementType Type { get; set; }
    public int? ProductId { get; set; }
    public Product? Product { get; set; }
    public bool RequireAck { get; set; }
    public AnnouncementStatus Status { get; set; }
    public DateTime? PublishedAtUtc { get; set; }
    public DateTime? ExpiresAtUtc { get; set; }
    /// <summary>Phần mềm tự soạn khi đổi giá hoặc kích hoạt sản phẩm mới (BR-83, BR-84).</summary>
    public bool IsAutoDraft { get; set; }
    public Guid? CreatedById { get; set; }
    public DateTime CreatedAtUtc { get; set; }
    public DateTime UpdatedAtUtc { get; set; }
    public List<AnnouncementBranch> Branches { get; } = [];

    string IAudited.AuditKey => Title.Length > 100 ? Title[..100] : Title;
}

public class AnnouncementBranch
{
    public int AnnouncementId { get; set; }
    public int BranchId { get; set; }
}

/// <summary>Ai đã xem, đã xác nhận, lúc nào (BR-82). Một dòng mỗi người mỗi thông báo; ViewedAtUtc giữ lần xem đầu.</summary>
public class AnnouncementRead
{
    public int Id { get; set; }
    public int AnnouncementId { get; set; }
    public Guid UserId { get; set; }
    public DateTime ViewedAtUtc { get; set; }
    public DateTime? AcknowledgedAtUtc { get; set; }
}
