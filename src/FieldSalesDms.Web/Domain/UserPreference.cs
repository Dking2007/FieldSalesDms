namespace FieldSalesDms.Web.Domain;

/// <summary>Lựa chọn gần nhất của người dùng, lưu phía máy chủ (BR-98). Khóa ở PrefKeys.</summary>
public class UserPreference
{
    public int Id { get; set; }
    public Guid UserId { get; set; }
    public string Key { get; set; } = "";
    public string Value { get; set; } = "";
}
