namespace FieldSalesDms.Web.Domain;

/// <summary>
/// Quyền mặc định (BR-214) đã từng được bật cho một vai trò. Khởi động lại chỉ bật quyền mặc định chưa có dòng ở đây,
/// nên quyền thêm ở bản sau được bật đúng một lần trên máy đang chạy, còn quyền Trưởng phòng đã tắt thì không bị bật lại.
/// </summary>
public class RoleDefaultGrant
{
    public string Role { get; set; } = "";
    public string Permission { get; set; } = "";
    public DateTime AppliedAtUtc { get; set; }
}
