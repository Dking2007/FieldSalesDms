namespace FieldSalesDms.Web.Domain;

/// <summary>Bốn vai trò (docs/roles.md). Tên vai trò là mã nội bộ, không hiện lên giao diện.</summary>
public static class AppRoles
{
    public const string Admin = "Admin";
    public const string Supervisor = "Supervisor";
    public const string Analyst = "Analyst";
    public const string Rep = "Rep";
    public const string Office = Admin + "," + Supervisor + "," + Analyst;

    public static readonly string[] All = [Admin, Supervisor, Analyst, Rep];

    /// <summary>Tên hiện trên giao diện (docs/glossary.md).</summary>
    public static string Display(string role) => role switch
    {
        Admin => "Trưởng phòng",
        Supervisor => "Giám sát",
        Analyst => "Bộ phận tổng hợp",
        Rep => "Chuyên viên bán hàng",
        _ => "",
    };
}
