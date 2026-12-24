using System.Net;
using FieldSalesDms.Web.Data;
using FieldSalesDms.Web.Domain;
using FieldSalesDms.Web.Services;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace FieldSalesDms.Tests;

[Collection(nameof(AppCollection))]
public class UserAdminTests(AppFixture app)
{
    private const string Admin = "0912000001", Supervisor = "0912000002", SupervisorA = "0912000006";
    private const string OwnPassword = "rung xanh suoi mat";
    private static readonly int[] AllSteps = [0, 1, 2, 3, 4];

    private UserInput Rep(string? phone = null, int? branch = null) => new("Người mới " + TestData.Unique(), phone ?? TestData.Phone(), AppRoles.Rep, branch ?? app.BranchAId, null, null, null);

    private async Task Run(string phone, Func<UserAdminService, UserScope, AppDbContext, Task> act)
    {
        await using var scope = app.ScopeAs(await app.UserIdAsync(phone));
        var sp = scope.ServiceProvider;
        await act(sp.GetRequiredService<UserAdminService>(), await sp.GetRequiredService<ScopeService>().CurrentAsync(), sp.GetRequiredService<AppDbContext>());
    }

    private static Task<AppUser> Load(AppDbContext db, Guid id) => db.Users.AsNoTracking().SingleAsync(u => u.Id == id);

    /// <summary>Chuyên viên đăng nhập bằng mật khẩu tạm rồi tự đặt mật khẩu mới.</summary>
    private async Task<HttpClient> SetOwnPasswordAsync(string phone, string temp)
    {
        var c = app.Client();
        Assert.Equal("/account/change-password", (await TestHttp.LoginAsync(c, phone, temp)).Headers.Location!.OriginalString);
        Assert.Equal("/account/change-password", (await c.GetAsync("/field")).Headers.Location!.OriginalString);
        var r = await TestHttp.PostFormAsync(c, "/account/change-password", new() { ["Current"] = temp, ["New"] = OwnPassword, ["Confirm"] = OwnPassword });
        Assert.Equal("/", r.Headers.Location!.OriginalString);
        return c;
    }

    [Fact]
    public Task BR58_supervisor_cannot_create_admin() => Run(Supervisor, async (svc, s, _) =>
        Assert.Equal("Bạn không tạo được tài khoản Trưởng phòng.", (await svc.CreateAsync(s, Rep() with { Role = AppRoles.Admin })).Errors["Role"]));

    [Fact]
    public async Task BR58_supervisor_cannot_open_or_change_admin_account()
    {
        var id = await app.UserIdAsync(Admin);
        var c = await app.ClientAsync(Supervisor);
        foreach (var url in new[] { $"/admin/users/{id}", $"/admin/users/{id}/handover" })
            Assert.StartsWith("/account/access-denied", (await c.GetAsync(url)).Headers.Location!.PathAndQuery);
        var r = await TestHttp.PostFormAsync(c, $"/admin/users/{id}", new() { ["Input.FullName"] = "Bị đổi", ["Input.Phone"] = Admin, ["Input.Role"] = AppRoles.Admin }, "/admin/users/new");
        Assert.Equal(HttpStatusCode.Forbidden, r.StatusCode);
        await Run(Supervisor, async (svc, s, db) =>
        {
            Assert.Equal("Trưởng phòng Thử", (await Load(db, id)).FullName);
            Assert.NotNull((await svc.ResetPasswordAsync(s, id)).Error);
            Assert.NotNull(await svc.LockAsync(s, id, "thử"));
            Assert.NotNull(await svc.SignOutEverywhereAsync(s, id));
            Assert.Equal(AccountStatus.Active, (await Load(db, id)).Status);
        });
    }

    [Fact]
    public async Task BR58_admin_accounts_hidden_from_supervisor_list()
    {
        await Run(Supervisor, async (svc, s, _) => Assert.DoesNotContain((await svc.ListAsync(s, null, 1, 1000)).Items, u => u.Phone == Admin));
        await Run(Admin, async (svc, s, _) => Assert.Contains((await svc.ListAsync(s, "truong phong thu", 1)).Items, u => u.Phone == Admin));
    }

