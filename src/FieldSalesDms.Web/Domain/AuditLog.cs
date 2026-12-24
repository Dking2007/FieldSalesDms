namespace FieldSalesDms.Web.Domain;

/// <summary>Nhật ký sửa đổi (BR-61): ai, lúc nào, giá trị cũ và mới, lý do. Chỉ thêm, không sửa, không xóa.</summary>
public class AuditLog
{
    public long Id { get; set; }
    public DateTime AtUtc { get; set; }
    public Guid? UserId { get; set; }
    public string Entity { get; set; } = "";
    public string Key { get; set; } = "";
    public AuditAction Action { get; set; }

    /// <summary>JSON các cột trước khi đổi; null khi thêm mới.</summary>
    public string? OldValues { get; set; }

    /// <summary>JSON các cột sau khi đổi; null khi xóa.</summary>
    public string? NewValues { get; set; }

    public string? Reason { get; set; }

    /// <summary>Mã băm SHA-256 (hex) của dòng liền trước theo Id; null ở dòng đầu. Trigger <c>audit_log_hash</c> điền, C# chỉ đọc.</summary>
    public string? PrevHash { get; private set; }

    /// <summary>SHA-256 (hex) của PrevHash và nội dung dòng này (fieldsales_audit_hash). Trigger điền khi thêm.</summary>
    public string? Hash { get; private set; }
}

public enum AuditAction
{
    Insert = 0,
    Update = 1,
    Delete = 2,
}
