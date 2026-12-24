namespace FieldSalesDms.Web.Domain;

/// <summary>Quyền cấp thêm hoặc bớt đi cho riêng một người, đè lên bộ quyền của vai trò (BR-213).</summary>
public class UserPermission : IAudited
{
    public int Id { get; set; }
    public Guid UserId { get; set; }
    public AppUser User { get; set; } = null!;
    public string Permission { get; set; } = "";

    /// <summary>true = cấp thêm, false = bớt đi.</summary>
    public bool Granted { get; set; }

    /// <summary>Còn hiệu lực đến hết ngày này; null là không hạn.</summary>
    public DateOnly? ExpiresOn { get; set; }

    public string Reason { get; set; } = "";
    public DateTime CreatedAtUtc { get; set; }
    public Guid CreatedById { get; set; }

    string IAudited.AuditKey => UserId.ToString();
}
