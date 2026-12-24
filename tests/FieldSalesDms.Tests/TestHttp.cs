using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Mvc.Testing;

namespace FieldSalesDms.Tests;

/// <summary>Đăng nhập và gửi form như trình duyệt, không tự đi theo chuyển hướng.</summary>
public static partial class TestHttp
{
    [GeneratedRegex("name=\"xsrf\" content=\"([^\"]+)\"")]
    private static partial Regex Meta();

    [GeneratedRegex("name=\"__RequestVerificationToken\" type=\"hidden\" value=\"([^\"]+)\"")]
    private static partial Regex Hidden();

    /// <summary>Cookie đăng nhập luôn có Secure (M8), trình duyệt và HttpClient chỉ gửi lại qua HTTPS; TestServer nhận https mà không cần chứng chỉ.</summary>
    public static readonly Uri Https = new("https://localhost");

    public static HttpClient Client(this AppFixture app) =>
        app.Factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false, BaseAddress = TestHttp.Https });

    public static async Task<HttpClient> ClientAsync(this AppFixture app, string phone)
    {
        var c = app.Client();
        await LoginAsync(c, phone);
        return c;
    }

    /// <summary>Khóa ứng dụng xác thực của tài khoản thử đã bật hai lớp, theo số điện thoại (BR-205).</summary>
    public static readonly System.Collections.Concurrent.ConcurrentDictionary<string, string> AuthenticatorKeys = new();

    /// <summary>Đăng nhập; tài khoản có hai lớp thì nhập luôn mã TOTP. Trả phản hồi cuối (chuyển tới trang đích).</summary>
    public static async Task<HttpResponseMessage> LoginAsync(HttpClient c, string phone, string password = AppFixture.Password)
    {
        var r = await c.PostAsync("/account/login", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["Phone"] = phone, ["Password"] = password, ["Remember"] = "false",
            ["__RequestVerificationToken"] = await TokenAsync(c, "/account/login"),
        }));
        if (r.StatusCode != System.Net.HttpStatusCode.Redirect || r.Headers.Location?.OriginalString.Contains("/account/two-factor/login") != true) return r;
        if (!AuthenticatorKeys.TryGetValue(FieldSalesDms.Web.Services.PhoneNumber.Normalize(phone) ?? phone, out var key)) return r;
        return await TwoFactorAsync(c, r.Headers.Location.OriginalString, Totp.Compute(key));
    }

    /// <summary>Gửi mã ở bước hai của đăng nhập.</summary>
    public static async Task<HttpResponseMessage> TwoFactorAsync(HttpClient c, string url, string code)
    {
        var form = new Dictionary<string, string> { ["Code"] = code, ["__RequestVerificationToken"] = await TokenAsync(c, url) };
        foreach (var (k, v) in Microsoft.AspNetCore.WebUtilities.QueryHelpers.ParseQuery(new Uri(Https, url).Query)) form[k] = v.ToString();
        return await c.PostAsync(url, new FormUrlEncodedContent(form));
    }

    /// <summary>Tài khoản chưa bật hai lớp mà bị bắt bật (Trưởng phòng, Tổng hợp tạo ở CSDL riêng): đọc khóa trên trang, nhập mã, nhớ khóa.</summary>
    public static async Task EnableTwoFactorAsync(HttpClient c, string phone)
    {
        var html = await c.GetStringAsync("/account/two-factor/setup");
        var key = System.Text.RegularExpressions.Regex.Match(html, "secret=([A-Z2-7]+)").Groups[1].Value;
        var r = await c.PostAsync("/account/two-factor/setup", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["Code"] = Totp.Compute(key), ["__RequestVerificationToken"] = await TokenAsync(c, "/account/two-factor/setup"),
        }));
        if (!(await r.Content.ReadAsStringAsync()).Contains("Đã bật")) throw new InvalidOperationException("Không bật được hai lớp");
        AuthenticatorKeys[phone] = key;
    }

    /// <summary>Mã chống giả mạo lấy từ trang url.</summary>
    public static async Task<string> TokenAsync(HttpClient c, string url)
    {
        var html = await c.GetStringAsync(url);
        var m = Hidden().Match(html) is { Success: true } h ? h : Meta().Match(html);
        return m.Success ? m.Groups[1].Value : throw new InvalidOperationException($"Không thấy mã chống giả mạo ở {url}");
    }

    /// <summary>Gửi ảnh như photo.js. Thành công thì đọc mã ảnh bằng PhotoIdAsync.</summary>
    public static async Task<HttpResponseMessage> UploadPhotoAsync(HttpClient c, byte[] bytes, string kind = "ReceiptDocument")
    {
        var file = new ByteArrayContent(bytes);
        file.Headers.ContentType = new("image/jpeg");
        var req = new HttpRequestMessage(HttpMethod.Post, $"/field/photos?kind={kind}") { Content = new MultipartFormDataContent { { file, "file", "anh.jpg" } } };
        req.Headers.Add("RequestVerificationToken", await TokenAsync(c, "/field"));
        return await c.SendAsync(req);
    }

    public static async Task<Guid> PhotoIdAsync(HttpResponseMessage r)
    {
        r.EnsureSuccessStatusCode();
        using var json = System.Text.Json.JsonDocument.Parse(await r.Content.ReadAsStringAsync());
        return json.RootElement.GetProperty("id").GetGuid();
    }

    public static async Task<string> ErrorAsync(HttpResponseMessage r)
    {
        using var json = System.Text.Json.JsonDocument.Parse(await r.Content.ReadAsStringAsync());
        return json.RootElement.GetProperty("error").GetString()!;
    }

    /// <summary>POST như htmx. tokenUrl là trang đang mở, mặc định là chính đường dẫn của url.</summary>
    public static async Task<HttpResponseMessage> PostFormAsync(HttpClient c, string url, Dictionary<string, string> form, string? tokenUrl = null)
    {
        var req = new HttpRequestMessage(HttpMethod.Post, url) { Content = new FormUrlEncodedContent(form) };
        req.Headers.Add("RequestVerificationToken", await TokenAsync(c, tokenUrl ?? url.Split('?')[0]));
        req.Headers.Add("HX-Request", "true");
        return await c.SendAsync(req);
    }
}