    [Fact]
    public Task BR51_supervisor_cannot_widen_own_branch_scope() => Run(SupervisorA, async (svc, s, db) =>
    {
        var me = new UserInput("Giám sát Lạng Sơn", SupervisorA, null, null, null, null, []);
        Assert.Equal("Bạn không tự đổi phạm vi của mình được.", (await svc.UpdateAsync(s, s.UserId, me)).Error);
        Assert.Equal("Bạn không tự đổi phạm vi của mình được.", (await svc.UpdateAsync(s, s.UserId, me with { SupervisorBranchIds = null, Role = AppRoles.Rep, BranchId = app.BranchAId })).Error);
        Assert.True((await svc.UpdateAsync(s, s.UserId, me with { SupervisorBranchIds = null })).Ok);

        var created = (await svc.CreateAsync(s, Rep() with { Role = AppRoles.Supervisor, BranchId = null, SupervisorBranchIds = [app.BranchBId] })).Value!;
        Assert.Equal([app.BranchAId], await db.SupervisorBranches.Where(x => x.UserId == created.Id).Select(x => x.BranchId).ToListAsync());
        // Tổng hợp xem cả phòng: tạo được thì Giám sát phân hiệu tự mở rộng phạm vi
        Assert.Contains("Trưởng phòng", (await svc.CreateAsync(s, Rep() with { Role = AppRoles.Analyst, BranchId = null })).Errors["Role"]);
    });

    [Fact]
    public async Task BR51_supervisor_a_cannot_manage_rep_in_branch_b()
    {
        var repB = await app.NewUserAsync(AppRoles.Rep, app.BranchBId);
        await Run(SupervisorA, async (svc, s, db) =>
        {
            Assert.Equal("Người này không thuộc phân hiệu bạn phụ trách.", await svc.LockAsync(s, repB.Id, "thử"));
            Assert.Equal("Chọn phân hiệu bạn phụ trách.", (await svc.CreateAsync(s, Rep(branch: app.BranchBId))).Errors["BranchId"]);
            Assert.DoesNotContain((await svc.ListAsync(s, null, 1, 1000)).Items, u => u.Id == repB.Id || u.Phone == Supervisor);
            Assert.Equal(AccountStatus.Active, (await Load(db, repB.Id)).Status);
        });
    }

    [Fact]
    public Task BR58_analyst_without_permission_is_refused() => Run("0912000003", (svc, s, _) => Assert.ThrowsAsync<ForbiddenException>(() => svc.ListAsync(s, null, 1)));

    [Fact]
    public Task BR209_rep_requires_branch_and_valid_unique_phone() => Run(Supervisor, async (svc, s, _) =>
    {
        Assert.Equal("Chuyên viên cần thuộc một phân hiệu.", (await svc.CreateAsync(s, Rep() with { BranchId = null })).Errors["BranchId"]);
        Assert.Equal("Số điện thoại này đã có tài khoản.", (await svc.CreateAsync(s, Rep("0912 000 007"))).Errors["Phone"]);
        Assert.Equal("Số điện thoại gồm 10 số, bắt đầu bằng 0.", (await svc.CreateAsync(s, Rep("12345"))).Errors["Phone"]);
    });

    [Fact]
    public Task BR209_create_rep_assigns_area_or_creates_nothing() => Run(Supervisor, async (svc, s, db) =>
    {
        var area = new SalesArea { Name = "KV " + TestData.Unique(), BranchId = app.BranchAId };
        db.SalesAreas.Add(area);
        await db.SaveChangesAsync();
        var ok = (await svc.CreateAsync(s, Rep() with { SalesAreaId = area.Id })).Value!;
        Assert.Equal(ok.Id, await db.SalesAreaAssignments.Where(a => a.SalesAreaId == area.Id).Select(a => a.RepId).SingleAsync());
        var phone = TestData.Phone();
        Assert.Equal("Khu vực này đã có người phụ trách chính.", (await svc.CreateAsync(s, Rep(phone) with { SalesAreaId = area.Id })).Errors["SalesAreaId"]);
        Assert.False(await db.Users.AnyAsync(u => u.UserName == phone));
        var u = await Load(db, ok.Id);
        Assert.Equal($"Người này đang phụ trách {area.Name}. Bàn giao khu vực trước.",
            (await svc.UpdateAsync(s, ok.Id, new(u.FullName, u.UserName, AppRoles.Rep, app.BranchBId, null, null, null))).Errors["BranchId"]);
    });

