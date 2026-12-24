using System.Net;
using System.Text.RegularExpressions;
using FieldSalesDms.Web.Domain;
using FieldSalesDms.Web.Services;
using Microsoft.EntityFrameworkCore;
using static FieldSalesDms.Tests.M6.KpiScenario;

namespace FieldSalesDms.Tests.M6;

/// <summary>A26 Bản đồ trực tiếp và trình chiếu TV (BR-142..144, 198): vị trí lần cuối, độ cũ, bảng tin theo con trỏ giờ máy chủ nhận, quyền.</summary>
[Collection(nameof(AppCollection))]
public class LiveFeedTests(AppFixture app)
{
    private static readonly DateOnly Day = new(2026, 11, 12);

    private Task<T> AdminAsync<T>(Func<LiveFeedService, UserScope, Task<T>> act) => app.AsAdminAsync(act);

    private static LiveScope Only(TravelKit k) => new(null, null, k.Rep.Id);

    /// <summary>Phiếu đơn với giờ lập (visitedAt) và giờ máy chủ nhận (receivedAt) riêng.</summary>
    private static Task<int> VisitAsync(AppFixture app, TravelKit k, DateTime visitedAt, DateTime receivedAt, int qty, int? distance = null, double? lat = null, double? lng = null, Guid? photo = null) =>
        Db(app, async db =>
        {
            var reason = await db.NoSaleReasons.OrderBy(r => r.SortOrder).Select(r => r.Id).FirstAsync();
            var v = new Visit
            {
                ClientId = Guid.NewGuid(), RepId = k.Rep.Id, OutletId = k.Outlets[0], StartedAtUtc = visitedAt.AddMinutes(-5), VisitedAtUtc = visitedAt, ReceivedAtUtc = receivedAt,
                BusinessDate = DateOnly.FromDateTime(visitedAt.AddHours(7)), Result = qty > 0 ? VisitResult.Sold : VisitResult.NotSold, NoSaleReasonId = qty > 0 ? null : reason,
                EntryMode = EntryMode.OnSite, Status = VisitStatus.Saved, Latitude = lat, Longitude = lng, DistanceMeters = distance, PhotoId = photo,
            };
            if (qty > 0) v.Lines.Add(new VisitLine { ProductId = k.ProductId, Quantity = qty, UnitPrice = 25_000, Amount = 25_000m * qty });
            v.TotalAmount = v.Lines.Sum(l => l.Amount);
            db.Visits.Add(v);
            await db.SaveChangesAsync();
            return v.Id;
        });

    [Theory]
    [InlineData(29 * 60 + 59, Freshness.Fresh)]
    [InlineData(30 * 60, Freshness.Stale)]
    [InlineData(120 * 60, Freshness.Stale)]
    [InlineData(120 * 60 + 1, Freshness.Silent)]
    public void BR142_freshness_bands(int seconds, Freshness expected) => Assert.Equal(expected, LiveFeedService.FreshnessOf(TimeSpan.FromSeconds(seconds)));

    [Fact]
    public async Task BR142_last_position_from_latest_ping_or_visit_today()
    {
        var k = await TravelKit.CreateAsync(app, day: false);
        await k.PingAsync(Vn(Day, 9), 21.0, 105.8, LocationSource.AppOpen);
        await VisitAsync(app, k, Vn(Day, 10, 15), Vn(Day, 10, 15), 10, lat: 21.05, lng: 105.85);
        using var _ = app.Clock.Freeze(Vn(Day, 10, 30));
        var p = Assert.Single(await AdminAsync((l, s) => l.GetPositionsAsync(s, Day, Only(k))));
        Assert.Equal((21.05, 105.85), (p.Lat, p.Lng));
        Assert.Equal(Vn(Day, 10, 15), p.LastAtUtc);
        Assert.Equal(Freshness.Fresh, p.Freshness);
        Assert.Equal(RepLiveState.Active, p.State);
    }

