namespace FieldSalesDms.Web.Domain;

/// <summary>Đánh dấu entity mà mọi thêm/sửa/xóa phải ghi AuditLog (BR-61).</summary>
public interface IAudited
{
    /// <summary>Khóa hiện trong nhật ký, ví dụ khóa cấu hình hoặc mã phiếu.</summary>
    string AuditKey { get; }
}
