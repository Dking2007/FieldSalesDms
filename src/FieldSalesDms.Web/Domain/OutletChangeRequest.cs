namespace FieldSalesDms.Web.Domain;

public enum ChangeRequestStatus { Pending, Approved, Rejected }

/// <summary>Edit: sửa thông tin; Close: báo đóng cửa, bắt buộc ảnh (BR-138).</summary>
public enum ChangeRequestKind { Edit, Close }

/// <summary>Đề xuất sửa thông tin điểm bán của chuyên viên; thông tin cũ giữ nguyên tới khi Giám sát duyệt (BR-57).</summary>
public class OutletChangeRequest : IAudited
{
    public int Id { get; set; }
    public int OutletId { get; set; }
    public Outlet Outlet { get; set; } = null!;
    public Guid RequestedById { get; set; }
    public DateTime RequestedAtUtc { get; set; }
    /// <summary>jsonb: {"Phone":{"Old":"…","New":"…"}}.</summary>
    public string Changes { get; set; } = "{}";
    public ChangeRequestKind Kind { get; set; }
    /// <summary>Ảnh chụp khi báo đóng cửa (Photo của chuyên viên, như Visit.PhotoId).</summary>
    public Guid? PhotoId { get; set; }
    /// <summary>Lý do chuyên viên ghi (báo đóng cửa).</summary>
    public string? Reason { get; set; }
    public ChangeRequestStatus Status { get; set; }
    public Guid? ReviewedById { get; set; }
    public DateTime? ReviewedAtUtc { get; set; }
    public string? ReviewNote { get; set; }

    string IAudited.AuditKey => $"DX-{OutletId}-{RequestedAtUtc:yyyyMMddHHmmss}";
}
