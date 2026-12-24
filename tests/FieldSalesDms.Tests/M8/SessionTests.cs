using System.Net;
using FieldSalesDms.Web.Data;
using FieldSalesDms.Web.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace FieldSalesDms.Tests.M8;

/// <summary>BR-203: phiên đăng nhập lưu trong CSDL, xem danh sách máy, đăng xuất từ xa từng máy, hết hạn khi lâu không dùng.</summary>
[Collection(nameof(AppCollection))]
public class SessionTests(AppFixture app)
{
    private const string Android = "Mozilla/5.0 (Linux; Android 14; SM-A155F) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/131.0 Mobile Safari/537.36";
    private const string Windows = "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/131.0 Safari/537.36 Edg/131.0";

    private async Task<HttpClient> Device(string phone, string ua)
    {
        var c = app.Client();
        c.DefaultRequestHeaders.UserAgent.ParseAdd(ua);
        await TestHttp.LoginAsync(c, phone);
        return c;
    }

    private async Task<List<UserSession>> Sessions(Guid userId)
    {
        using var scope = app.Factory.Services.CreateScope();
        return await scope.ServiceProvider.GetRequiredService<AppDbContext>().UserSessions.AsNoTracking()
            .Where(s => s.UserId == userId).OrderBy(s => s.CreatedAtUtc).ToListAsync();
    }