    [Fact]
    public async Task BR209_handover_requires_all_steps_device_name_and_own_password()
    {
        var phone = TestData.Phone();
        await Run(Supervisor, async (svc, s, db) =>
        {
            var created = (await svc.CreateAsync(s, Rep(phone))).Value!;
            var u = await Load(db, created.Id);
            Assert.Equal((AccountStatus.PendingHandover, true), (u.Status, u.MustChangePassword));
            Assert.Contains("Lập thử một phiếu", await svc.CompleteHandoverAsync(s, created.Id, "rep-07", [0, 1, 2, 3]));
            Assert.Equal("Tên máy dạng rep-01, rep-02…", await svc.CompleteHandoverAsync(s, created.Id, "rep-7", AllSteps));
            Assert.Equal("Chuyên viên chưa tự đặt mật khẩu mới.", await svc.CompleteHandoverAsync(s, created.Id, "rep-07", AllSteps));
            await SetOwnPasswordAsync(phone, created.TempPassword!);
        });
        var id = await app.UserIdAsync(phone);
        await Run(Supervisor, async (svc, s, db) =>
        {
            Assert.Null(await svc.CompleteHandoverAsync(s, id, "rep-07", AllSteps));
            Assert.Equal(AccountStatus.Active, (await Load(db, id)).Status);
            var h = await db.AccountHandovers.SingleAsync(x => x.UserId == id);
            Assert.Equal(("rep-07", s.UserId), (h.DeviceName, h.HandedOverById));
        });
    }

    [Fact]
    public async Task BR203_temp_password_forces_change_and_is_logged()
    {
        var u = await app.NewUserAsync(AppRoles.Rep, app.BranchAId);
        await Run(SupervisorA, async (svc, s, db) =>
        {
            var temp = (await svc.ResetPasswordAsync(s, u.Id)).Value!;
            await SetOwnPasswordAsync(u.UserName!, temp);
            var log = await db.AuditLogs.SingleAsync(l => l.Entity == "AppUser" && l.Key == u.Id.ToString());
            Assert.Equal((s.UserId, "Cấp mật khẩu tạm"), (log.UserId, log.Reason));
            Assert.DoesNotContain(temp, log.NewValues);
        });
    }

    [Fact]
    public async Task BR203_remote_logout_revokes_existing_session_and_last_seen_is_kept()
    {
        var u = await app.NewUserAsync(AppRoles.Rep, app.BranchAId);
        var c = await app.ClientAsync(u.UserName!);
        Assert.Equal(HttpStatusCode.OK, (await c.GetAsync("/field")).StatusCode);
        await Run(SupervisorA, async (svc, s, db) =>
        {
            Assert.NotNull((await Load(db, u.Id)).LastSeenAtUtc);
            Assert.Null(await svc.SignOutEverywhereAsync(s, u.Id));
        });
        Assert.StartsWith("/account/login", (await c.GetAsync("/field")).Headers.Location!.PathAndQuery);
    }

    [Fact]
    public async Task Lock_revokes_session_and_blocks_login_until_unlocked()
    {
        var u = await app.NewUserAsync(AppRoles.Rep, app.BranchAId);
        var c = await app.ClientAsync(u.UserName!);
        await Run(SupervisorA, async (svc, s, _) =>
        {
            Assert.Equal("Ghi lý do khóa, ví dụ: mất điện thoại.", await svc.LockAsync(s, u.Id, " "));
            Assert.Null(await svc.LockAsync(s, u.Id, "Mất điện thoại"));
            Assert.NotNull(await svc.LockAsync(s, s.UserId, "Thử"));
        });
        Assert.StartsWith("/account/login", (await c.GetAsync("/field")).Headers.Location!.PathAndQuery);
        Assert.Contains("Tài khoản đang bị khóa. Liên hệ Giám sát phân hiệu.", WebUtility.HtmlDecode(await (await TestHttp.LoginAsync(app.Client(), u.UserName!)).Content.ReadAsStringAsync()));
        await Run(SupervisorA, async (svc, s, db) =>
        {
            Assert.Null(await svc.UnlockAsync(s, u.Id));
            Assert.Equal(AccountStatus.PendingHandover, (await Load(db, u.Id)).Status); // chưa từng bàn giao máy
        });
        Assert.Equal(HttpStatusCode.Redirect, (await TestHttp.LoginAsync(app.Client(), u.UserName!)).StatusCode);
    }

