namespace FieldSalesDms.Web.Domain;

/// <summary>
/// Một phiên đăng nhập trên một máy (BR-203). Cookie chỉ mang mã phiên; vé đăng nhập (đã mã hóa bằng Data Protection) nằm ở đây,
/// nên đăng xuất từ xa từng máy được. Không đánh dấu IAudited để vé không bị chép vào nhật ký; lần thu hồi ghi nhật ký riêng.
/// </summary>
public class UserSession
{
    public Guid Id { get; set; }
    public Guid UserId { get; set; }
    public DateTime CreatedAtUtc { get; set; }
    public DateTime LastSeenAtUtc { get; set; }
    public DateTime ExpiresAtUtc { get; set; }
    /// <summary>Rút gọn từ User-Agent, ví dụ "Android · Chrome".</summary>
    public string DeviceLabel { get; set; } = "";
    public byte[] Ticket { get; set; } = [];
    public DateTime? RevokedAtUtc { get; set; }
    /// <summary>Người thu hồi; trùng UserId khi tự đăng xuất.</summary>
    public Guid? RevokedById { get; set; }
}
