using System.Net;
using FieldSalesDms.Web.Domain;
using FieldSalesDms.Web.Pages.Account;
using FieldSalesDms.Web.Services;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;

namespace FieldSalesDms.Tests.M8;

/// <summary>Đăng nhập và phiên: cookie, giới hạn tần suất, header chuyển tiếp, khóa tài khoản (security.md, Task 5 M8).</summary>
[Collection(nameof(AppCollection))]
public class AuthHardeningTests(AppFixture app)
{
    private static async Task<HttpResponseMessage> Login(HttpClient c, string phone, string password = AppFixture.Password, bool remember = false) =>
        await c.PostAsync("/account/login", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["Phone"] = phone, ["Password"] = password, ["Remember"] = remember ? "true" : "false",
            ["__RequestVerificationToken"] = await TestHttp.TokenAsync(c, "/account/login"),
        }));

    private static string AuthCookie(HttpResponseMessage r) =>
        r.Headers.GetValues("Set-Cookie").Single(h => h.StartsWith("bs.auth=", StringComparison.Ordinal));

    private static DateTimeOffset Expires(string cookie) =>
        DateTimeOffset.Parse(cookie.Split(';').Select(p => p.Trim()).Single(p => p.StartsWith("expires=", StringComparison.OrdinalIgnoreCase))[8..]);

    [Fact]
    public async Task Security_auth_cookie_is_secure_httponly_lax_over_http()
    {
        var c = app.Factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false, BaseAddress = new Uri("http://localhost") });
        var r = await Login(c, "0912000004");
        Assert.Equal(HttpStatusCode.Redirect, r.StatusCode);
        var cookie = AuthCookie(r).ToLowerInvariant();
        Assert.Contains("; secure", cookie);
        Assert.Contains("; httponly", cookie);
        Assert.Contains("; samesite=lax", cookie);
    }

    [Fact]
    public async Task Security_office_cookie_expires_in_12_hours()
    {
        var r = await Login(app.Client(), "0912000002", remember: true);
        var left = Expires(AuthCookie(r)) - DateTimeOffset.UtcNow;
        Assert.InRange(left.TotalHours, 11.9, 12.1);
    }

    [Fact]
    public async Task Security_rep_remembered_cookie_30_days()
    {
        var r = await Login(app.Client(), "0912000004", remember: true);
        Assert.InRange((Expires(AuthCookie(r)) - DateTimeOffset.UtcNow).TotalDays, 29.9, 30.1);
        // Không tick "Ghi nhớ": cookie mất khi đóng trình duyệt
        var r2 = await Login(app.Client(), "0912000004");
        Assert.DoesNotContain("expires=", AuthCookie(r2), StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Security_login_rate_limit_partitions_by_phone_not_ip()
    {
        await using var f = app.NewApp("Testing");
        using (var scope = f.Services.CreateScope())
        {
            var users = scope.ServiceProvider.GetRequiredService<UserManager<AppUser>>();
            var u = new AppUser { UserName = "0912777002", PhoneNumber = "0912777002", FullName = "Chuyên viên B", Status = AccountStatus.Active, LocationNoticeAckVersion = "1" };
            Assert.True((await users.CreateAsync(u, AppFixture.Password)).Succeeded);
            await users.AddToRoleAsync(u, AppRoles.Rep);
        }
        // Mọi yêu cầu qua tailscale serve cùng một IP: một client, hai số
        var c = f.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false, BaseAddress = TestHttp.Https });
        for (var i = 0; i < 5; i++)
            Assert.Equal(HttpStatusCode.OK, (await Login(c, "0912777001", "sai mat khau 123")).StatusCode);
        var blocked = await Login(c, "0912777001", "sai mat khau 123");
        Assert.Equal(HttpStatusCode.TooManyRequests, blocked.StatusCode);
        Assert.Contains("Đợi một phút", await blocked.Content.ReadAsStringAsync());
        // Cách viết khác của cùng số vẫn tính chung
        Assert.Equal(HttpStatusCode.TooManyRequests, (await Login(c, "+84 912 777 001", "x")).StatusCode);
        Assert.Equal(HttpStatusCode.Redirect, (await Login(c, "0912777002")).StatusCode);
    }

    [Fact]
    public void Security_spoofed_tailscale_header_from_non_loopback_ignored()
    {
        static DefaultHttpContext Ctx(string ip)
        {
            var ctx = new DefaultHttpContext();
            ctx.Request.Method = "POST";
            ctx.Request.Path = "/account/login";
            ctx.Connection.RemoteIpAddress = IPAddress.Parse(ip);
            ctx.Request.Headers[LoginRateLimit.TailscaleHeader] = "rep-07@fieldsales";
            return ctx;
        }
        Assert.Null(LoginRateLimit.Device(Ctx("100.64.0.7")));
        Assert.Equal("rep-07@fieldsales", LoginRateLimit.Device(Ctx("127.0.0.1")));
        Assert.Equal("rep-07@fieldsales", LoginRateLimit.Device(Ctx("::1")));
        // Đã đọc X-Forwarded-For thì vẫn xét IP kết nối thật lưu trước đó
        var forwarded = Ctx("100.64.0.7");
        forwarded.Items[LoginRateLimit.DirectIpKey] = IPAddress.Parse("203.0.113.9");
        Assert.Null(LoginRateLimit.Device(forwarded));
    }

    [Fact]
    public async Task Security_forwarded_headers_trusted_only_from_loopback()
    {
        // TestServer không có IP kết nối (không phải loopback): X-Forwarded-Proto giả bị bỏ qua
        var c = app.Client();
        var req = new HttpRequestMessage(HttpMethod.Get, "/account/login");
        req.Headers.Add("X-Forwarded-Proto", "https");
        req.Headers.Add("X-Forwarded-For", "203.0.113.9");
        var r = await c.SendAsync(req);
        Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        var opts = app.Factory.Services.GetRequiredService<Microsoft.Extensions.Options.IOptions<Microsoft.AspNetCore.Builder.ForwardedHeadersOptions>>().Value;
        Assert.Equal([IPAddress.Loopback, IPAddress.IPv6Loopback], opts.KnownProxies.ToArray());
        Assert.Empty(opts.KnownIPNetworks);
    }

    [Fact]
    public async Task Security_locked_account_rejected_on_next_request()
    {
        var rep = await app.NewRepAsync();
        var c = await app.ClientAsync(rep.UserName!);
        Assert.Equal(HttpStatusCode.OK, (await c.GetAsync("/field")).StatusCode);
        var sup = await app.UserIdAsync("0912000002");
        await using (var scope = app.ScopeAs(sup, AppRoles.Supervisor))
        {
            var s = await scope.ServiceProvider.GetRequiredService<ScopeService>().CurrentAsync();
            Assert.Null(await scope.ServiceProvider.GetRequiredService<UserAdminService>().LockAsync(s, rep.Id, "Mất điện thoại"));
        }
        var r = await c.GetAsync("/field");
        Assert.Equal(HttpStatusCode.Redirect, r.StatusCode);
        Assert.StartsWith("/account/login", r.Headers.Location!.PathAndQuery);
        // Đăng nhập lại: mật khẩu đúng thì báo khóa, mật khẩu sai thì câu chung
        Assert.Contains("đang bị khóa", await (await Login(app.Client(), rep.UserName!)).Content.ReadAsStringAsync());
        Assert.Contains(LoginModel.WrongCredentials, await (await Login(app.Client(), rep.UserName!, "sai mat khau 123")).Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task Security_lockout_after_5_failures_for_15_minutes()
    {
        var rep = await app.NewRepAsync();
        for (var i = 0; i < 5; i++) await Login(app.Client(), rep.UserName!, "sai mat khau 123");
        var r = await Login(app.Client(), rep.UserName!);
        Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        Assert.Contains("tạm khóa 15 phút", await r.Content.ReadAsStringAsync());
        using var scope = app.Factory.Services.CreateScope();
        var u = await scope.ServiceProvider.GetRequiredService<UserManager<AppUser>>().FindByIdAsync(rep.Id.ToString());
        Assert.InRange((u!.LockoutEnd!.Value - DateTimeOffset.UtcNow).TotalMinutes, 14, 15.1);
    }

    [Fact]
    public async Task Security_login_error_does_not_reveal_which_part_is_wrong()
    {
        var wrongPhone = await (await Login(app.Client(), "0912999888")).Content.ReadAsStringAsync();
        var wrongPassword = await (await Login(app.Client(), "0912000002", "sai mat khau 123")).Content.ReadAsStringAsync();
        Assert.Contains(LoginModel.WrongCredentials, wrongPhone);
        Assert.Contains(LoginModel.WrongCredentials, wrongPassword);
        Assert.Contains(LoginModel.WrongCredentials, await (await Login(app.Client(), "không phải số")).Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task Security_no_self_registration_or_password_reset_routes()
    {
        var c = await app.ClientAsync("0912000002");
        foreach (var url in new[] { "/account/register", "/account/forgot-password", "/Identity/Account/Register", "/Identity/Account/ForgotPassword" })
            Assert.Equal(HttpStatusCode.NotFound, (await c.GetAsync(url)).StatusCode);
    }

    [Fact]
    public async Task Security_post_without_antiforgery_token_rejected()
    {
        var c = await app.ClientAsync("0912000002");
        var r = await c.PostAsync("/admin/settings?handler=Save&key=BackfillMaxDays", new FormUrlEncodedContent(new Dictionary<string, string> { ["value"] = "3" }));
        Assert.Equal(HttpStatusCode.BadRequest, r.StatusCode);
    }
}