    [Fact]
    public async Task BR142_rep_state_closed_after_day_close()
    {
        var k = await TravelKit.CreateAsync(app, day: false);
        await k.PingAsync(Vn(Day, 9), 21.0, 105.8, LocationSource.AppOpen);
        await k.CloseAsync(Day);
        using var _ = app.Clock.Freeze(Vn(Day, 19));
        Assert.Equal(RepLiveState.Closed, Assert.Single(await AdminAsync((l, s) => l.GetPositionsAsync(s, Day, Only(k)))).State);
    }

    [Fact]
    public async Task BR142_rep_without_activity_is_not_started()
    {
        var k = await TravelKit.CreateAsync(app, day: false);
        using var _ = app.Clock.Freeze(Vn(Day, 9));
        var p = Assert.Single(await AdminAsync((l, s) => l.GetPositionsAsync(s, Day, Only(k))));
        Assert.Equal(RepLiveState.NotStarted, p.State);
        Assert.Null(p.Lat);
    }

    [Fact]
    public async Task BR142_rep_silent_after_two_hours()
    {
        var k = await TravelKit.CreateAsync(app, day: false);
        await k.PingAsync(Vn(Day, 8), 21.0, 105.8, LocationSource.AppOpen);
        using var _ = app.Clock.Freeze(Vn(Day, 10, 1));
        var p = Assert.Single(await AdminAsync((l, s) => l.GetPositionsAsync(s, Day, Only(k))));
        Assert.Equal((Freshness.Silent, RepLiveState.Silent), (p.Freshness, p.State));
    }

    [Fact]
    public async Task BR143_events_after_cursor_only()
    {
        var k = await TravelKit.CreateAsync(app, day: false);
        var a = await VisitAsync(app, k, Vn(Day, 9), Vn(Day, 9), 5);
        var b = await VisitAsync(app, k, Vn(Day, 9, 5), Vn(Day, 9, 5), 5);
        var c = await VisitAsync(app, k, Vn(Day, 9, 10), Vn(Day, 9, 10), 0);
        LiveBatch first;
        using (app.Clock.Freeze(Vn(Day, 9, 11)))
            first = await AdminAsync((l, s) => l.GetEventsAsync(s, 0, Only(k)));
        Assert.Equal([$"visit-{a}", $"visit-{b}", $"visit-{c}"], first.Events.Select(e => e.Key));
        Assert.Equal(Vn(Day, 9, 10).Ticks, first.NextTicks);

        var d = await VisitAsync(app, k, Vn(Day, 9, 20), Vn(Day, 9, 20), 7);
        using var _ = app.Clock.Freeze(Vn(Day, 9, 21));
        var next = await AdminAsync((l, s) => l.GetEventsAsync(s, first.NextTicks, Only(k)));
        Assert.Contains($"visit-{d}", next.Events.Select(e => e.Key));
        Assert.DoesNotContain($"visit-{a}", next.Events.Select(e => e.Key));
        Assert.DoesNotContain($"visit-{b}", next.Events.Select(e => e.Key));
        Assert.All(next.Events, e => Assert.True(e.CreatedAtUtc > Vn(Day, 9, 10).AddSeconds(-20))); // chỉ chồng lấn 20 giây
        Assert.Equal(Vn(Day, 9, 20).Ticks, next.NextTicks);
        var again = await AdminAsync((l, s) => l.GetEventsAsync(s, next.NextTicks, Only(k)));
        Assert.Equal([$"visit-{d}"], again.Events.Select(e => e.Key)); // trùng trong 20 giây, trình duyệt bỏ theo khóa
        Assert.Equal(next.NextTicks, again.NextTicks);
    }

