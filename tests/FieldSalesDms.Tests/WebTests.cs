using System.Net;

namespace FieldSalesDms.Tests;

/// <summary>Nghiệm thu M0: đăng nhập bằng mỗi vai trò thấy đúng khu và đúng menu (docs/roadmap.md).</summary>
[Collection(nameof(AppCollection))]
public class WebTests(AppFixture app)
{
    private HttpClient Client() => app.Client();

    [Fact]
    public async Task Anonymous_is_sent_to_login()
    {
        var r = await Client().GetAsync("/admin");
        Assert.Equal(HttpStatusCode.Redirect, r.StatusCode);
        Assert.StartsWith("/account/login", r.Headers.Location!.PathAndQuery);
    }

    [Theory]
    [InlineData("0912000001", "/admin", "Điều hành")]
    [InlineData("0912000002", "/admin", "Việc cần làm")]
    [InlineData("0912000003", "/admin", "Đã yêu cầu, chưa xong")] // nhãn cố định của Hồ sơ cần xử lý; tên lỗi như "Thiếu ảnh check-in" chỉ hiện khi test khác đã tạo phiếu thiếu ảnh
    [InlineData("0912 000 004", "/field", "Hôm nay")]
    public async Task Each_role_lands_on_its_own_area_and_menu(string phone, string area, string home)
    {
        var c = Client();
        var r = await TestHttp.LoginAsync(c, phone);
        Assert.Equal(HttpStatusCode.Redirect, r.StatusCode);
        var root = await c.GetAsync(r.Headers.Location!);
        Assert.Equal(area, root.Headers.Location!.OriginalString);
        var res = await c.GetAsync(area);
        if (res.StatusCode == HttpStatusCode.Redirect) res = await c.GetAsync(res.Headers.Location!); // Tổng hợp: /admin → /admin/ho-so
        var html = await res.Content.ReadAsStringAsync();
        Assert.Contains(home, html);
        Assert.DoesNotContain(">Admin<", html); // không hiện mã vai trò nội bộ
    }

    [Fact]
    public async Task Rep_cannot_open_office_pages()
    {
        var c = Client();
        await TestHttp.LoginAsync(c, "0912000004");
        var r = await c.GetAsync("/admin/settings");
        Assert.Equal(HttpStatusCode.Redirect, r.StatusCode);
        Assert.StartsWith("/account/access-denied", r.Headers.Location!.PathAndQuery);
    }

    [Fact]
    public async Task Analyst_cannot_open_settings()
    {
        var c = Client();
        await TestHttp.LoginAsync(c, "0912000003");
        var r = await c.GetAsync("/admin/settings");
        Assert.StartsWith("/account/access-denied", r.Headers.Location!.PathAndQuery);
    }

    [Fact]
    public async Task BR210_new_account_must_change_password_before_anything_else()
    {
        var c = Client();
        var r = await TestHttp.LoginAsync(c, "0912000005");
        Assert.Equal("/account/change-password", r.Headers.Location!.OriginalString);
        var other = await c.GetAsync("/field");
        Assert.Equal("/account/change-password", other.Headers.Location!.OriginalString);
    }

    [Fact]
    public async Task Wrong_password_shows_vietnamese_error()
    {
        var c = Client();
        var r = await TestHttp.LoginAsync(c, "0912000001", "sai mat khau roi");
        Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        Assert.Contains("Số điện thoại hoặc mật khẩu không đúng.", WebUtility.HtmlDecode(await r.Content.ReadAsStringAsync()));
    }

    [Fact]
    public async Task Health_endpoint_is_public()
    {
        var r = await Client().GetAsync("/healthz");
        Assert.Equal(HttpStatusCode.OK, r.StatusCode);
    }

    [Fact]
    public async Task Saved_setting_row_is_marked_for_highlight()
    {
        var c = Client();
        await TestHttp.LoginAsync(c, "0912000002");
        var r = await TestHttp.PostFormAsync(c, "/admin/settings?handler=Save&key=BackfillMaxDays",
            new() { ["value"] = "2", ["reason"] = "Kiểm tra giao diện" });
        var html = await r.Content.ReadAsStringAsync();
        Assert.Contains("id=\"set-BackfillMaxDays\" class=\"saved\"", html);
        Assert.Contains("swap:120ms", html);
    }
}
