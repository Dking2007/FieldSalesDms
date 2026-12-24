using System.Net;
using System.Text.Json;
using FieldSalesDms.Web.Domain;
using FieldSalesDms.Web.Services;
using Microsoft.EntityFrameworkCore;
using static FieldSalesDms.Tests.M6.KpiScenario;

namespace FieldSalesDms.Tests.M6;

/// <summary>Điều hành đi sâu 5 cấp (navigation.md §3): /admin (cấp 1, Trưởng phòng), /admin/dieu-hanh/{cấp}/{mã}.</summary>
[Collection(nameof(AppCollection))]
public class DrillDownTests(AppFixture app)
{
    private static readonly DateOnly Today = new(2026, 11, 18);
    private static readonly Period November = Period.Of(PeriodKind.Month, Today);

    private async Task<(TravelKit Kit, AppUser Sup, int AreaId)> KitAsync()
    {
        var k = await TravelKit.CreateAsync(app, day: false);
        var sup = await app.NewSupervisorAsync(k.BranchId);
        var area = await Db(app, db => db.SalesAreaCommunes.Where(c => c.CommuneId == k.CommuneId).Select(c => c.SalesAreaId).FirstAsync());
        await k.VisitAsync(k.Outlets[0], Vn(new(2026, 11, 3), 9), 10);
        await k.VisitAsync(k.Outlets[1], Vn(new(2026, 11, 4), 9), 20);
        await k.VisitAsync(k.Outlets[1], Vn(new(2026, 11, 5), 9), 5);
        return (k, sup, area);
    }

    private async Task<DrillView?> ViewAsync(Guid userId, DrillLevel level, object? id, Period? p = null)
    {
        using var _ = app.Clock.Freeze(Vn(Today, 15));
        return await app.AsAsync<DrillDownService, DrillView?>(userId, (d, s) => d.GetAsync(s.OnlyBranch(s.DefaultBranchId), level, id?.ToString(), p ?? November, ColorBy.PctVsLastYear, Today)); // số chỉ của phân hiệu được giao, không lẫn test khác
    }

    [Theory]
    [InlineData(null, "none", null)]
    [InlineData(4.0, "good", "104%")]
    [InlineData(-3.0, "good", "97%")]
    [InlineData(-3.1, "watch", "97%")]
    [InlineData(-15.0, "watch", "85%")]
    [InlineData(-15.1, "weak", "85%")]
    public void Drill_pct_colour_and_badge_follow_mockup_thresholds(double? pct, string band, string? badge)
    {
        var p = (decimal?)pct;
        Assert.Equal((band, badge), (DrillDownService.BandOfPct(p), DrillDownService.RatioBadge(p)));
    }

    [Fact]
    public async Task Drill_level_numbers_add_up_to_parent()
    {
        var (k, sup, area) = await KitAsync();
        var company = (await ViewAsync(sup.Id, DrillLevel.Company, null))!;
        var branchNode = Assert.Single(company.Nodes);
        Assert.Equal(35m, branchNode.Value);
        Assert.Equal(35m, company.Strip.Single(t => t.Label == "Sản lượng").Value);
        var branch = (await ViewAsync(sup.Id, DrillLevel.Branch, k.BranchId))!;
        Assert.Equal(35m, branch.Nodes.Sum(n => n.Value));
        Assert.Equal(35m, branch.Strip.Single(t => t.Label == "Sản lượng").Value);
        var areaView = (await ViewAsync(sup.Id, DrillLevel.Area, area))!;
        Assert.Equal(35m, areaView.Nodes.Sum(n => n.Value));
        Assert.Equal(3, areaView.Nodes.Count);
        Assert.Equal(3m, areaView.Strip.Single(t => t.Label == "Điểm rải").Value);
        Assert.Equal(35m, (await app.AsAsync<ReportService, SalesTotals>(sup.Id, (r, s) => r.TotalsAsync(s, November.From, Today, k.BranchId))).Quantity);
    }