    [Fact]
    public async Task BR143_offline_visit_synced_late_still_appears_in_feed()
    {
        var k = await TravelKit.CreateAsync(app, day: false);
        var v = await VisitAsync(app, k, Vn(Day, 8), Vn(Day, 10), 12);
        using var _ = app.Clock.Freeze(Vn(Day, 10, 1));
        var batch = await AdminAsync((l, s) => l.GetEventsAsync(s, Vn(Day, 9, 59).Ticks, Only(k)));
        var e = Assert.Single(batch.Events);
        Assert.Equal($"visit-{v}", e.Key);
        Assert.Equal(Vn(Day, 8), e.AtUtc);
    }

    [Fact]
    public async Task BR143_documents_of_earlier_days_entered_today_stay_out_of_today_feed()
    {
        var k = await TravelKit.CreateAsync(app, day: false);
        await VisitAsync(app, k, Vn(Day.AddDays(-1), 15), Vn(Day, 8), 7); // phiếu hôm qua, gửi bù sáng nay
        using var _ = app.Clock.Freeze(Vn(Day, 9));
        var receipt = await app.ReceiveAsync(k.Rep, (k.ProductId, 40));
        await Db(app, db => db.StockReceipts.Where(r => r.Id == receipt).ExecuteUpdateAsync(x => x.SetProperty(r => r.BusinessDate, Day.AddDays(-2))));
        await Db(app, async db =>
        {
            db.DayCloses.Add(new DayClose { RepId = k.Rep.Id, BusinessDate = Day.AddDays(-1), ClosedAtUtc = Vn(Day, 0, 30) });
            return await db.SaveChangesAsync();
        });
        Assert.Empty((await AdminAsync((l, s) => l.GetEventsAsync(s, 0, Only(k)))).Events);
    }

    [Fact]
    public async Task BR143_event_carries_photo_quantity_and_distance()
    {
        var k = await TravelKit.CreateAsync(app, day: false);
        var photo = await app.NewPhotoAsync(k.Rep.Id, PhotoKind.VisitCheckIn);
        await VisitAsync(app, k, Vn(Day, 9), Vn(Day, 9), 30, distance: 45, lat: 21.0104, lng: 105.8, photo: photo);
        using var _ = app.Clock.Freeze(Vn(Day, 9, 1));
        var e = Assert.Single((await AdminAsync((l, s) => l.GetEventsAsync(s, 0, Only(k)))).Events);
        Assert.Equal((LiveEventKind.VisitSold, 30, 45d, true), (e.Kind, e.Quantity, e.DistanceMeters, e.OnSite));
        Assert.Equal($"/photos/{photo}/thumb", e.PhotoUrl);
        Assert.Equal((21.01, 105.8), (e.Lat, e.Lng)); // thẻ hiện tại điểm bán
        Assert.Equal("Bán 30 bao", LiveLabels.Text(e));
    }

    [Fact]
    public async Task BR143_receipt_day_close_and_new_outlet_events()
    {
        var k = await TravelKit.CreateAsync(app, day: false);
        using var _ = app.Clock.Freeze(Vn(Day, 9));
        var receipt = await app.ReceiveAsync(k.Rep, (k.ProductId, 40));
        await Db(app, db => db.StockReceipts.Where(r => r.Id == receipt).ExecuteUpdateAsync(x => x.SetProperty(r => r.CreatedAtUtc, Vn(Day, 8, 30))));
        var outlet = await Db(app, async db =>
        {
            var o = new Outlet { Code = "LV" + TestData.Unique(), Name = "Điểm mới trực tiếp", CommuneId = k.CommuneId, AssignedRepId = k.Rep.Id, CreatedById = k.Rep.Id, Latitude = 21.03, Longitude = 105.8 };
            db.Outlets.Add(o);
            await db.SaveChangesAsync();
            await db.Outlets.Where(x => x.Id == o.Id).ExecuteUpdateAsync(x => x.SetProperty(y => y.CreatedAtUtc, Vn(Day, 8, 40)));
            return o.Id;
        });
        await Db(app, async db =>
        {
            db.DayCloses.Add(new DayClose { RepId = k.Rep.Id, BusinessDate = Day, ClosedAtUtc = Vn(Day, 8, 50) });
            return await db.SaveChangesAsync();
        });
        var events = (await AdminAsync((l, s) => l.GetEventsAsync(s, 0, Only(k)))).Events;
        Assert.Equal([LiveEventKind.Receipt, LiveEventKind.NewOutlet, LiveEventKind.DayClose], events.Select(e => e.Kind));
        Assert.Equal(40, events[0].Quantity);
        Assert.Equal($"outlet-{outlet}", events[1].Key);
    }

