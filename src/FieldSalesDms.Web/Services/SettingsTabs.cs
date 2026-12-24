using FieldSalesDms.Web.Domain;

namespace FieldSalesDms.Web.Services;

/// <summary>Các tab của mục Thiết lập (docs/navigation.md mục 2), chỉ hiện tab người dùng có quyền.</summary>
public static class SettingsTabs
{
    public static readonly IReadOnlyList<NavMenu.Item> All =
    [
        new("Danh mục", "box", "/admin/catalog", "Địa bàn, phân hiệu, khu vực, sản phẩm, lý do.", Perm: Perm.CatalogView),
        new("Người dùng", "users", "/admin/users", "Tài khoản, bàn giao máy, mật khẩu tạm.", Perm: Perm.UsersManage),
        new("Thông tin thêm", "list", "/admin/custom-fields", "Ô nhập thêm trên phiếu và hồ sơ.", Perm: Perm.CatalogView),
        new("Nạp dữ liệu", "upload", "/admin/import", "Đưa dữ liệu ban đầu vào phần mềm.", Perm: Perm.CatalogEdit),
        new("Phân quyền", "shield", "/admin/roles", "Bật tắt từng việc cho vai trò hoặc từng người.", Perm: Perm.RolesManage),
        new("Cấu hình", "sliders", "/admin/settings", "Các ngưỡng và thời hạn dùng chung.", Perm: Perm.SettingsEdit),
        new("Mẫu báo cáo", "list", "/admin/settings/report-templates", "Chữ đầu trang, ô ký, cột của báo cáo giấy.", Perm: Perm.ReportTemplatesEdit),
        new("Nhật ký sửa đổi", "history", "/admin/audit", "Ai sửa gì, lúc nào, giá trị cũ và mới.", Perm: Perm.AuditView),
        new("Trọng số KPI", "trophy", "/admin/settings/kpi", "Trọng số, mục tiêu chung, mốc so sánh phần mềm tự tính.", Perm: Perm.KpiManage),
    ];

    /// <summary>Hàng tab của Thiết lập. Nhật ký sửa đổi đã có mục riêng ở menu trái nên không lặp lại thành tab.</summary>
    public static IReadOnlyList<NavMenu.Item> For(IReadOnlySet<string> perms) => All.Where(t => t.Href != "/admin/audit" && perms.Contains(t.Perm!)).ToList();

    /// <summary>Các tab con của Danh mục.</summary>
    public static readonly IReadOnlyList<NavMenu.Item> Catalog =
    [
        new("Phân hiệu", "building", "/admin/catalog/branches", ""),
        new("Khu vực", "map", "/admin/catalog/areas", ""),
        new("Sản phẩm & giá", "tag", "/admin/catalog/products", ""),
        new("Lý do không bán", "x", "/admin/catalog/reasons", ""),
        new("Ghi chú nhanh", "msg", "/admin/catalog/notes", ""),
        new("Địa bàn", "pin", "/admin/catalog/communes", ""),
    ];
}
