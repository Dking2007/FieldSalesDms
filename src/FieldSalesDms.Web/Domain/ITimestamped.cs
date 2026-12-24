namespace FieldSalesDms.Web.Domain;

/// <summary>AuditInterceptor tự điền hai mốc này khi lưu, service không phải gán.</summary>
public interface ITimestamped
{
    DateTime CreatedAtUtc { get; set; }
    DateTime UpdatedAtUtc { get; set; }
}
