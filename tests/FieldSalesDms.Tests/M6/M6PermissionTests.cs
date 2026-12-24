using System.Net;
using FieldSalesDms.Web.Domain;
using static FieldSalesDms.Tests.M6.KpiScenario;

namespace FieldSalesDms.Tests.M6;

/// <summary>
/// Bảng quyền các màn M6 qua HTTP (BR-118, 126, 144, 213): route × vai trò → mở được (200), bị từ chối (trang báo không có quyền) hoặc không có trang (404).
/// Phân hiệu B1, B2 riêng; Giám sát gán B1 (mặc định, và một người được cấp thêm quyền xem điểm); chuyên viên R1 ở B1, R2 ở B2. Dữ liệu dựng một lần cho cả lớp.
/// </summary>
[Collection(nameof(AppCollection))]
public class M6PermissionTests(AppFixture app)
{
    private static readonly DateOnly Today = new(2026, 11, 18);
    private const decimal R1Score = 87.65m;

    private sealed record World(TravelKit R1, TravelKit R2, AppUser Sup, AppUser SupKpi, AppUser Rep);
    private static World? _world;

    private async Task<World> WorldAsync()
    {
        if (_world is not null) return _world;
        var r1 = await TravelKit.CreateAsync(app);
        var r2 = await TravelKit.CreateAsync(app);
        var sup = await app.NewSupervisorAsync(r1.BranchId);
        var supKpi = await app.NewSupervisorAsync(r1.BranchId);
        await app.GrantAsync(supKpi.Id, Perm.KpiView);
        await app.ScoreAsync(r1.Rep.Id, Today.Year, Today.Month, R1Score, 15, grade: "B");
        return _world = new(r1, r2, sup, supKpi, r1.Rep);
    }

    private static string Route(string key, World w) => key switch
    {
        "team" => "/admin/doi-ngu",
        "team-kpi" => "/admin/doi-ngu/kpi",
        "kpi-settings" => "/admin/settings/kpi",
        "rep-own" => $"/admin/doi-ngu/{w.R1.Rep.Id}",
        "rep-other" => $"/admin/doi-ngu/{w.R2.Rep.Id}",
        "rep-reviews" => $"/admin/doi-ngu/{w.R1.Rep.Id}/nhan-xet",
        "journey" => $"/admin/doi-ngu/{w.R1.Rep.Id}/hanh-trinh?handler=Journey&ngay={TravelKit.Day:yyyy-MM-dd}",
        "live" => "/admin/truc-tiep",
        "live-events" => "/admin/truc-tiep?handler=Events&after=0",
        "tv" => "/admin/truc-tiep/trinh-chieu",
        "overview" => "/admin/tong-quan",
        "my-results" => "/field/toi/ket-qua",
        "trend" => "/admin/dien-bien",
        "trend-other" => $"/admin/dien-bien?k=b{w.R2.BranchId}",
        "trend-excel" => "/admin/dien-bien?handler=Excel",
        "daily" => "/admin/so-lieu-ngay/bao-cao",
        "day" => "/admin/so-lieu-ngay",
        "search" => "/admin/tim?q=diem",
        "analysis" => "/admin/bao-cao/phan-tich",
        "daily-excel" => "/admin/so-lieu-ngay/bao-cao?handler=Excel",
        "journey-placeholder" => "/admin/s/hanh-trinh",
        _ => throw new ArgumentOutOfRangeException(nameof(key)),
    };

    private async Task<HttpClient> ClientAsync(string role, World w) => role switch
    {
        "admin" => await app.ClientAsync(M6Kit.Admin),
        "sup" => await app.ClientAsync(w.Sup.PhoneNumber!),
        "sup-kpi" => await app.ClientAsync(w.SupKpi.PhoneNumber!),
        "analyst" => await app.ClientAsync(M6Kit.Analyst),
        _ => await app.ClientAsync(w.Rep.PhoneNumber!),
    };

    private static void Expect(string expected, HttpResponseMessage r, string what)
    {
        switch (expected)
        {
            case "200": Assert.True(r.StatusCode == HttpStatusCode.OK, $"{what}: mong 200, nhận {(int)r.StatusCode} {r.Headers.Location}"); break;
            case "404": Assert.True(r.StatusCode == HttpStatusCode.NotFound, $"{what}: mong 404, nhận {(int)r.StatusCode}"); break;
            default:
                Assert.True(r.StatusCode == HttpStatusCode.Redirect && r.Headers.Location!.PathAndQuery.StartsWith("/account/access-denied", StringComparison.OrdinalIgnoreCase),
                    $"{what}: mong bị từ chối, nhận {(int)r.StatusCode} {r.Headers.Location}");
                break;
        }
    }

