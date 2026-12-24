using System.Net;
using System.Text.Json;
using FieldSalesDms.Tests.M4;
using FieldSalesDms.Web.Domain;
using FieldSalesDms.Web.Services;
using FieldSalesDms.Web.Services.Lifecycle;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using static FieldSalesDms.Tests.M4.M4Data;

namespace FieldSalesDms.Tests.M5;

/// <summary>A2 bản đồ điểm bán kiểu game và bảng tin "Điểm mới" (BR-100..107).</summary>
[Collection(nameof(AppCollection))]
public class OutletMapTests(AppFixture app)
{
    private async Task<(int Branch, int Commune, AppUser Rep, AppUser Sup)> Setup()
    {
        var b = await app.NewBranchAsync();
        var rep = await app.NewRepAsync(b);
        var (_, commune) = await app.NewAreaAsync(b, rep.Id);
        return (b, commune, rep, await app.NewSupervisorAsync(b));
    }

    /// <summary>Như màn mở sẵn phân hiệu được giao của Giám sát (BR-51), để số liệu không lẫn với test khác.</summary>
    private Task<T> As<T>(AppUser u, Func<OutletMapService, UserScope, Task<T>> act) => app.AsUser<OutletMapService, T>(u.Id, (svc, s) => act(svc, s.OnlyBranch(s.DefaultBranchId)));

    private static MapQuery Around(double lat, double lng, int zoom = 16, double d = 0.01) => new(lng - d, lat - d, lng + d, lat + d, zoom);

    private async Task Recompute(params int[] ids)
    {
        using var scope = app.Factory.Services.CreateScope();
        await scope.ServiceProvider.GetRequiredService<OutletLifecycleService>().RecomputeOutletsAsync(ids, Today, LifecycleSettings.Default);
    }

    private static MapPoint P(int id, double lat, double lng) => new(id, lat, lng, OutletType.Grocery, OutletTier.None, null, OutletLabels.None, LifecycleStage.Active);

    // ---------- Gom cụm (hàm thuần) ----------

    [Fact]
    public void BR104_grid_cluster_groups_points_in_same_cell()
    {
        var pts = new[] { P(1, 21.0, 105.0), P(2, 21.0001, 105.0001), P(3, 21.0002, 105.0), P(4, 21.5, 105.5) };
        var d = GridCluster.Build(pts, zoom: 10);
        var c = Assert.Single(d.Clusters);
        Assert.Equal(3, c.Count);
        Assert.Equal(21.0001, c.Lat, 4);
        Assert.Equal(4, Assert.Single(d.Points).Id);

        var close = GridCluster.Build(pts, zoom: 15);
        Assert.Empty(close.Clusters);
        Assert.Equal(4, close.Points.Count);
        Assert.Empty(GridCluster.Build([], 10).Points);
    }

    // ---------- Dữ liệu bản đồ ----------

    [Fact]
    public async Task BR104_map_data_contains_only_numbers_no_names()
    {
        var (branch, commune, rep, sup) = await Setup();
        var (lat, lng) = VerificationTests.Spot();
        var name = "Tạp hóa <b>Lộ</b> " + TestData.Unique();
        await app.NewOutletAtAsync(rep.Id, commune, lat, lng, name, phone: TestData.Phone());
        var c = await app.ClientAsync(sup.UserName!);
        var r = await c.GetAsync($"/admin/diem-ban?handler=Data&West={lng - 0.01}&South={lat - 0.01}&East={lng + 0.01}&North={lat + 0.01}&Zoom=16&BranchId={branch}");
        Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        var json = await r.Content.ReadAsStringAsync();
        using var doc = JsonDocument.Parse(json);
        var p = Assert.Single(doc.RootElement.GetProperty("p").EnumerateArray());
        Assert.All(p.EnumerateArray(), v => Assert.Contains(v.ValueKind, new[] { JsonValueKind.Number, JsonValueKind.Null }));
        Assert.DoesNotContain("Lộ", json);
        Assert.DoesNotContain("\"Tạp", json);
        Assert.NotNull(r.Headers.ETag);

        var again = new HttpRequestMessage(HttpMethod.Get, $"/admin/diem-ban?handler=Data&West={lng - 0.01}&South={lat - 0.01}&East={lng + 0.01}&North={lat + 0.01}&Zoom=16&BranchId={branch}");
        again.Headers.IfNoneMatch.Add(r.Headers.ETag!);
        Assert.Equal(HttpStatusCode.NotModified, (await c.SendAsync(again)).StatusCode);
    }

