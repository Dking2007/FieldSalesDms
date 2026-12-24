namespace FieldSalesDms.Web.Services;

/// <summary>
/// Bản demo công khai trên mạng: chỉ ở môi trường Staging và khi bật Demo:Public. Mọi người dùng chung vài tài khoản thử,
/// nên khóa các chỗ làm hỏng tài khoản của người khác (đổi mật khẩu, bật hai lớp, sửa người dùng, quyền, đăng xuất máy khác).
/// </summary>
public static class PublicDemo
{
    private static readonly string[] Locked = ["/account/change-password", "/account/two-factor", "/admin/users", "/admin/roles", "/field/thiet-bi"];

    public static bool On(IHostEnvironment env, IConfiguration config) => env.IsStaging() && config.GetValue("Demo:Public", false);

    public static bool IsLocked(HttpRequest r) =>
        !HttpMethods.IsGet(r.Method) && !HttpMethods.IsHead(r.Method) && Locked.Any(p => r.Path.StartsWithSegments(p));

    /// <summary>Tài khoản thử hiện ở trang đăng nhập: (vai trò hiển thị, số điện thoại, mật khẩu).</summary>
    public static IReadOnlyList<(string Label, string Phone, string Password)> Accounts(IConfiguration config) =>
        [.. config.GetSection("Seed:DevUsers").GetChildren()
            .Where(u => !string.IsNullOrEmpty(u["Phone"]) && !string.IsNullOrEmpty(u["Password"]))
            .Select(u => (u["Label"] ?? u["Name"] ?? u["Phone"]!, u["Phone"]!, u["Password"]!))];
}
