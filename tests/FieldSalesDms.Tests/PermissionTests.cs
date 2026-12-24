using System.Net;
using FieldSalesDms.Web.Data;
using FieldSalesDms.Web.Domain;
using FieldSalesDms.Web.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace FieldSalesDms.Tests;

[Collection(nameof(AppCollection))]
public class PermissionTests(AppFixture app)
{
    private const string AdminPhone = "0912000001", SupervisorPhone = "0912000002";

    /// <summary>Gọi PermissionService như Trưởng phòng đang đăng nhập.</summary>
    private async Task<T> AsAdmin<T>(Func<PermissionService, Task<T>> call)
    {
        await using var scope = app.ScopeAs(await app.UserIdAsync(AdminPhone), AppRoles.Admin);
        return await call(scope.ServiceProvider.GetRequiredService<PermissionService>());
    }

    private DateOnly Today => app.Clock.BusinessDate(app.Clock.UtcNow);

    private async Task<bool> Opens(string phone, string url)
    {
        var r = await (await app.ClientAsync(phone)).GetAsync(url);
        if (r.StatusCode == HttpStatusCode.OK) return true;
        Assert.StartsWith("/account/access-denied", r.Headers.Location!.PathAndQuery);
        return false;
    }

    [Fact]
    public async Task BR214_defaults_match_roles_doc()
    {
        var on = await AsAdmin(p => p.RolePermissionsAsync());
        Assert.Contains(Perm.CatalogEdit, on[AppRoles.Supervisor]);
        Assert.DoesNotContain(Perm.KpiView, on[AppRoles.Supervisor]);
        Assert.Contains(Perm.ReceiptsCheck, on[AppRoles.Analyst]);
        Assert.DoesNotContain(Perm.CatalogEdit, on[AppRoles.Analyst]);
        Assert.Empty(await AsAdmin(async p => await p.EffectiveAsync(await app.UserIdAsync("0912000004"))));
        Assert.Equal(Perm.All.Count, (await AsAdmin(async p => await p.EffectiveAsync(await app.UserIdAsync(AdminPhone)))).Count);
    }

    [Fact]
    public async Task BR213_turning_off_role_permission_hides_menu_and_blocks_page()
    {
        var c = await app.ClientAsync(SupervisorPhone);
        Assert.Contains("Cấu hình</a>", await c.GetStringAsync("/admin/settings"));
        Assert.Null(await AsAdmin(p => p.SetRolePermissionAsync(AppRoles.Supervisor, Perm.SettingsEdit, false, "Thử tắt")));
        try
        {
            // Không đăng nhập lại: áp dụng ngay ở lần bấm sau
            var r = await c.GetAsync("/admin/settings");
            Assert.StartsWith("/account/access-denied", r.Headers.Location!.PathAndQuery);
            Assert.DoesNotContain("href=\"/admin/settings\"", await c.GetStringAsync("/admin"));
            Assert.Contains("href=\"/admin/catalog\"", await c.GetStringAsync("/admin")); // Thiết lập mở tab còn quyền
        }
        finally { await AsAdmin(p => p.SetRolePermissionAsync(AppRoles.Supervisor, Perm.SettingsEdit, true, "Trả lại")); }
        Assert.True(await Opens(SupervisorPhone, "/admin/settings"));
    }

    [Fact]
    public async Task BR213_user_grant_shows_extra_menu_and_expires()
    {
        var u = await app.NewUserAsync(AppRoles.Analyst);
        Assert.False(await Opens(u.UserName!, "/admin/diem-ban/cho-xac-minh"));
        Assert.Null(await AsAdmin(p => p.SetUserPermissionAsync(u.Id, Perm.OutletsVerify, true, Today, "Làm thay")));
        Assert.True(await Opens(u.UserName!, "/admin/diem-ban/cho-xac-minh"));
        Assert.Contains("Chờ xác minh", await AsAdmin(p => p.MenuForAsync(u.Id)));
        using (app.Clock.Freeze(DateTime.UtcNow.AddDays(1)))
            Assert.False(await Opens(u.UserName!, "/admin/diem-ban/cho-xac-minh"));
    }