    [Theory]
    //          route           admin  sup       sup-kpi   analyst   rep
    [InlineData("team",         "200", "denied", "denied", "denied", "denied")]
    [InlineData("team-kpi",     "200", "denied", "200",    "denied", "denied")]
    [InlineData("kpi-settings", "200", "denied", "denied", "denied", "denied")]
    [InlineData("rep-own",      "200", "200",    "200",    "denied", "denied")]
    [InlineData("rep-other",    "200", "200",    "200",    "denied", "denied")] // Giám sát xem cả phòng (BR-51)
    [InlineData("rep-reviews",  "404", "404",    "404",    "denied", "denied")]
    [InlineData("journey",      "200", "200",    "200",    "denied", "denied")]
    [InlineData("live",         "200", "200",    "200",    "denied", "denied")]
    [InlineData("live-events",  "200", "200",    "200",    "denied", "denied")]
    [InlineData("tv",           "200", "200",    "200",    "denied", "denied")]
    [InlineData("overview",     "200", "200",    "200",    "200",    "denied")]
    [InlineData("my-results",   "denied", "denied", "denied", "denied", "200")]
    [InlineData("trend",        "200", "200",    "200",    "denied", "denied")]
    [InlineData("trend-other",  "200", "200",    "200",    "denied", "denied")]
    [InlineData("trend-excel",  "200", "200",    "200",    "denied", "denied")]
    [InlineData("daily",        "200", "200",    "200",    "200",    "denied")]
    [InlineData("day",          "200", "200",    "200",    "200",    "denied")]
    [InlineData("search",       "200", "200",    "200",    "200",    "denied")]
    [InlineData("analysis",     "200", "denied", "denied", "200",    "denied")]
    [InlineData("daily-excel",  "200", "200",    "200",    "200",    "denied")]
    [InlineData("journey-placeholder", "404", "404", "404", "404", "denied")]
    public async Task BR118_BR126_BR213_route_access_matrix(string route, string admin, string sup, string supKpi, string analyst, string rep)
    {
        var w = await WorldAsync();
        using var _ = app.Clock.Freeze(Vn(Today, 10));
        foreach (var (role, expected) in new[] { ("admin", admin), ("sup", sup), ("sup-kpi", supKpi), ("analyst", analyst), ("rep", rep) })
        {
            var c = await ClientAsync(role, w);
            Expect(expected, await c.GetAsync(Route(route, w)), $"{role} {route}");
        }
    }

    // Liên kết đi sâu (ô số, hàng "từng người", phát hiện) không được dẫn tới trang người xem bị từ chối
    [Theory]
    [InlineData("sup")]
    [InlineData("analyst")]
    public async Task BR118_office_pages_only_link_to_pages_the_viewer_can_open(string role)
    {
        var w = await WorldAsync();
        using var _ = app.Clock.Freeze(Vn(Today, 10));
        var c = await ClientAsync(role, w);
        var links = new HashSet<string>();
        foreach (var page in new[] { "/admin", "/admin/tong-quan", "/admin/bao-cao", "/admin/bao-cao/phan-tich" })
        {
            var r = await c.GetAsync(page);
            if (r.StatusCode != HttpStatusCode.OK) continue;
            foreach (System.Text.RegularExpressions.Match m in System.Text.RegularExpressions.Regex.Matches(await r.Content.ReadAsStringAsync(), "href=\"(/admin[^\"#]*)\""))
                if (!m.Groups[1].Value.Contains("handler=")) links.Add(WebUtility.HtmlDecode(m.Groups[1].Value));
        }
        Assert.Contains(links, l => l.StartsWith("/admin/so-lieu-ngay") || l.StartsWith("/admin/bao-cao"));
        foreach (var l in links)
        {
            var r = await c.GetAsync(l);
            Assert.False(r.StatusCode == HttpStatusCode.Redirect && r.Headers.Location!.PathAndQuery.StartsWith("/account/access-denied", StringComparison.OrdinalIgnoreCase), $"{role}: {l} bị từ chối");
        }
    }

