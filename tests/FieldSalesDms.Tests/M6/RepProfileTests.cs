using System.Net;
using System.Text.Json;
using System.Text.RegularExpressions;
using FieldSalesDms.Web.Domain;
using FieldSalesDms.Web.Services;
using static FieldSalesDms.Tests.M6.KpiScenario;

namespace FieldSalesDms.Tests.M6;

/// <summary>A23 Hồ sơ chuyên viên (BR-118, 121..126, 220) tại /admin/doi-ngu/{id}.</summary>
[Collection(nameof(AppCollection))]
public class RepProfileTests(AppFixture app)
{
    private static string Profile(Guid id, string tab = "", string query = "?thang=2026-11") => $"/admin/doi-ngu/{id}{(tab == "" ? "" : "/" + tab)}{query}";

    [Fact]
    public async Task BR126_analyst_cannot_open_rep_profile_or_journey_handler()
    {
        var k = await TravelKit.CreateAsync(app);
        var c = await app.ClientAsync(M6Kit.Analyst);
        M6Kit.AssertDenied(await c.GetAsync(Profile(k.Rep.Id)));
        M6Kit.AssertDenied(await c.GetAsync(Profile(k.Rep.Id, "hanh-trinh")));
        M6Kit.AssertDenied(await c.GetAsync($"/admin/doi-ngu/{k.Rep.Id}?handler=Journey&ngay=2026-11-10"));
        M6Kit.AssertDenied(await c.GetAsync($"/admin/doi-ngu/{k.Rep.Id}?handler=Presences&kind=Outlet&id={k.Outlets[0]}&thang=2026-11"));
    }

    [Fact]
    public async Task BR126_analyst_cannot_call_journey_handler_even_with_kpi_view()
    {
        var k = await TravelKit.CreateAsync(app);
        var analyst = await app.NewUserAsync(AppRoles.Analyst);
        await app.GrantAsync(analyst.Id, Perm.KpiView);
        var c = await app.ClientAsync(analyst.PhoneNumber!);
        Assert.Equal(HttpStatusCode.OK, (await c.GetAsync(Profile(k.Rep.Id))).StatusCode); // xem điểm được, hành trình thì không
        M6Kit.AssertDenied(await c.GetAsync($"/admin/doi-ngu/{k.Rep.Id}?handler=Journey&ngay=2026-11-10"));
        M6Kit.AssertDenied(await c.GetAsync(Profile(k.Rep.Id, "hanh-trinh")));
        Assert.DoesNotContain("Lịch &amp; hành trình", await c.GetStringAsync(Profile(k.Rep.Id)));
    }

    [Fact]
    public async Task BR118_BR126_supervisor_sees_profile_without_score_block_and_BR51_other_branch_too()
    {
        var k = await TravelKit.CreateAsync(app);
        var mine = await app.NewSupervisorAsync(k.BranchId);
        var c = await app.ClientAsync(mine.PhoneNumber!);
        var html = await c.GetStringAsync(Profile(k.Rep.Id));
        Assert.Contains(k.Rep.FullName, html);
        Assert.DoesNotContain("Điểm KPI tháng", html);
        Assert.DoesNotContain("chart.umd", html);
        Assert.Equal(HttpStatusCode.OK, (await c.GetAsync(Profile(k.Rep.Id, "hanh-trinh", "?thang=2026-11&ngay=2026-11-10"))).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await c.GetAsync(Profile(k.Rep.Id, "hang-hoa"))).StatusCode);

