using System.Security.Claims;

namespace FieldSalesDms.Web.Services;

/// <summary>Người đang thao tác và lý do sửa, dùng cho nhật ký (BR-61). Một đối tượng cho mỗi lượt gọi.</summary>
public interface IAuditContext
{
    Guid? UserId { get; }
    string? Reason { get; set; }
}

public class HttpAuditContext(IHttpContextAccessor http) : IAuditContext
{
    public Guid? UserId =>
        Guid.TryParse(http.HttpContext?.User.FindFirstValue(ClaimTypes.NameIdentifier), out var id) ? id : null;

    public string? Reason { get; set; }
}
