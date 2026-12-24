using System.Net;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;

namespace FieldSalesDms.Tests.M8;

/// <summary>Mọi trang /admin từ chối chuyên viên, mọi trang /field từ chối người văn phòng (security.md: phân quyền theo thư mục).</summary>
[Collection(nameof(AppCollection))]
public partial class RouteAuthorizationMatrixTests(AppFixture app)
{
    [GeneratedRegex("\\{([^}:?]+)(:(regex\\([^}]*\\)|[^}?]+))?\\??\\}")]
    private static partial Regex Param();

    [GeneratedRegex("regex\\(\\^\\(([^|)]+)")]
    private static partial Regex FirstChoice();

    private IReadOnlyList<string> Routes(string prefix) =>
        app.Factory.Services.GetRequiredService<EndpointDataSource>().Endpoints.OfType<RouteEndpoint>()
            .Where(e => e.Metadata.GetMetadata<PageActionDescriptor>() is not null)
            .Select(e => "/" + e.RoutePattern.RawText!.TrimStart('/'))
            .Where(r => r.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
            .Select(r => Param().Replace(r, m => m.Groups[3].Value switch
            {
                var t when t.StartsWith("int", StringComparison.Ordinal) || t.StartsWith("long", StringComparison.Ordinal) => "1",
                var t when t.StartsWith("guid", StringComparison.Ordinal) => Guid.Empty.ToString(),
                var t when FirstChoice().Match(t) is { Success: true } m2 => m2.Groups[1].Value,
                _ => "x",
            }))
            .Distinct().Order().ToList();

    [Fact]
    public async Task Every_admin_page_denies_rep_and_every_field_page_denies_office()
    {
        var admin = Routes("/admin");
        var field = Routes("/field");
        Assert.True(admin.Count > 50, $"{admin.Count} trang /admin");
        Assert.True(field.Count > 10, $"{field.Count} trang /field");

        var rep = await app.ClientAsync("0912000004");
        foreach (var url in admin) await AssertDenied(rep, url);
        foreach (var phone in new[] { "0912000001", "0912000002", "0912000003" })
        {
            var office = await app.ClientAsync(phone);
            foreach (var url in field) await AssertDenied(office, url);
        }

        // Chưa đăng nhập: mọi trang về trang đăng nhập
        var anon = app.Client();
        foreach (var url in admin.Concat(field))
        {
            var r = await anon.GetAsync(url);
            Assert.True(r.StatusCode == HttpStatusCode.Redirect && r.Headers.Location!.OriginalString.Contains("/account/login", StringComparison.Ordinal), $"{url} → {(int)r.StatusCode}");
        }
    }

    private static async Task AssertDenied(HttpClient c, string url)
    {
        var r = await c.GetAsync(url);
        Assert.True(r.StatusCode == HttpStatusCode.Redirect && r.Headers.Location!.OriginalString.Contains("/account/access-denied", StringComparison.Ordinal),
            $"{url} → {(int)r.StatusCode} {r.Headers.Location}");
    }
}