        var other = await app.NewSupervisorAsync(await app.NewBranchAsync());
        Assert.Equal(HttpStatusCode.OK, (await (await app.ClientAsync(other.PhoneNumber!)).GetAsync(Profile(k.Rep.Id))).StatusCode);
        M6Kit.AssertDenied(await (await app.ClientAsync("0912000004")).GetAsync(Profile(k.Rep.Id)));
    }

    [Fact]
    public async Task BR220_rep_profile_has_no_review_tab()
    {
        var k = await TravelKit.CreateAsync(app, day: false);
        var c = await app.ClientAsync(M6Kit.Admin);
        Assert.Equal(HttpStatusCode.NotFound, (await c.GetAsync(Profile(k.Rep.Id, "nhan-xet"))).StatusCode);
        var html = await c.GetStringAsync(Profile(k.Rep.Id));
        Assert.DoesNotContain("Nhận xét", html);
        Assert.DoesNotContain("Giao việc", html);
    }

    [Fact]
    public async Task M6_acceptance_replay_follows_visit_time_order()
    {
        var k = await TravelKit.CreateAsync(app);
        var c = await app.ClientAsync(M6Kit.Admin);
        var list = await c.GetStringAsync("/admin/doi-ngu?q=" + Uri.EscapeDataString(k.Rep.FullName));
        Assert.Contains($"/admin/doi-ngu/{k.Rep.Id}", list);

        var day = await c.GetStringAsync(Profile(k.Rep.Id, "hanh-trinh", "?thang=2026-11&ngay=2026-11-10"));
        Assert.Contains("Thứ tự các điểm đã đến, không phải đường đi thật", day);
        Assert.Contains("Quãng đường ước tính", day);
        Assert.Contains("2,2 km", day);
        Assert.Contains("Khoảng trống 2 giờ 10 phút", day);

        using var json = JsonDocument.Parse(await c.GetStringAsync($"/admin/doi-ngu/{k.Rep.Id}?handler=Journey&ngay=2026-11-10"));
        var stops = json.RootElement.GetProperty("stops").EnumerateArray().ToList();
        Assert.Equal([1, 2, 3, 4, 5], stops.Select(s => s.GetProperty("seq").GetInt32()));
        var times = stops.Select(s => s.GetProperty("atUtc").GetDateTime()).ToList();
        Assert.Equal(times.Order(), times);
        Assert.Equal(["07:30", "08:10", "08:30", "10:40", "11:00"], stops.Select(s => s.GetProperty("at").GetString()));
    }

    [Fact]
    public async Task M6_acceptance_outlet_click_shows_all_presences_in_month()
    {
        var k = await TravelKit.CreateAsync(app, day: false);
        var o1 = k.Outlets[0];
        foreach (var d in new[] { 3, 12, 20 }) await k.VisitAsync(o1, Vn(new DateOnly(2026, 11, d), 9), d == 20 ? 0 : 10);
        var c = await app.ClientAsync(M6Kit.Admin);
        var places = await c.GetStringAsync(Profile(k.Rep.Id, "dia-diem"));
        Assert.Contains($"handler=Presences&amp;kind=Outlet&amp;id={o1}", places);
        var html = await c.GetStringAsync($"/admin/doi-ngu/{k.Rep.Id}?handler=Presences&kind=Outlet&id={o1}&thang=2026-11");
        Assert.Equal(3, Regex.Matches(html, "data-visit=").Count);
    }

    [Fact]
    public async Task Rep_profile_shows_kpi_names_not_codes_and_no_quota_word()
    {
        var s = await CreateAsync(app);
        await s.Use<KpiService, KpiMonthlyScore>(k => k.ComputeAsync(s.Rep.Id, Year, Month, MonthEnd));
        var html = await (await app.ClientAsync(M6Kit.Admin)).GetStringAsync($"/admin/doi-ngu/{s.Rep.Id}?thang=2037-11");
        Assert.Contains("Điểm KPI tháng", html);
        Assert.Contains("Doanh thu", html);
        Assert.Contains("Phiếu đúng vị trí", html);
        Assert.Contains("Chờ đối chiếu tháng được duyệt", html);
        Assert.Contains("phần mềm tự tính", html);
        Assert.Contains("92,98", html);
        Assert.DoesNotMatch(@"\bK(0[1-9]|1[0-2])\b", html);
        Assert.DoesNotContain("chỉ tiêu", html, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(">Result<", html);
    }
}