    [Fact]
    public async Task BR118_supervisor_sees_scores_only_with_kpi_view()
    {
        var w = await WorldAsync();
        using var _ = app.Clock.Freeze(Vn(Today, 10));
        var score = R1Score.ToString("0.##", System.Globalization.CultureInfo.GetCultureInfo("vi-VN"));
        var plain = WebUtility.HtmlDecode(await (await ClientAsync("sup", w)).GetStringAsync(Route("rep-own", w)));
        Assert.DoesNotContain("Điểm KPI tháng", plain);
        Assert.DoesNotContain(score, plain);
        var granted = WebUtility.HtmlDecode(await (await ClientAsync("sup-kpi", w)).GetStringAsync(Route("rep-own", w)));
        Assert.Contains("Điểm KPI tháng", granted);
        Assert.Contains(score, granted);
    }

    [Fact]
    public async Task BR118_supervisor_without_kpi_view_sees_no_score_anywhere()
    {
        var w = await WorldAsync();
        using var _ = app.Clock.Freeze(Vn(Today, 10));
        var score = R1Score.ToString("0.##", System.Globalization.CultureInfo.GetCultureInfo("vi-VN"));
        var c = await ClientAsync("sup", w);
        foreach (var url in new[] { "/admin", "/admin/tong-quan", Route("rep-own", w), Route("live", w), Route("tv", w), "/admin/bao-cao" })
        {
            var html = WebUtility.HtmlDecode(await c.GetStringAsync(url));
            Assert.DoesNotContain(score, html);
            Assert.DoesNotContain("Xếp loại & KPI", html);
        }
    }

    [Fact]
    public async Task BR126_analyst_sees_no_journey_anywhere()
    {
        var w = await WorldAsync();
        using var _ = app.Clock.Freeze(Vn(Today, 10));
        var c = await ClientAsync("analyst", w);
        foreach (var url in new[] { "/admin/ho-so", "/admin/tong-quan", "/admin/bao-cao" })
        {
            var html = await c.GetStringAsync(url);
            Assert.DoesNotContain("hanh-trinh", html);
            Assert.DoesNotContain("handler=Journey", html);
            Assert.DoesNotContain("truc-tiep", html);
        }
    }

    [Fact]
    public async Task BR213_expired_live_grant_no_longer_opens_live_map()
    {
        var analyst = await app.NewUserAsync(AppRoles.Analyst);
        var admin = await app.UserIdAsync(M6Kit.Admin);
        await Db(app, async db =>
        {
            db.UserPermissions.Add(new UserPermission { UserId = analyst.Id, Permission = Perm.MapLive, Granted = true, ExpiresOn = new DateOnly(2026, 11, 17), Reason = "Thử", CreatedAtUtc = DateTime.UtcNow, CreatedById = admin });
            return await db.SaveChangesAsync();
        });
        var c = await app.ClientAsync(analyst.PhoneNumber!);
        using (app.Clock.Freeze(Vn(new(2026, 11, 17), 10)))
            Assert.Equal(HttpStatusCode.OK, (await c.GetAsync("/admin/truc-tiep")).StatusCode);
        using (app.Clock.Freeze(Vn(Today, 10)))
            M6Kit.AssertDenied(await c.GetAsync("/admin/truc-tiep"));
    }

    [Fact]
    public async Task BR213_analyst_granted_travel_gets_journey_item_pointing_to_real_page()
    {
        var analyst = await app.NewUserAsync(AppRoles.Analyst);
        var admin = await app.UserIdAsync(M6Kit.Admin);
        await Db(app, async db =>
        {
            db.UserPermissions.Add(new UserPermission { UserId = analyst.Id, Permission = Perm.TravelView, Granted = true, ExpiresOn = Today.AddDays(10), Reason = "Thử", CreatedAtUtc = DateTime.UtcNow, CreatedById = admin });
            return await db.SaveChangesAsync();
        });
        using var _ = app.Clock.Freeze(Vn(Today, 10));
        var html = WebUtility.HtmlDecode(await (await app.ClientAsync(analyst.PhoneNumber!)).GetStringAsync("/admin/ho-so"));
        Assert.Contains("Hành trình chuyên viên", html);
        Assert.Contains("href=\"/admin/ke-hoach\"", html);
        Assert.DoesNotContain("/admin/s/hanh-trinh", html);
    }
}