    [Fact]
    public async Task BR51_live_map_opens_on_assigned_branch_and_other_branch_is_selectable()
    {
        var mine = await TravelKit.CreateAsync(app, day: false);
        var other = await TravelKit.CreateAsync(app, day: false);
        var sup = await app.NewSupervisorAsync(mine.BranchId);
        await VisitAsync(app, mine, Vn(Day, 9), Vn(Day, 9), 5);
        await VisitAsync(app, other, Vn(Day, 9), Vn(Day, 9), 6);
        using var _ = app.Clock.Freeze(Vn(Day, 9, 5));
        var c = await app.ClientAsync(sup.PhoneNumber!);
        var html = await c.GetStringAsync("/admin/truc-tiep?handler=Events&after=0");
        Assert.Contains(mine.Rep.FullName, html);
        Assert.DoesNotContain(other.Rep.FullName, html);
        var other2 = await c.GetStringAsync($"/admin/truc-tiep?handler=Events&after=0&ph={other.BranchId}");
        Assert.Contains(other.Rep.FullName, other2);
        var all = await c.GetStringAsync("/admin/truc-tiep?handler=Events&after=0&ph=");
        Assert.Contains(mine.Rep.FullName, all);
        Assert.Contains(other.Rep.FullName, all);
        var page = await c.GetStringAsync("/admin/truc-tiep");
        Assert.DoesNotContain(other.Rep.FullName, page);
        Assert.Contains("Tất cả phân hiệu", page);
        Assert.DoesNotContain(other.Rep.FullName, await c.GetStringAsync("/admin/truc-tiep/trinh-chieu"));
    }

    [Fact]
    public async Task BR144_analyst_cannot_open_live_map()
    {
        var k = await TravelKit.CreateAsync(app, day: false);
        var c = await app.ClientAsync(M6Kit.Analyst);
        M6Kit.AssertDenied(await c.GetAsync("/admin/truc-tiep"));
        M6Kit.AssertDenied(await c.GetAsync("/admin/truc-tiep/trinh-chieu"));
        M6Kit.AssertDenied(await c.GetAsync("/admin/truc-tiep?handler=Events&after=0"));
        M6Kit.AssertDenied(await c.GetAsync($"/admin/truc-tiep?handler=Journey&rep={k.Rep.Id}"));
        var batch = await app.AsAsync<LiveFeedService, LiveBatch>(await app.UserIdAsync(M6Kit.Analyst), (l, s) => l.GetEventsAsync(s, 0, new(null, null, null)));
        Assert.Empty(batch.Events);
    }

    [Fact]
    public async Task BR213_analyst_with_live_grant_opens_live_map()
    {
        var analyst = await app.NewUserAsync(AppRoles.Analyst);
        await app.GrantAsync(analyst.Id, Perm.MapLive);
        var c = await app.ClientAsync(analyst.PhoneNumber!);
        Assert.Equal(HttpStatusCode.OK, (await c.GetAsync("/admin/truc-tiep")).StatusCode);
    }