    [Fact]
    public async Task Drill_breadcrumb_for_rep_level()
    {
        var (k, sup, area) = await KitAsync();
        var v = (await ViewAsync(await app.UserIdAsync(M6Kit.Admin), DrillLevel.Rep, k.Rep.Id))!;
        var areaName = await Db(app, db => db.SalesAreas.Where(a => a.Id == area).Select(a => a.Name).FirstAsync());
        var branchName = await Db(app, db => db.Branches.Where(b => b.Id == k.BranchId).Select(b => b.Name).FirstAsync());
        Assert.Equal(["Toàn phòng", "Phân hiệu " + branchName, "Khu vực " + areaName, "Hành trình " + k.Rep.FullName], v.Crumbs.Select(c => c.Title));
        Assert.StartsWith("/admin?", v.Crumbs[0].Href);
        Assert.StartsWith($"/admin/dieu-hanh/phan-hieu/{k.BranchId}?", v.Crumbs[1].Href);
        Assert.StartsWith($"/admin/dieu-hanh/khu-vuc/{area}?", v.Crumbs[2].Href);
        Assert.Null(v.Crumbs[3].Href);
        Assert.Equal(new LiveScope(k.BranchId, area, k.Rep.Id), v.LiveScope);
    }

    [Fact]
    public async Task Drill_period_query_kept_on_child_links()
    {
        var (k, sup, area) = await KitAsync();
        var week = Period.Parse("tuan", "2026-11-18", Today);
        foreach (var (level, id) in new (DrillLevel, object?)[] { (DrillLevel.Company, null), (DrillLevel.Branch, k.BranchId), (DrillLevel.Area, area) })
        {
            var v = (await ViewAsync(sup.Id, level, id, week))!;
            Assert.NotEmpty(v.Nodes);
            Assert.All(v.Nodes, n => Assert.Contains("ky=tuan&ngay=2026-11-16", n.Href));
        }
        var html = await (await app.ClientAsync(sup.PhoneNumber!)).GetStringAsync($"/admin/dieu-hanh/phan-hieu/{k.BranchId}?ky=tuan&ngay=2026-11-18");
        Assert.Contains($"/admin/dieu-hanh/khu-vuc/{area}?ky=tuan&amp;ngay=2026-11-16", html);
    }

    [Fact]
    public async Task Drill_branch_centroid_is_mean_of_outlet_coordinates()
    {
        var (k, sup, _) = await KitAsync();
        var node = Assert.Single((await ViewAsync(sup.Id, DrillLevel.Company, null))!.Nodes);
        Assert.Equal(21.02, node.Lat, 6); // 21.01, 21.02, 21.03
        Assert.Equal(105.8, node.Lng, 6);
        Assert.Equal("branch", node.Kind);
    }

    [Fact]
    public async Task Drill_map_handler_returns_null_boundary_when_geojson_missing()
    {
        var (k, _, area) = await KitAsync();
        var c = await app.ClientAsync(M6Kit.Admin);
        foreach (var url in new[] { "/admin?handler=Map", $"/admin/dieu-hanh/phan-hieu/{k.BranchId}?handler=Map&ky=thang&ngay=2026-11-01" })
        {
            using var json = JsonDocument.Parse(await c.GetStringAsync(url));
            Assert.Equal(JsonValueKind.Null, json.RootElement.GetProperty("boundary").ValueKind);
            Assert.Equal(JsonValueKind.Array, json.RootElement.GetProperty("nodes").ValueKind);
        }
        using var areaJson = JsonDocument.Parse(await c.GetStringAsync($"/admin/dieu-hanh/khu-vuc/{area}?handler=Map&ky=thang&ngay=2026-11-01"));
        Assert.Equal(3, areaJson.RootElement.GetProperty("nodes").GetArrayLength());
        Assert.Contains("ranh giới", await c.GetStringAsync($"/admin/dieu-hanh/phan-hieu/{k.BranchId}"));
    }

