using System.Net;
using System.Text.RegularExpressions;
using FieldSalesDms.Web.Data;
using FieldSalesDms.Web.Domain;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace FieldSalesDms.Tests.M8;

/// <summary>BR-205: xác thực hai lớp TOTP bắt buộc cho Trưởng phòng và Tổng hợp, Giám sát tùy chọn.</summary>
[Collection(nameof(AppCollection))]
public partial class TwoFactorTests(AppFixture app)
{
    [GeneratedRegex("secret=([A-Z2-7]+)")]
    private static partial Regex Secret();

    private async Task<(AppUser User, HttpClient Client)> FreshUser(string role)
    {
        var u = await app.AddUserAsync(TestData.Phone(), "Người thử " + TestData.Unique(), role, twoFactor: false);
        var c = app.Client();
        await TestHttp.LoginAsync(c, u.UserName!);
        return (u, c);
    }

    private static async Task<HttpResponseMessage> PasswordStep(HttpClient c, string phone) =>
        await c.PostAsync("/account/login", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["Phone"] = phone, ["Password"] = AppFixture.Password, ["Remember"] = "false",
            ["__RequestVerificationToken"] = await TestHttp.TokenAsync(c, "/account/login"),
        }));

    private static async Task<(string Key, string Html)> Enable(HttpClient c)
    {
        var key = Secret().Match(await c.GetStringAsync("/account/two-factor/setup")).Groups[1].Value;
        var r = await c.PostAsync("/account/two-factor/setup", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["Code"] = Totp.Compute(key), ["__RequestVerificationToken"] = await TestHttp.TokenAsync(c, "/account/two-factor/setup"),
        }));
        return (key, await r.Content.ReadAsStringAsync());
    }

    [Theory]
    [InlineData(AppRoles.Admin)]
    [InlineData(AppRoles.Analyst)]
    public async Task BR205_admin_without_2fa_is_forced_to_setup(string role)
    {
        var (_, c) = await FreshUser(role);
        foreach (var url in new[] { "/", "/admin", "/admin/settings", "/admin/ho-so" })
        {
            var r = await c.GetAsync(url);
            Assert.Equal(HttpStatusCode.Redirect, r.StatusCode);
            Assert.Equal("/account/two-factor/setup", r.Headers.Location!.OriginalString);
        }
        var page = await c.GetStringAsync("/account/two-factor/setup");
        Assert.Contains("phải bật xác thực hai lớp", page);
        Assert.Matches("otpauth://totp/FieldSales:0\\d+\\?secret=[A-Z2-7]+&amp;issuer=FieldSales", page);
        Assert.Matches("<div class=\"tfa-key num\"[^>]*>([a-z2-7]{4} )+[a-z2-7]{1,4}</div>", page);
    }

    [Fact]
    public async Task BR205_setup_page_shows_qr_svg_and_keeps_manual_key()
    {
        var (_, c) = await FreshUser(AppRoles.Admin);
        var page = await c.GetStringAsync("/account/two-factor/setup");
        var qr = Regex.Match(page, "<div class=\"tfa-qr\"[^>]*>\\s*<svg[^>]*viewBox=\"[^\"]+\"[^>]*>.*?</svg>", RegexOptions.Singleline);
        Assert.True(qr.Success, "Trang thiết lập phải có mã QR dạng SVG");
        Assert.Contains("<rect", qr.Value);
        Assert.DoesNotContain("<script", qr.Value);
        Assert.Matches("<div class=\"tfa-key num\"[^>]*>([a-z2-7]{4} )+[a-z2-7]{1,4}</div>", page); // vẫn gõ khóa được khi không quét
    }

    [Fact]
    public void BR205_qr_svg_differs_per_uri()
    {
        var a = FieldSalesDms.Web.Services.TwoFactorService.QrSvg(FieldSalesDms.Web.Services.TwoFactorService.OtpAuthUri("JBSWY3DPEHPK3PXP", "0900000001"));
        var b = FieldSalesDms.Web.Services.TwoFactorService.QrSvg(FieldSalesDms.Web.Services.TwoFactorService.OtpAuthUri("KRSXG5CTMVRXEZLU", "0900000001"));
        Assert.StartsWith("<svg", a.TrimStart());
        Assert.NotEqual(a, b);
    }

    [Fact]
    public async Task BR205_enable_with_valid_code_then_login_requires_code()
    {
        var (u, c) = await FreshUser(AppRoles.Admin);
        var bad = await c.PostAsync("/account/two-factor/setup", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["Code"] = "000000", ["__RequestVerificationToken"] = await TestHttp.TokenAsync(c, "/account/two-factor/setup"),
        }));
        Assert.Contains("Mã không đúng.", await bad.Content.ReadAsStringAsync());

        var (key, html) = await Enable(c);
        Assert.Contains("Đã bật", html);
        Assert.Equal(10, Regex.Matches(html, "<li>[A-Z0-9]{5}-[A-Z0-9]{5}</li>").Count);
        Assert.Equal(HttpStatusCode.OK, (await c.GetAsync("/admin")).StatusCode); // phiên hiện tại đã có dấu bật hai lớp
        using (var scope = app.Factory.Services.CreateScope())
            Assert.True(await scope.ServiceProvider.GetRequiredService<AppDbContext>().AuditLogs
                .AnyAsync(a => a.Key == u.Id.ToString() && a.Reason == "Bật xác thực hai lớp"));

        // Lần đăng nhập sau dừng ở bước nhập mã
        var c2 = app.Client();
        var step1 = await PasswordStep(c2, u.UserName!);
        Assert.StartsWith("/account/two-factor/login", step1.Headers.Location!.OriginalString);
        Assert.Equal(HttpStatusCode.Redirect, (await c2.GetAsync("/admin")).StatusCode);
        var wrong = await TestHttp.TwoFactorAsync(c2, step1.Headers.Location.OriginalString, "123456" == Totp.Compute(key) ? "654321" : "123456");
        Assert.Contains("Mã không đúng.", await wrong.Content.ReadAsStringAsync());
        var ok = await TestHttp.TwoFactorAsync(c2, step1.Headers.Location.OriginalString, Totp.Compute(key));
        Assert.Equal(HttpStatusCode.Redirect, ok.StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await c2.GetAsync("/admin")).StatusCode);
    }

    [Fact]
    public async Task BR205_recovery_code_works_once()
    {
        var (u, c) = await FreshUser(AppRoles.Analyst);
        var (_, html) = await Enable(c);
        var code = Regex.Match(html, "<li>([A-Z0-9]{5}-[A-Z0-9]{5})</li>").Groups[1].Value;

        async Task<HttpResponseMessage> WithRecovery()
        {
            var cl = app.Client();
            var step1 = await PasswordStep(cl, u.UserName!);
            var url = step1.Headers.Location!.OriginalString.Replace("?", "?UseRecovery=true&");
            return await TestHttp.TwoFactorAsync(cl, url, code.ToLowerInvariant().Replace("-", " "));
        }
        Assert.Equal(HttpStatusCode.Redirect, (await WithRecovery()).StatusCode);
        Assert.Contains("Mã không đúng.", await (await WithRecovery()).Content.ReadAsStringAsync());
    }

    [Theory]
    [InlineData(AppRoles.Rep, "/field")]
    [InlineData(AppRoles.Supervisor, "/admin")]
    public async Task BR205_rep_and_supervisor_not_forced(string role, string home)
    {
        var (_, c) = await FreshUser(role);
        Assert.Equal(HttpStatusCode.OK, (await c.GetAsync(home)).StatusCode);
        if (role == AppRoles.Supervisor)
        {
            // Giám sát tùy chọn: có lối vào từ trang đổi mật khẩu, bật được
            Assert.Contains("/account/two-factor/setup", await c.GetStringAsync("/account/change-password"));
            var setup = await c.GetStringAsync("/account/two-factor/setup");
            Assert.DoesNotContain("phải bật xác thực hai lớp", setup);
            Assert.Contains("Đã bật", (await Enable(c)).Html);
        }
    }
}