    [Fact]
    public Task BR61_user_audit_never_contains_password_hash() => Run(Supervisor, async (svc, s, db) =>
    {
        var id = (await svc.CreateAsync(s, Rep())).Value!.Id;
        await svc.ResetPasswordAsync(s, id);
        await svc.LockAsync(s, id, "Thử");
        var logs = (await db.AuditLogs.Where(l => l.Key == id.ToString()).ToListAsync()).Select(l => l.OldValues + l.NewValues).ToList();
        Assert.Equal(3, logs.Count);
        Assert.DoesNotContain(logs, l => l.Contains("PasswordHash") || l.Contains("SecurityStamp") || l.Contains("ConcurrencyStamp"));
    });

    [Fact]
    public async Task BR51_role_change_by_admin_signs_out_and_sets_branches()
    {
        var u = await app.NewUserAsync(AppRoles.Rep, app.BranchAId);
        var c = await app.ClientAsync(u.UserName!);
        await Run(Admin, async (svc, s, db) =>
        {
            Assert.True((await svc.UpdateAsync(s, u.Id, new(u.FullName, u.UserName, AppRoles.Supervisor, null, null, null, [0, app.BranchBId]))).Ok);
            Assert.Equal([app.BranchBId], await db.SupervisorBranches.Where(x => x.UserId == u.Id).Select(x => x.BranchId).ToListAsync());
            Assert.Null((await Load(db, u.Id)).BranchId);
        });
        Assert.StartsWith("/account/login", (await c.GetAsync("/field")).Headers.Location!.PathAndQuery);
    }

    [Fact]
    public async Task Temp_passwords_pass_password_rules()
    {
        using var scope = app.Factory.Services.CreateScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<AppUser>>();
        var p = UserAdminService.NewTempPassword();
        Assert.Equal(10, p.Length);
        foreach (var v in users.PasswordValidators) Assert.True((await v.ValidateAsync(users, new AppUser { UserName = "0912345678" }, p)).Succeeded);
    }

    [Fact]
    public async Task BR209_supervisor_creates_rep_and_sees_temp_password_once()
    {
        var c = await app.ClientAsync(SupervisorA);
        var phone = TestData.Phone();
        var r = await TestHttp.PostFormAsync(c, "/admin/users/new", new() { ["Input.FullName"] = "Hoàng Thị Thử", ["Input.Phone"] = phone, ["Input.Role"] = AppRoles.Rep, ["Input.BranchId"] = app.BranchAId.ToString() });
        var html = WebUtility.HtmlDecode(await r.Content.ReadAsStringAsync());
        Assert.Contains("phải đổi ở lần đăng nhập đầu", html);
        Assert.Contains("Chờ bàn giao", html);
        Assert.DoesNotContain("PendingHandover", html);
        var id = await app.UserIdAsync(phone);
        Assert.DoesNotContain("Mật khẩu tạm của", WebUtility.HtmlDecode(await c.GetStringAsync($"/admin/users/{id}")));
        Assert.Contains("Lập thử một phiếu", WebUtility.HtmlDecode(await c.GetStringAsync($"/admin/users/{id}/handover")));
        Assert.Contains("Hoàng Thị Thử", WebUtility.HtmlDecode(await c.GetStringAsync("/admin/users?q=hoang+thi+thu")));
        Assert.Equal(HttpStatusCode.OK, (await c.GetAsync($"/admin/users/{await app.UserIdAsync(SupervisorA)}")).StatusCode);
    }
}