    [Fact]
    public async Task Drill_map_json_carries_eight_full_weeks_matching_the_side_table()
    {
        var (k, sup, _) = await KitAsync();
        var c = await app.ClientAsync(sup.PhoneNumber!);
        string body;
        using (app.Clock.Freeze(Vn(Today, 15))) body = await c.GetStringAsync($"/admin/dieu-hanh/phan-hieu/{k.BranchId}?handler=Map&ky=thang&ngay=2026-11-01");
        using var json = JsonDocument.Parse(body);
        var node = Assert.Single(json.RootElement.GetProperty("nodes").EnumerateArray());
        var side = Assert.Single((await ViewAsync(sup.Id, DrillLevel.Branch, k.BranchId))!.Side);
        Assert.Equal(35, side.Pace!.Weeks.Sum());
        Assert.Equal(side.Pace!.Weeks, node.GetProperty("weeks").EnumerateArray().Select(w => w.GetInt32()));
        Assert.Equal(DrillDownService.SparkWeeks, side.Pace.Weeks.Count);
        Assert.Equal("2026-09-21", json.RootElement.GetProperty("weeksFrom").GetString()); // thứ Hai, 8 tuần trước tuần 16/11
    }

    [Fact]
    public async Task BR51_supervisor_opens_every_level_of_other_branch()
    {
        var (k1, sup, _) = await KitAsync();
        var (k2, _, area2) = await KitAsync();
        var c = await app.ClientAsync(sup.PhoneNumber!);
        Assert.Equal(HttpStatusCode.OK, (await c.GetAsync($"/admin/dieu-hanh/phan-hieu/{k1.BranchId}")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await c.GetAsync($"/admin/dieu-hanh/phan-hieu/{k2.BranchId}")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await c.GetAsync($"/admin/dieu-hanh/phan-hieu/{k2.BranchId}?handler=Map")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await c.GetAsync($"/admin/dieu-hanh/khu-vuc/{area2}")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await c.GetAsync($"/admin/dieu-hanh/chuyen-vien/{k2.Rep.Id}")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await c.GetAsync($"/admin/dieu-hanh/diem-ban/{k2.Outlets[0]}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await c.GetAsync("/admin/dieu-hanh/phan-hieu/999999")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await c.GetAsync("/admin/dieu-hanh/chuyen-vien/khong-phai-ma")).StatusCode);
        var rep = await (await app.ClientAsync("0912000004")).GetAsync($"/admin/dieu-hanh/phan-hieu/{k1.BranchId}");
        Assert.NotEqual(HttpStatusCode.OK, rep.StatusCode);
    }

    [Fact]
    public async Task BR126_rep_level_without_travel_permission_shows_outlets_not_journey()
    {
        var k = await TravelKit.CreateAsync(app); // có hành trình ngày 10/11
        var admin = await app.UserIdAsync(M6Kit.Admin);
        var p = Period.Parse("ngay", "2026-11-10", Today);
        var hasTravel = await app.AsAsync<KpiAccess, bool>(admin, (a, s) => a.CanViewTravelAsync(s, k.Rep.Id));
        var v = (await ViewAsync(admin, DrillLevel.Rep, k.Rep.Id, p))!;
        if (hasTravel) Assert.Contains(v.Nodes, n => n.Kind == "stop" && n.Seq == 1);
        else Assert.DoesNotContain(v.Nodes, n => n.Kind == "stop");
        var sup = await app.NewSupervisorAsync(k.BranchId);
        await app.GrantAsync(sup.Id, Perm.TravelView);
        var withGrant = (await ViewAsync(sup.Id, DrillLevel.Rep, k.Rep.Id, p))!;
        Assert.Equal([1, 2, 4, 5], withGrant.Nodes.Where(n => n.Kind == "stop").Select(n => n.Seq!.Value)); // phiếu thứ 3 nhập bù, không có tọa độ
        Assert.Contains("không phải đường đi thật", withGrant.Note);
    }

    [Fact]
    public async Task Drill_outlet_level_has_full_profile_link()
    {
        var (k, sup, _) = await KitAsync();
        var v = (await ViewAsync(sup.Id, DrillLevel.Outlet, k.Outlets[0]))!;
        Assert.Equal($"/admin/diem-ban/{k.Outlets[0]}", v.FullHref);
        Assert.Equal("Hành trình " + k.Rep.FullName, v.Crumbs[^2].Title);
        Assert.Contains(v.Strip, t => t.Label == "Chu kỳ mua");
        var html = await (await app.ClientAsync(sup.PhoneNumber!)).GetStringAsync($"/admin/dieu-hanh/diem-ban/{k.Outlets[0]}");
        Assert.Contains("Mở đầy đủ", html);
        Assert.Contains("Lên một cấp", html);
    }

    [Fact]
    public async Task Admin_home_is_operations_map_supervisor_home_is_todo()
    {
        var admin = await (await app.ClientAsync(M6Kit.Admin)).GetStringAsync("/admin");
        Assert.Contains("id=\"omap\"", admin);
        Assert.Contains("Phân hiệu, chậm nhất trước", admin);
        Assert.Contains("/admin/tong-quan", admin);
        var sup = await (await app.ClientAsync("0912000002")).GetStringAsync("/admin");
        Assert.Contains("Việc cần làm", sup);
        Assert.DoesNotContain("id=\"omap\"", sup);
        Assert.Equal(HttpStatusCode.NotFound, (await (await app.ClientAsync("0912000002")).GetAsync("/admin?handler=Map")).StatusCode);
    }

    [Fact]
    public async Task Geo_endpoint_rejects_path_traversal()
    {
        var c = await app.ClientAsync(M6Kit.Admin);
        foreach (var url in new[] { "/geo/..%2Fappsettings.json", "/geo/..%2F..%2Fappsettings.geojson", "/geo/provinces.geojson", "/geo/Provinces.GEOJSON", "/geo/a.json" })
            Assert.Equal(HttpStatusCode.NotFound, (await c.GetAsync(url)).StatusCode);
        Assert.Null(new GeoBoundaryService(new Microsoft.Extensions.Configuration.ConfigurationBuilder().Build()).Resolve("../appsettings.geojson"));
    }

    [Fact]
    public async Task Geo_endpoint_serves_file_with_cache_header_to_office_only()
    {
        var dir = Path.Combine(AppContext.BaseDirectory, "geo");
        Directory.CreateDirectory(dir);
        var name = $"test-{Guid.NewGuid():N}.geojson";
        await File.WriteAllTextAsync(Path.Combine(dir, name), "{\"type\":\"FeatureCollection\",\"features\":[]}");
        try
        {
            var c = await app.ClientAsync(M6Kit.Admin);
            Assert.Equal(HttpStatusCode.OK, (await c.GetAsync("/geo/" + name)).StatusCode);
            var r = await c.GetAsync("/geo/" + name);
            Assert.Equal(HttpStatusCode.OK, r.StatusCode);
            Assert.Equal("application/geo+json", r.Content.Headers.ContentType!.MediaType);
            // Phiên được cấp lại cookie thì khâu đăng nhập ghi đè thành no-cache (đúng: không giữ phản hồi có Set-Cookie); còn lại giữ 1 ngày
            Assert.True(r.Headers.CacheControl?.MaxAge == TimeSpan.FromDays(1) || r.Headers.Contains("Set-Cookie"), r.Headers.ToString());
            Assert.NotEqual(HttpStatusCode.OK, (await (await app.ClientAsync("0912000004")).GetAsync("/geo/" + name)).StatusCode);
        }
        finally { File.Delete(Path.Combine(dir, name)); }
    }
}