    [Fact]
    public async Task BR198_tv_page_has_no_per_rep_amount()
    {
        var k = await TravelKit.CreateAsync(app, day: false);
        await VisitAsync(app, k, Vn(Day, 9), Vn(Day, 9), 31, lat: 21.01, lng: 105.8); // 775.000 đ
        using var _ = app.Clock.Freeze(Vn(Day, 9, 5));
        var c = await app.ClientAsync(M6Kit.Admin);
        var html = await c.GetStringAsync($"/admin/truc-tiep/trinh-chieu?ph={k.BranchId}");
        var reps = Regex.Match(html, "<div class=\"tv-panel\" data-panel=\"reps\".*?</table>", RegexOptions.Singleline).Value;
        reps = Regex.Replace(reps, "[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}", ""); // mã chuyên viên có thể chứa "775"
        Assert.Contains(k.Rep.FullName, reps);
        Assert.DoesNotContain("775", reps);
        Assert.DoesNotContain("đồng", reps);
        Assert.DoesNotMatch(@"\d\s*đ\b", reps);
        var map = Regex.Match(html, "data-tvmap>(.*?)</script>", RegexOptions.Singleline).Groups[1].Value;
        Assert.DoesNotContain("775", map);
        Assert.DoesNotContain("amount", map, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task BR143_poll_interval_from_setting()
    {
        var c = await app.ClientAsync(M6Kit.Admin);
        Assert.Contains("every 15s", await c.GetStringAsync("/admin/truc-tiep"));
        await Db(app, db => db.Settings.Where(x => x.Key == "LiveRefreshSeconds").ExecuteUpdateAsync(x => x.SetProperty(y => y.Value, "20")));
        try
        {
            Assert.Contains("every 20s", await c.GetStringAsync("/admin/truc-tiep"));
            Assert.Contains("every 20s", await c.GetStringAsync("/admin/truc-tiep/trinh-chieu"));
        }
        finally
        {
            await Db(app, db => db.Settings.Where(x => x.Key == "LiveRefreshSeconds").ExecuteUpdateAsync(x => x.SetProperty(y => y.Value, "15")));
        }
    }

    [Fact]
    public async Task BR142_live_journey_handler_returns_todays_stops()
    {
        var k = await TravelKit.CreateAsync(app, day: false);
        await k.PingAsync(Vn(Day, 7, 30), 21.0, 105.8, LocationSource.AppOpen);
        await VisitAsync(app, k, Vn(Day, 8), Vn(Day, 8), 5, lat: 21.01, lng: 105.8);
        using var _ = app.Clock.Freeze(Vn(Day, 9));
        var c = await app.ClientAsync(M6Kit.Admin);
        var json = await c.GetStringAsync($"/admin/truc-tiep?handler=Journey&rep={k.Rep.Id}");
        Assert.Contains("\"seq\":2", json);
        var page = await c.GetStringAsync($"/admin/truc-tiep?ph={k.BranchId}");
        Assert.Contains("không phải đường đi thật", page);
    }

    [Fact]
    public async Task BR143_operations_map_has_live_feed_filtered_by_level()
    {
        var k = await TravelKit.CreateAsync(app, day: false);
        var other = await TravelKit.CreateAsync(app, day: false);
        await VisitAsync(app, k, Vn(Day, 9), Vn(Day, 9), 5);
        await VisitAsync(app, other, Vn(Day, 9), Vn(Day, 9), 5);
        using var _ = app.Clock.Freeze(Vn(Day, 9, 5));
        var c = await app.ClientAsync(M6Kit.Admin);
        Assert.Contains("handler=Feed", await c.GetStringAsync("/admin"));
        var feed = await c.GetStringAsync($"/admin/truc-tiep?handler=Feed&ph={k.BranchId}&cv={k.Rep.Id}");
        Assert.Contains(k.Rep.FullName, feed);
        Assert.DoesNotContain(other.Rep.FullName, feed);
        Assert.Contains("Trình chiếu TV", feed);
        M6Kit.AssertDenied(await (await app.ClientAsync(M6Kit.Analyst)).GetAsync("/admin/truc-tiep?handler=Feed"));
    }
}