    [Fact]
    public async Task BR101_map_points_carry_tier_from_job()
    {
        var (_, commune, rep, sup) = await Setup();
        var (lat, lng) = VerificationTests.Spot();
        var o = await app.NewOutletAtAsync(rep.Id, commune, lat, lng, "Tạp hóa Hạng", verified: true);
        await PlanKit.EditOutlet(app, o, x => { x.Tier = OutletTier.Gold; x.HealthScore = 82; x.LifecycleStage = LifecycleStage.Active; });
        var p = Assert.Single((await As(sup, (svc, s) => svc.GetDataAsync(s, Around(lat, lng)))).Points);
        Assert.Equal((o, OutletTier.Gold, 82, LifecycleStage.Active), (p.Id, p.Tier, p.Health, p.Stage));
        Assert.Equal(1, (await As(sup, (svc, s) => svc.GetSummaryAsync(s, Around(lat, lng)))).ByTier[OutletTier.Gold]);
        Assert.Empty((await As(sup, (svc, s) => svc.GetDataAsync(s, Around(lat, lng) with { Tier = OutletTier.Silver }))).Points);
    }

    [Fact]
    public async Task BR103_new_and_unverified_labels_are_live_without_job()
    {
        var (_, commune, rep, sup) = await Setup();
        var (lat, lng) = VerificationTests.Spot();
        var o = await app.NewOutletAtAsync(rep.Id, commune, lat, lng, "Tạp hóa Vừa Thêm");
        var p = Assert.Single((await As(sup, (svc, s) => svc.GetDataAsync(s, Around(lat, lng)))).Points);
        Assert.True(p.Labels.HasFlag(OutletLabels.New));
        Assert.True(p.Labels.HasFlag(OutletLabels.Unverified));
        Assert.Single((await As(sup, (svc, s) => svc.GetDataAsync(s, Around(lat, lng) with { Label = OutletLabels.Unverified }))).Points);

        Assert.Null(await app.AsUser<OutletVerificationService, string?>(sup.Id, (svc, s) => svc.VerifyAsync(s, o)));
        p = Assert.Single((await As(sup, (svc, s) => svc.GetDataAsync(s, Around(lat, lng)))).Points);
        Assert.False(p.Labels.HasFlag(OutletLabels.Unverified));
    }

    [Fact]
    public async Task BR104_map_data_respects_bbox_and_scope()
    {
        var (_, commune, rep, sup) = await Setup();
        var (_, communeB, repB, _) = await Setup();
        var (lat, lng) = VerificationTests.Spot();
        var inside = await app.NewOutletAtAsync(rep.Id, commune, lat, lng, "Trong khung");
        await app.NewOutletAtAsync(rep.Id, commune, lat + 0.05, lng, "Ngoài khung");
        await app.NewOutletAtAsync(repB.Id, communeB, lat, lng, "Phân hiệu khác");
        var archived = await app.NewOutletAtAsync(rep.Id, commune, lat, lng + 0.001, "Đã lưu trữ");
        await PlanKit.EditOutlet(app, archived, x => x.LifecycleStage = LifecycleStage.Archived);

        var d = await As(sup, (svc, s) => svc.GetDataAsync(s, Around(lat, lng)));
        Assert.Equal([inside], d.Points.Select(p => p.Id));
        Assert.Equal([archived], (await As(sup, (svc, s) => svc.GetDataAsync(s, Around(lat, lng) with { Stage = LifecycleStage.Archived }))).Points.Select(p => p.Id));
        // Thu nhỏ: hai điểm gần nhau thành một cụm
        var far = await As(sup, (svc, s) => svc.GetDataAsync(s, new MapQuery(Zoom: 8, RepId: rep.Id)));
        Assert.Equal(2, far.Clusters.Sum(c => c.Count) + far.Points.Count);
    }

    [Fact]
    public async Task BR57_merged_outlet_disappears_from_map()
    {
        var (_, commune, rep, sup) = await Setup();
        var (lat, lng) = VerificationTests.Spot();
        var src = await app.NewOutletAtAsync(rep.Id, commune, lat, lng, "Tạp hóa Gộp");
        var dst = await app.NewOutletAtAsync(rep.Id, commune, lat + 0.0005, lng, "Tạp hóa Gộp Hùng", verified: true);
        Assert.Null(await app.AsUser<OutletVerificationService, string?>(sup.Id, (svc, s) => svc.MergeAsync(s, src, dst, null)));
        var d = await As(sup, (svc, s) => svc.GetDataAsync(s, Around(lat, lng) with { Stage = LifecycleStage.Archived }));
        Assert.DoesNotContain(d.Points, p => p.Id == src);
        Assert.Contains((await As(sup, (svc, s) => svc.GetDataAsync(s, Around(lat, lng)))).Points, p => p.Id == dst);
    }