    [Fact]
    public async Task BR213_user_revoke_overrides_role()
    {
        var a = await app.NewUserAsync(AppRoles.Supervisor);
        Assert.Null(await AsAdmin(p => p.SetUserPermissionAsync(a.Id, Perm.ReportsView, false, null, "Chỉ một người xem")));
        Assert.False(await Opens(a.UserName!, "/admin/bao-cao/tuy-chon"));
        Assert.True(await Opens(SupervisorPhone, "/admin/bao-cao/tuy-chon"));
        Assert.Null(await AsAdmin(p => p.SetUserPermissionAsync(a.Id, Perm.ReportsView, null, null, "Bỏ")));
        Assert.True(await Opens(a.UserName!, "/admin/bao-cao/tuy-chon"));
    }

    [Fact]
    public async Task BR213_admin_cannot_drop_roles_manage_or_edit_self()
    {
        Assert.Equal("Không thể bỏ quyền Phân quyền của Trưởng phòng.",
            await AsAdmin(p => p.SetRolePermissionAsync(AppRoles.Admin, Perm.RolesManage, false, "x")));
        Assert.Equal("Không tự đổi quyền của chính mình được.",
            await AsAdmin(async p => await p.SetUserPermissionAsync(await app.UserIdAsync(AdminPhone), Perm.KpiView, false, null, "x")));
        Assert.Equal("Chuyên viên bán hàng dùng khu điện thoại, không gán quyền văn phòng.",
            await AsAdmin(p => p.SetRolePermissionAsync(AppRoles.Rep, Perm.ReportsView, true, "x")));
    }

    [Fact]
    public async Task BR213_only_head_of_department_manages_permissions()
    {
        var supervisor = await app.UserIdAsync(SupervisorPhone);
        await using var scope = app.ScopeAs(supervisor, AppRoles.Supervisor);
        var svc = scope.ServiceProvider.GetRequiredService<PermissionService>();
        await Assert.ThrowsAsync<ForbiddenException>(() => svc.SetRolePermissionAsync(AppRoles.Supervisor, Perm.KpiView, true, "Tự nâng quyền"));
        Assert.False(await Opens(SupervisorPhone, "/admin/roles"));
        Assert.Equal("Quyền Phân quyền chỉ Trưởng phòng có.",
            await AsAdmin(p => p.SetUserPermissionAsync(supervisor, Perm.RolesManage, true, null, "x")));
    }

    [Fact]
    public async Task BR213_permission_changes_are_audited()
    {
        var why = "Lý do " + TestData.Unique();
        Assert.Null(await AsAdmin(p => p.SetRolePermissionAsync(AppRoles.Analyst, Perm.StockAdjust, false, why)));
        Assert.Null(await AsAdmin(p => p.SetRolePermissionAsync(AppRoles.Analyst, Perm.StockAdjust, true, "Trả lại")));
        using var scope = app.Factory.Services.CreateScope();
        var log = await scope.ServiceProvider.GetRequiredService<AppDbContext>().AuditLogs.SingleAsync(l => l.Reason == why);
        Assert.Equal(AppRoles.Analyst, log.Key);
        Assert.Equal(await app.UserIdAsync(AdminPhone), log.UserId);
        Assert.Contains("false", log.NewValues);
        Assert.Equal("Ghi lý do để người sau hiểu vì sao.", await AsAdmin(p => p.SetRolePermissionAsync(AppRoles.Analyst, Perm.StockAdjust, false, " ")));
    }

