using System.Net;
using System.Text.RegularExpressions;

namespace FieldSalesDms.Tests.M8;

/// <summary>Header bảo mật, CSP có nonce, không có thuộc tính sự kiện nội tuyến, tên điểm bán chứa HTML được mã hóa (security.md, Task 4 M8).</summary>
[Collection(nameof(AppCollection))]
public partial class SecurityHeaderTests(AppFixture app)
{
    [GeneratedRegex("'nonce-([^']+)'")]
    private static partial Regex NonceIn();

    [GeneratedRegex("<script\\b[^>]*>", RegexOptions.IgnoreCase)]
    private static partial Regex ScriptTag();

    [GeneratedRegex("<[a-z][^>]*\\s(on[a-z]+|hx-on[:a-z-]*)\\s*=", RegexOptions.IgnoreCase)]
    private static partial Regex InlineHandler();

    [GeneratedRegex("href=\"(/(?:admin|field)[^\"#?]*)\"")]
    private static partial Regex Links();

    private static void AssertHeaders(HttpResponseMessage r)
    {
        var csp = string.Join(";", r.Headers.GetValues("Content-Security-Policy"));
        Assert.Contains("'nonce-", csp);
        Assert.Contains("frame-ancestors 'none'", csp);
        Assert.Contains("object-src 'none'", csp);
        Assert.DoesNotContain("'unsafe-eval'", csp);
        Assert.Matches("script-src 'self' 'nonce-[^']+';", csp);
        Assert.Equal("nosniff", r.Headers.GetValues("X-Content-Type-Options").Single());
        Assert.Equal("same-origin", r.Headers.GetValues("Referrer-Policy").Single());
        Assert.Contains("camera=(self)", r.Headers.GetValues("Permissions-Policy").Single());
    }

    [Fact]
    public async Task Security_headers_present_on_every_response()
    {
        AssertHeaders(await app.Client().GetAsync("/account/login"));
        AssertHeaders(await (await app.ClientAsync("0912000001")).GetAsync("/admin"));
        AssertHeaders(await (await app.ClientAsync("0912000004")).GetAsync("/field"));
        AssertHeaders(await app.Client().GetAsync("/css/site.css"));
        // Nền bản đồ trong cấu hình Map:* được phép làm ảnh
        var csp = string.Join(";", (await app.Client().GetAsync("/account/login")).Headers.GetValues("Content-Security-Policy"));
        Assert.Contains("https://tile.openstreetmap.org", csp);
    }

    [Fact]
    public async Task Security_nonce_differs_per_request_and_matches_script_tags()
    {
        var c = await app.ClientAsync("0912000002");
        var nonces = new List<string>();
        foreach (var url in new[] { "/admin", "/admin" , "/admin/diem-ban" })
        {
            var r = await c.GetAsync(url);
            var nonce = NonceIn().Match(string.Join(";", r.Headers.GetValues("Content-Security-Policy"))).Groups[1].Value;
            Assert.NotEmpty(nonce);
            nonces.Add(nonce);
            var html = await r.Content.ReadAsStringAsync();
            var tags = ScriptTag().Matches(html).Select(m => m.Value).ToList();
            Assert.NotEmpty(tags);
            Assert.All(tags, t => Assert.Contains($"nonce=\"{nonce}\"", t));
            Assert.Contains($"\"inlineScriptNonce\":\"{nonce}\"", WebUtility.HtmlDecode(html));
        }
        Assert.Equal(nonces.Count, nonces.Distinct().Count());
    }

    [Theory]
    [InlineData("0912000001")]
    [InlineData("0912000002")]
    [InlineData("0912000003")]
    [InlineData("0912000004")]
    public async Task Security_no_inline_event_handlers_in_pages(string phone)
    {
        var c = await app.ClientAsync(phone);
        var start = phone == "0912000004" ? "/field" : "/admin";
        var seen = new HashSet<string>();
        var queue = new Queue<string>([start]);
        // Đi theo menu và đường dẫn trên trang, tối đa 60 trang mỗi vai trò
        while (queue.Count > 0 && seen.Count < 60)
        {
            var url = queue.Dequeue();
            if (!seen.Add(url)) continue;
            var r = await c.GetAsync(url);
            if (r.StatusCode == HttpStatusCode.Redirect && r.Headers.Location?.OriginalString is { } to && to.StartsWith(start, StringComparison.Ordinal)) { queue.Enqueue(to); continue; }
            if (r.StatusCode != HttpStatusCode.OK || r.Content.Headers.ContentType?.MediaType != "text/html") continue;
            var html = await r.Content.ReadAsStringAsync();
            var bad = InlineHandler().Match(html);
            Assert.False(bad.Success, $"{url}: {bad.Value}");
            Assert.DoesNotContain("js:{", html);
            Assert.DoesNotContain("<script>", html);
            foreach (Match m in Links().Matches(html))
                if (!m.Groups[1].Value.Contains("/export", StringComparison.OrdinalIgnoreCase) && !seen.Contains(m.Groups[1].Value)) queue.Enqueue(m.Groups[1].Value);
        }
        Assert.True(seen.Count >= 5, string.Join(", ", seen));
    }

    [Fact]
    public async Task Security_outlet_name_with_html_is_encoded()
    {
        var id = await app.NewOutletAsync("<img src=x onerror=alert(1)>Quán Thử");
        var c = await app.ClientAsync("0912000001");
        var html = await c.GetStringAsync($"/admin/diem-ban/{id}");
        Assert.DoesNotContain("<img src=x", html);
        Assert.Contains("&lt;img src=x", html);
        var json = await c.GetStringAsync("/admin/diem-ban?handler=InView");
        Assert.DoesNotContain("<img src=x", json);
    }
}