    // ---------- Thẻ điểm bán ----------

    [Fact]
    public async Task BR105_card_has_owner_rep_revenue_top_products_and_last_5_visits()
    {
        var (_, commune, rep, sup) = await Setup();
        var (lat, lng) = VerificationTests.Spot();
        var a = await app.NewProductAsync("Hàng thẻ A " + TestData.Unique());
        var b = await app.NewProductAsync("Hàng thẻ B " + TestData.Unique());
        var o = await app.NewOutletAtAsync(rep.Id, commune, lat, lng, "Tạp hóa Thẻ", phone: TestData.Phone(), frontPhoto: true);
        await PlanKit.EditOutlet(app, o, x => x.OwnerName = "Chị Thắm");
        for (var i = 1; i <= 6; i++) await app.AddVisitAsync(o, rep.Id, Today.AddDays(-i * 7), (a.Id, 10), (b.Id, i == 1 ? 80 : 1));
        await Recompute(o);

        var c = (await As(sup, (svc, s) => svc.GetCardAsync(s, o)))!;
        Assert.Equal(("Chị Thắm", rep.FullName), (c.OwnerName, c.RepName));
        Assert.Equal(5, c.Last5Visits.Count);
        Assert.True(c.Last5Visits[0].VisitedAtUtc > c.Last5Visits[4].VisitedAtUtc);
        Assert.Equal(b.Name, c.TopProducts[0]);
        Assert.Equal(13, c.Revenue13Weeks.Count);
        Assert.Equal(c.Revenue90d, c.Revenue13Weeks.Sum());
        Assert.True(c.Revenue90d > 0);
        Assert.NotNull(c.FrontPhotoId);

        var (_, communeB, repB, _) = await Setup();
        var other = await app.NewOutletAtAsync(repB.Id, communeB, lat, lng, "Tạp hóa Khác");
        var http = await app.ClientAsync(sup.UserName!);
        Assert.Equal(HttpStatusCode.OK, (await http.GetAsync($"/admin/diem-ban/the/{other}")).StatusCode); // Giám sát xem cả phòng (BR-51)
        var outsider = await app.NewRepAsync(await app.NewBranchAsync());
        Assert.Null(await app.AsUser<OutletMapService, OutletCard?>(outsider.Id, (svc, s) => svc.GetCardAsync(s, other)));
        var html = WebUtility.HtmlDecode(await http.GetStringAsync($"/admin/diem-ban/the/{o}?full=true"));
        Assert.Contains("Chị Thắm", html);
        Assert.Contains("Mở hồ sơ", html);
        Assert.Contains($"href=\"/admin/diem-ban/{o}\"", html);
    }

    // ---------- Bảng tin ----------

    [Fact]
    public async Task BR106_feed_returns_items_after_cursor_in_scope()
    {
        var (branch, commune, rep, sup) = await Setup();
        await TodoTests.IsolateAsync(app, branch);
        var (_, communeB, repB, _) = await Setup();
        var (lat, lng) = VerificationTests.Spot();
        var t0 = DateTime.UtcNow.AddDays(400);
        int mine, old;
        using (app.Clock.Freeze(t0.AddMinutes(-10))) old = await app.NewOutletAtAsync(rep.Id, commune, lat, lng, "Tạp hóa Cũ");
        using (app.Clock.Freeze(t0.AddMinutes(1)))
        {
            mine = await app.NewOutletAtAsync(rep.Id, commune, lat, lng, "Tạp hóa Tin");
            await app.NewOutletAtAsync(repB.Id, communeB, lat, lng, "Tạp hóa Bên Kia");
        }
        using (app.Clock.Freeze(t0.AddMinutes(2)))
        {
            var page = await As(sup, (svc, s) => svc.GetFeedAsync(s, t0.Ticks));
            var it = Assert.Single(page.Items);
            Assert.Equal((FeedKind.NewOutlet, (int?)mine), (it.Kind, it.OutletId));
            Assert.True(page.NextTicks >= t0.AddMinutes(1).Ticks);
            // lần đầu (con trỏ 0) lấy các dòng mới nhất, mới trước
            var first = await As(sup, (svc, s) => svc.GetFeedAsync(s, 0));
            Assert.Equal([mine, old], first.Items.Where(i => i.Kind == FeedKind.NewOutlet).Select(i => i.OutletId!.Value));
        }
    }

