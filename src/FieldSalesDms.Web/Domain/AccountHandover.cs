namespace FieldSalesDms.Web.Domain;

/// <summary>Một buổi bàn giao máy và tài khoản (BR-209). Đổi máy thì thêm dòng mới. Chỉ ghi khi đủ mọi bước.</summary>
public class AccountHandover
{
    public int Id { get; set; }
    public Guid UserId { get; set; }
    public Guid HandedOverById { get; set; }
    public AppUser HandedOverBy { get; set; } = null!;
    public DateTime CompletedAtUtc { get; set; }

    /// <summary>Tên máy trong mạng nội bộ, dạng rep-07.</summary>
    public string DeviceName { get; set; } = "";
}