    [Fact]
    public async Task BR118_kpi_view_can_be_granted_to_supervisor()
    {
        Assert.False(await Opens(SupervisorPhone, "/admin/doi-ngu/kpi"));
        Assert.Null(await AsAdmin(p => p.SetRolePermissionAsync(AppRoles.Supervisor, Perm.KpiView, true, "Cho xem điểm")));
        try
        {
            Assert.Contains("Xếp loại & KPI", WebUtility.HtmlDecode(await (await app.ClientAsync(SupervisorPhone)).GetStringAsync("/admin")));
            Assert.True(await Opens(SupervisorPhone, "/admin/doi-ngu/kpi"));
        }
        finally { await AsAdmin(p => p.SetRolePermissionAsync(AppRoles.Supervisor, Perm.KpiView, false, "Trả lại")); }
        Assert.False(await Opens(SupervisorPhone, "/admin/doi-ngu/kpi"));
    }

    [Fact]
    public async Task BR213_location_permissions_only_per_user_with_expiry()
    {
        const string needExpiry = "Quyền xem vị trí cần có hạn, tối đa 31 ngày.";
        var u = await app.NewUserAsync(AppRoles.Analyst);
        Assert.Equal("Quyền xem vị trí chỉ cấp riêng từng người, có hạn.",
            await AsAdmin(p => p.SetRolePermissionAsync(AppRoles.Analyst, Perm.TravelView, true, "x")));
        Assert.Equal(needExpiry, await AsAdmin(p => p.SetUserPermissionAsync(u.Id, Perm.TravelView, true, null, "x")));
        Assert.Equal(needExpiry, await AsAdmin(p => p.SetUserPermissionAsync(u.Id, Perm.TravelView, true, Today.AddDays(32), "x")));
        Assert.Null(await AsAdmin(p => p.SetUserPermissionAsync(u.Id, Perm.TravelView, true, Today.AddDays(31), "Đối chiếu công tác phí")));
        Assert.Contains(Perm.TravelView, await AsAdmin(p => p.EffectiveAsync(u.Id)));
    }

    [Fact]
    public async Task BR213_preview_menu_as_user()
    {
        Assert.Equal(["Hồ sơ cần xử lý", "Số liệu ngày", "Thị trường", "Duyệt phiếu nhận", "Cuối tháng", "Truy xuất hàng", "Lưu trữ", "Tra cứu chứng từ", "Báo cáo tùy chọn"],
            await AsAdmin(async p => await p.MenuForAsync(await app.UserIdAsync("0912000003"))));
    }

    [Fact]
    public async Task BR213_roles_page_saves_grid_and_shows_grants()
    {
        var c = await app.ClientAsync(AdminPhone);
        var html = WebUtility.HtmlDecode(await c.GetStringAsync("/admin/roles"));
        Assert.DoesNotContain(">catalog.edit<", html); // không hiện mã quyền
        Assert.Contains("Sửa danh mục, sản phẩm, giá, nhà phân phối", html);

        var on = await AsAdmin(p => p.RolePermissionsAsync());
        List<KeyValuePair<string, string>> Grid(string reason, bool market) =>
        [
            .. on.SelectMany(r => r.Value.Select(p => new KeyValuePair<string, string>("on", $"{r.Key}:{p}"))),
            .. market ? new KeyValuePair<string, string>[] { new("on", "Supervisor:market.view") } : [],
            new("Reason", reason), new("__RequestVerificationToken", TestHttp.TokenAsync(c, "/admin/roles").Result),
        ];
        var r = await c.PostAsync("/admin/roles?handler=Roles", new FormUrlEncodedContent(Grid("Cho xem thị trường", true)));
        Assert.Equal(HttpStatusCode.Redirect, r.StatusCode);
        Assert.Contains("Đã lưu 1 thay đổi", WebUtility.HtmlDecode(await c.GetStringAsync("/admin/roles")));
        Assert.Contains(Perm.MarketView, (await AsAdmin(p => p.RolePermissionsAsync()))[AppRoles.Supervisor]);
        await c.PostAsync("/admin/roles?handler=Roles", new FormUrlEncodedContent(Grid("Trả lại", false)));
        Assert.DoesNotContain(Perm.MarketView, (await AsAdmin(p => p.RolePermissionsAsync()))[AppRoles.Supervisor]);
    }
}