    [Fact]
    public async Task BR106_late_synced_visit_appears_in_feed()
    {
        var (_, commune, rep, sup) = await Setup();
        var (lat, lng) = VerificationTests.Spot();
        var t0 = DateTime.UtcNow.AddDays(401);
        int o;
        using (app.Clock.Freeze(t0.AddDays(-3))) o = await app.NewOutletAtAsync(rep.Id, commune, lat, lng, "Tạp hóa Gửi Bù");
        var p = await app.NewProductAsync("Hàng gửi bù " + TestData.Unique());
        var v = await app.InsertVisitAsync(rep.Id, o, lines: [(p.Id, 5)], visitedAtUtc: t0.AddDays(-2));
        await app.Db(db => db.Visits.Where(x => x.Id == v).ExecuteUpdateAsync(x => x.SetProperty(y => y.ReceivedAtUtc, t0.AddMinutes(1))));
        using (app.Clock.Freeze(t0.AddMinutes(2)))
        {
            var it = Assert.Single((await As(sup, (svc, s) => svc.GetFeedAsync(s, t0.Ticks))).Items);
            Assert.Equal(FeedKind.VisitSold, it.Kind);
            Assert.Contains("gửi bù", it.Sub);
        }
    }

    [Fact]
    public async Task BR106_feed_returns_204_when_nothing_new()
    {
        var (_, _, _, sup) = await Setup();
        var c = await app.ClientAsync(sup.UserName!);
        var after = DateTime.UtcNow.AddDays(500).Ticks;
        Assert.Equal(HttpStatusCode.NoContent, (await c.GetAsync($"/admin/diem-ban/bang-tin?after={after}")).StatusCode);
        var first = await c.GetAsync("/admin/diem-ban/bang-tin?after=0");
        Assert.Equal(HttpStatusCode.OK, first.StatusCode);
        Assert.Contains("id=\"feed-poll\"", await first.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task BR106_new_rep_outlet_appears_in_feed_with_new_and_unverified_labels()
    {
        var (_, commune, rep, sup) = await Setup();
        var (lat, lng) = VerificationTests.Spot();
        var t0 = DateTime.UtcNow.AddDays(402);
        var name = "Tạp hóa Chuyên Viên " + TestData.Unique();
        using (app.Clock.Freeze(t0.AddMinutes(1)))
        {
            var r = await app.AsUser<OutletService, OutletCreateResult>(rep.Id, (svc, s) => svc.CreateByRepAsync(s,
                new NewOutletInput(Guid.NewGuid(), TestData.Phone(), name, "Chủ Mới", null, commune, OutletType.Grocery, lat, lng, 10, null, true)));
            Assert.NotNull(r.OutletId);
        }
        using (app.Clock.Freeze(t0.AddMinutes(2)))
        {
            var it = Assert.Single((await As(sup, (svc, s) => svc.GetFeedAsync(s, t0.Ticks))).Items);
            Assert.Equal(name, it.Title);
            Assert.Contains(rep.FullName, it.Sub);
            Assert.True(it.Labels.HasFlag(OutletLabels.New) && it.Labels.HasFlag(OutletLabels.Unverified));
            var html = WebUtility.HtmlDecode(await (await app.ClientAsync(sup.UserName!)).GetStringAsync($"/admin/diem-ban/bang-tin?after={t0.Ticks}"));
            Assert.Contains(name, html);
            Assert.Contains("Chưa xác minh", html);
        }
    }

    // ---------- Lộ trình, nhiệt ----------

    [Fact]
    public async Task BR107_rep_day_route_is_ordered_by_visit_time()
    {
        var (_, commune, rep, sup) = await Setup();
        var (lat, lng) = VerificationTests.Spot();
        var a = await app.NewOutletAtAsync(rep.Id, commune, lat, lng, "Điểm sáng");
        var b = await app.NewOutletAtAsync(rep.Id, commune, lat + 0.001, lng, "Điểm trưa");
        var n = await app.NewOutletAtAsync(rep.Id, commune, null, null, "Không tọa độ");
        await app.InsertVisitAsync(rep.Id, b, visitedAtUtc: Vn(15, 11));
        await app.InsertVisitAsync(rep.Id, a, visitedAtUtc: Vn(15, 8));
        await app.InsertVisitAsync(rep.Id, n, visitedAtUtc: Vn(15, 9));
        await app.InsertVisitAsync(rep.Id, a, visitedAtUtc: Vn(15, 14), cancelled: true);
        var r = await As(sup, (svc, s) => svc.GetRepDayAsync(s, rep.Id, new DateOnly(2026, 12, 15)));
        Assert.Equal([(1, a), (2, b)], r.Select(x => (x.Seq, x.OutletId)));

        var (_, _, _, otherSup) = await Setup();
        var whole = await app.AsUser<OutletMapService, IReadOnlyList<RouteStop>>(otherSup.Id, (svc, s) => svc.GetRepDayAsync(s, rep.Id, new DateOnly(2026, 12, 15)));
        Assert.Equal(2, whole.Count); // Giám sát phân hiệu khác vẫn xem được, theo quyền travel.view (BR-51, BR-126)
        var analyst = await app.ClientAsync("0912000003");
        Assert.StartsWith("/account/access-denied", (await analyst.GetAsync($"/admin/diem-ban?handler=Route&rep={rep.Id}&date=2026-12-15")).Headers.Location!.PathAndQuery);
        var html = WebUtility.HtmlDecode(await (await app.ClientAsync(sup.UserName!)).GetStringAsync($"/admin/diem-ban?handler=Route&rep={rep.Id}&date=2026-12-15"));
        Assert.Contains("không phải đường đi thật", html);
        Assert.True(html.IndexOf("Điểm sáng", StringComparison.Ordinal) < html.IndexOf("Điểm trưa", StringComparison.Ordinal));
    }

    [Fact]
    public async Task BR107_heat_cells_sum_revenue()
    {
        var (_, commune, rep, sup) = await Setup();
        var (lat, lng) = VerificationTests.Spot();
        var a = await app.NewOutletAtAsync(rep.Id, commune, lat, lng, "Nhiệt A");
        var b = await app.NewOutletAtAsync(rep.Id, commune, lat + 0.0001, lng, "Nhiệt B");
        var c = await app.NewOutletAtAsync(rep.Id, commune, lat, lng + 0.009, "Nhiệt C");
        await PlanKit.EditOutlet(app, a, x => x.Revenue90d = 1_000_000);
        await PlanKit.EditOutlet(app, b, x => x.Revenue90d = 500_000);
        await PlanKit.EditOutlet(app, c, x => x.Revenue90d = 200_000);
        var cells = await As(sup, (svc, s) => svc.GetHeatAsync(s, Around(lat, lng, zoom: 14)));
        Assert.Equal(1_700_000, cells.Sum(x => x.Revenue));
        var top = cells[0];
        Assert.Equal((1_500_000m, 2), (top.Revenue, top.Outlets));
        Assert.True(top.South < lat && top.North > lat && top.West < lng && top.East > lng);
    }

    // ---------- Bảo mật, quyền ----------

    [Fact]
    public async Task Security_outlet_name_with_html_is_encoded_in_card_and_feed()
    {
        var (_, commune, rep, sup) = await Setup();
        var (lat, lng) = VerificationTests.Spot();
        var t0 = DateTime.UtcNow.AddDays(403);
        int o;
        using (app.Clock.Freeze(t0.AddMinutes(1))) o = await app.NewOutletAtAsync(rep.Id, commune, lat, lng, "<script>alert(1)</script>Quán");
        var c = await app.ClientAsync(sup.UserName!);
        var card = await c.GetStringAsync($"/admin/diem-ban/the/{o}?full=true");
        Assert.DoesNotContain("<script>alert(1)", card);
        Assert.Contains("&lt;script&gt;", card);
        using (app.Clock.Freeze(t0.AddMinutes(2)))
        {
            var feed = await c.GetStringAsync($"/admin/diem-ban/bang-tin?after={t0.Ticks}");
            Assert.DoesNotContain("<script>alert(1)", feed);
            Assert.Contains("&lt;script&gt;", feed);
        }
    }

    [Fact]
    public async Task A2_map_page_loads_leaflet_only_on_office()
    {
        var sup = await app.ClientAsync("0912000002");
        var r = await sup.GetAsync("/admin/diem-ban");
        Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        var html = WebUtility.HtmlDecode(await r.Content.ReadAsStringAsync());
        Assert.Contains("/lib/leaflet/dist/leaflet.", html);
        Assert.Contains("/js/outlet-map.", html);
        Assert.Contains("Lộ trình ngày", html);
        Assert.DoesNotContain("Giao ghé", html);

        var analyst = await app.ClientAsync("0912000003");
        var a = WebUtility.HtmlDecode(await analyst.GetStringAsync("/admin/diem-ban"));
        Assert.DoesNotContain("Lộ trình ngày", a);
        Assert.Contains("Bản đồ điểm bán", a);

        var rep = await app.ClientAsync("0912000004");
        foreach (var url in new[] { "/admin/diem-ban", "/admin/diem-ban/bang-tin", "/admin/diem-ban/the/1" })
            Assert.StartsWith("/account/access-denied", (await rep.GetAsync(url)).Headers.Location!.PathAndQuery);
        Assert.DoesNotContain("leaflet", await rep.GetStringAsync("/field"));
    }
}