    private static async Task<HttpResponseMessage> Revoke(HttpClient c, string page, Guid sessionId, string? tokenPage = null) =>
        await c.PostAsync(page + "?handler=Revoke", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["sessionId"] = sessionId.ToString(), ["__RequestVerificationToken"] = await TestHttp.TokenAsync(c, tokenPage ?? page),
        }));

    [Fact]
    public async Task BR203_two_devices_listed_and_one_revoked()
    {
        var u = await app.NewUserAsync(AppRoles.Rep, app.BranchAId);
        var phone = await Device(u.UserName!, Android);
        var pc = await Device(u.UserName!, Windows);

        var html = WebUtility.HtmlDecode(await phone.GetStringAsync("/field/thiet-bi"));
        Assert.Contains("Android · Chrome", html);
        Assert.Contains("Windows · Edge", html);
        Assert.Contains("Máy này", html);
        Assert.DoesNotContain(u.Id.ToString(), html);

        var other = (await Sessions(u.Id)).Single(s => s.DeviceLabel == "Windows · Edge");
        Assert.Equal(HttpStatusCode.Redirect, (await Revoke(phone, "/field/thiet-bi", other.Id)).StatusCode);
        Assert.StartsWith("/account/login", (await pc.GetAsync("/field")).Headers.Location!.PathAndQuery);
        Assert.Equal(HttpStatusCode.OK, (await phone.GetAsync("/field")).StatusCode);
        Assert.DoesNotContain("Windows · Edge", WebUtility.HtmlDecode(await phone.GetStringAsync("/field/thiet-bi")));

        // Giám sát phân hiệu thấy máy còn lại ở trang tài khoản và đăng xuất được
        var sup = await app.ClientAsync("0912000006");
        var page = $"/admin/users/{u.Id}";
        Assert.Contains("Android · Chrome", WebUtility.HtmlDecode(await sup.GetStringAsync(page)));
        var mine = (await Sessions(u.Id)).Single(s => s.RevokedAtUtc == null);
        Assert.Equal(HttpStatusCode.Redirect, (await Revoke(sup, page, mine.Id)).StatusCode);
        Assert.StartsWith("/account/login", (await phone.GetAsync("/field")).Headers.Location!.PathAndQuery);

        // Đăng xuất trên chính máy cũng đóng phiên trong CSDL
        var again = await Device(u.UserName!, Android);
        await again.PostAsync("/account/logout", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = await TestHttp.TokenAsync(again, "/field/toi"),
        }));
        Assert.All(await Sessions(u.Id), s => Assert.NotNull(s.RevokedAtUtc));
    }

    [Fact]
    public async Task BR203_idle_more_than_reauth_days_requires_login()
    {
        var u = await app.NewUserAsync(AppRoles.Rep, app.BranchAId);
        var c = await Device(u.UserName!, Android);
        Assert.Equal(HttpStatusCode.OK, (await c.GetAsync("/field")).StatusCode);

        // Lần dùng cuối cách đây 6 ngày: vẫn vào được (ReauthIdleDays mặc định 7)
        using (var scope = app.Factory.Services.CreateScope())
            await scope.ServiceProvider.GetRequiredService<AppDbContext>().UserSessions.Where(s => s.UserId == u.Id)
                .ExecuteUpdateAsync(x => x.SetProperty(s => s.LastSeenAtUtc, DateTime.UtcNow.AddDays(-6)));
        Assert.Equal(HttpStatusCode.OK, (await c.GetAsync("/field")).StatusCode);

        // 8 ngày không dùng: phải đăng nhập lại
        using (var scope = app.Factory.Services.CreateScope())
            await scope.ServiceProvider.GetRequiredService<AppDbContext>().UserSessions.Where(s => s.UserId == u.Id)
                .ExecuteUpdateAsync(x => x.SetProperty(s => s.LastSeenAtUtc, DateTime.UtcNow.AddDays(-8)));
        Assert.StartsWith("/account/login", (await c.GetAsync("/field")).Headers.Location!.PathAndQuery);
    }

    [Fact]
    public async Task BR203_rep_cannot_revoke_other_users_session()
    {
        var victim = await app.NewUserAsync(AppRoles.Rep, app.BranchAId);
        var victimClient = await Device(victim.UserName!, Android);
        var attacker = await app.NewUserAsync(AppRoles.Rep, app.BranchAId);
        var c = await Device(attacker.UserName!, Android);

        var target = (await Sessions(victim.Id)).Single();
        Assert.Equal(HttpStatusCode.NotFound, (await Revoke(c, "/field/thiet-bi", target.Id)).StatusCode);
        Assert.Null((await Sessions(victim.Id)).Single().RevokedAtUtc);
        Assert.Equal(HttpStatusCode.OK, (await victimClient.GetAsync("/field")).StatusCode);

        // Giám sát phân hiệu khác cũng không đụng được
        var supB = await app.AddUserAsync(TestData.Phone(), "Giám sát B " + TestData.Unique(), AppRoles.Supervisor, supervises: app.BranchBId);
        var sc = await app.ClientAsync(supB.UserName!);
        Assert.StartsWith("/account/access-denied", (await sc.GetAsync($"/admin/users/{victim.Id}")).Headers.Location!.PathAndQuery);
        Assert.Equal(HttpStatusCode.NotFound, (await Revoke(sc, $"/admin/users/{victim.Id}", target.Id, "/admin/users")).StatusCode);
        Assert.Null((await Sessions(victim.Id)).Single().RevokedAtUtc);
    }

    [Fact]
    public async Task BR203_revocation_is_audited()
    {
        var u = await app.NewUserAsync(AppRoles.Rep, app.BranchAId);
        await Device(u.UserName!, Windows);
        var session = (await Sessions(u.Id)).Single();
        var sup = await app.ClientAsync("0912000006");
        await Revoke(sup, $"/admin/users/{u.Id}", session.Id);

        using var scope = app.Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var log = await db.AuditLogs.AsNoTracking().SingleAsync(a => a.Entity == "UserSession" && a.Key == session.Id.ToString());
        Assert.Equal("Đăng xuất máy Windows · Edge", log.Reason);
        Assert.NotEqual(u.Id, log.UserId);
        Assert.NotNull((await Sessions(u.Id)).Single().RevokedById);

        // Hiện ở trang nhật ký sửa đổi bằng chữ dễ hiểu
        var admin = await app.ClientAsync("0912000001");
        var audit = WebUtility.HtmlDecode(await admin.GetStringAsync("/admin/audit?loai=Account"));
        Assert.Contains("Sửa máy đang đăng nhập", audit);
        Assert.Contains("Đăng xuất máy Windows · Edge", audit);
    }
}
