using FieldSalesDms.Web.Domain;
using FieldSalesDms.Web.Services;
using static FieldSalesDms.Tests.M6.KpiScenario;

namespace FieldSalesDms.Tests.M6;

/// <summary>TravelService: hành trình ngày, lịch tháng, theo địa điểm, quyền xem (BR-121..126).</summary>
[Collection(nameof(AppCollection))]
public class TravelTests(AppFixture app)
{
    private Task<DayJourney?> DayAsync(TravelKit k, DateOnly? d = null) =>
        app.AsAdminAsync<TravelService, DayJourney?>((t, s) => t.GetDayAsync(s, k.Rep.Id, d ?? TravelKit.Day));

    [Fact]
    public async Task BR121_day_journey_orders_stops_and_merges_visit_ping()
    {
        var k = await TravelKit.CreateAsync(app);
        var j = (await DayAsync(k))!;
        Assert.Equal([Vn(TravelKit.Day, 7, 30), Vn(TravelKit.Day, 8, 10), Vn(TravelKit.Day, 8, 30), Vn(TravelKit.Day, 10, 40), Vn(TravelKit.Day, 11, 0)], j.Stops.Select(s => s.AtUtc));
        Assert.Equal([StopKind.AppOpen, StopKind.Visit, StopKind.Visit, StopKind.Visit, StopKind.Receipt], j.Stops.Select(s => s.Kind));
        Assert.Equal([1, 2, 3, 4, 5], j.Stops.Select(s => s.Seq));
        Assert.True(j.Stops[2].Backfilled);
        Assert.Null(j.Stops[2].Lat);
    }

    [Fact]
    public async Task BR121_estimated_distance_skips_backfilled_stop()
    {
        var j = (await DayAsync(await TravelKit.CreateAsync(app)))!;
        Assert.InRange(j.EstimatedMeters, 2222.9, 2224.9);
        Assert.Null(j.Stops[2].FromPrevMeters);
        Assert.InRange(j.Stops[3].FromPrevMeters!.Value, 1110.9, 1112.9);
    }

    [Fact]
    public async Task BR121_gap_over_two_hours_detected()
    {
        var j = (await DayAsync(await TravelKit.CreateAsync(app)))!;
        var gap = Assert.Single(j.Gaps);
        Assert.Equal((Vn(TravelKit.Day, 8, 30), Vn(TravelKit.Day, 10, 40), 130), (gap.FromUtc, gap.ToUtc, gap.Minutes));
    }

    [Fact]
    public async Task BR121_first_last_and_places()
    {
        var k = await TravelKit.CreateAsync(app);
        var j = (await DayAsync(k))!;
        Assert.Equal((Vn(TravelKit.Day, 7, 30), Vn(TravelKit.Day, 11, 0), 3), (j.FirstAtUtc!.Value, j.LastAtUtc!.Value, j.PlacesCount));
        Assert.Equal((3, 2, 30, 750_000m), (j.Visits, j.SoldVisits, j.SoldQuantity, j.Revenue));
    }

    [Fact]
    public async Task BR121_planned_and_actual_communes()
    {
        var k = await TravelKit.CreateAsync(app);
        await k.PlanAsync(new DateOnly(2026, 11, 9), (TravelKit.Day, PlanDayType.Field));
        var j = (await DayAsync(k))!;
        Assert.Single(j.PlannedCommunes);
        Assert.Equal(j.PlannedCommunes, j.ActualCommunes);
        Assert.Equal(100m, j.OnPlanPct);
    }

    [Fact]
    public async Task BR122_dwell_minutes_from_started_to_saved()
    {
        var k = await TravelKit.CreateAsync(app);
        var j = (await DayAsync(k))!;
        Assert.Equal(5, j.Stops.Single(s => s.RefId == k.V1 && s.Kind == StopKind.Visit).DwellMinutes);
        Assert.Equal(10, j.Stops.Single(s => s.RefId == k.V3 && s.Kind == StopKind.Visit).DwellMinutes);
    }

    [Fact]
    public async Task BR121_cancelled_visit_and_its_ping_not_in_journey()
    {
        var k = await TravelKit.CreateAsync(app);
        var bad = await k.VisitAsync(k.Outlets[0], Vn(TravelKit.Day, 9, 0), 5, lat: 21.05, lng: 105.8, cancelled: true);
        await k.PingAsync(Vn(TravelKit.Day, 9, 0), 21.05, 105.8, LocationSource.Visit, bad);
        Assert.Equal(5, (await DayAsync(k))!.Stops.Count);
    }

    [Fact]
    public async Task BR125_calendar_intensity_and_markers()
    {
        var k = await TravelKit.CreateAsync(app, day: false);
        DateOnly D(int d) => new(2026, 11, d);
        for (var i = 0; i < 10; i++) await k.VisitAsync(k.Outlets[i % 3], Vn(D(2), 9, i), 1, lat: 21, lng: 105.8);
        for (var i = 0; i < 5; i++) await k.VisitAsync(k.Outlets[0], Vn(D(3), 9, i), 0, lat: 21, lng: 105.8);
        await k.VisitAsync(k.Outlets[1], Vn(D(5), 9), 2, lat: 21, lng: 105.8, flags: VisitFlags.FarFromOutlet);
        await k.PlanAsync(D(2), (D(2), PlanDayType.Field), (D(7), PlanDayType.Restock));
        await k.PlanAsync(D(23), (D(28), PlanDayType.Off));
        foreach (var d in new[] { 2, 3, 5 }) await k.CloseAsync(D(d));

        using var _ = app.Clock.Freeze(new DateTime(2026, 12, 1, 3, 0, 0, DateTimeKind.Utc));
        var cal = (await app.AsAdminAsync<TravelService, IReadOnlyList<CalendarDay>?>((t, s) => t.GetMonthCalendarAsync(s, k.Rep.Id, 2026, 11)))!;
        var by = cal.ToDictionary(c => c.Date.Day);
        Assert.Equal(30, cal.Count);
        Assert.Equal((10, 4), (by[2].VisitCount, by[2].Intensity));
        Assert.Equal((5, 2), (by[3].VisitCount, by[3].Intensity));
        Assert.Equal((1, 1), (by[5].VisitCount, by[5].Intensity));
        Assert.True(by[28].IsOff);
        Assert.False(by[28].IsNotClosed);
        Assert.True(by[7].IsRestock);
        Assert.True(by[4].IsNotClosed);
        Assert.False(by[2].IsNotClosed);
        Assert.False(by[1].IsNotClosed); // Chủ nhật, không có phiếu
        Assert.True(by[5].HasFlags);
        Assert.False(by[2].HasFlags);
    }

    [Fact]
    public async Task BR124_places_and_presences_for_outlet()
    {
        var k = await TravelKit.CreateAsync(app, day: false);
        var photo = await app.NewPhotoAsync(k.Rep.Id, PhotoKind.VisitCheckIn);
        var o1 = k.Outlets[0];
        await k.VisitAsync(o1, Vn(new DateOnly(2026, 11, 3), 9), 10, photoId: photo);
        await k.VisitAsync(o1, Vn(new DateOnly(2026, 11, 12), 9), 12, photoId: photo);
        await k.VisitAsync(o1, Vn(new DateOnly(2026, 11, 20), 15), 0, photoId: photo);
        await k.VisitAsync(o1, Vn(new DateOnly(2026, 12, 2), 9), 3); // ngoài kỳ
        var (from, to) = (new DateOnly(2026, 11, 1), new DateOnly(2026, 11, 30));

        var places = (await app.AsAdminAsync<TravelService, IReadOnlyList<PlaceRow>?>((t, s) => t.GetPlacesAsync(s, k.Rep.Id, from, to)))!;
        var row = places.Single(p => p.Kind == PlaceKind.Outlet && p.Id == o1);
        Assert.Equal((3, 2, 550_000m, Vn(new DateOnly(2026, 11, 20), 15)), (row.Visits, row.Sold, row.Revenue, row.LastAtUtc));
        Assert.Equal(3, places.Single(p => p.Kind == PlaceKind.Commune).Visits);

        var pres = (await app.AsAdminAsync<TravelService, IReadOnlyList<Presence>?>((t, s) => t.GetPresencesAsync(s, k.Rep.Id, PlaceKind.Outlet, o1, from, to)))!;
        Assert.Equal(3, pres.Count);
        Assert.True(pres.Zip(pres.Skip(1)).All(x => x.First.AtUtc < x.Second.AtUtc));
        Assert.All(pres, p => Assert.Equal($"/photos/{photo}/thumb", p.PhotoUrl));
        Assert.Equal(3, (await app.AsAdminAsync<TravelService, IReadOnlyList<Presence>?>((t, s) => t.GetPresencesAsync(s, k.Rep.Id, PlaceKind.Commune, k.CommuneId, from, to)))!.Count);
    }

    [Fact]
    public async Task BR126_analyst_gets_null_journey()
    {
        var k = await TravelKit.CreateAsync(app);
        var analyst = await app.UserIdAsync(M6Kit.Analyst);
        Assert.Null(await app.AsAsync<TravelService, DayJourney?>(analyst, (t, s) => t.GetDayAsync(s, k.Rep.Id, TravelKit.Day)));
        Assert.Null(await app.AsAsync<TravelService, IReadOnlyList<CalendarDay>?>(analyst, (t, s) => t.GetMonthCalendarAsync(s, k.Rep.Id, 2026, 11)));
        Assert.Null(await app.AsAsync<TravelService, IReadOnlyList<PlaceRow>?>(analyst, (t, s) => t.GetPlacesAsync(s, k.Rep.Id, TravelKit.Day, TravelKit.Day)));
    }

    [Fact]
    public async Task BR51_supervisor_of_other_branch_gets_journey_rep_of_other_branch_does_not()
    {
        var k = await TravelKit.CreateAsync(app);
        var other = await app.NewSupervisorAsync(await app.NewBranchAsync());
        var mine = await app.NewSupervisorAsync(k.BranchId);
        Assert.Equal(5, (await app.AsAsync<TravelService, DayJourney?>(other.Id, (t, s) => t.GetDayAsync(s, k.Rep.Id, TravelKit.Day)))!.Stops.Count);
        var outsider = await app.NewRepAsync(await app.NewBranchAsync());
        Assert.Null(await app.AsAsync<TravelService, DayJourney?>(outsider.Id, (t, s) => t.GetDayAsync(s, k.Rep.Id, TravelKit.Day)));
        Assert.Equal(5, (await app.AsAsync<TravelService, DayJourney?>(mine.Id, (t, s) => t.GetDayAsync(s, k.Rep.Id, TravelKit.Day)))!.Stops.Count);
    }

    [Fact]
    public async Task BR02_journey_day_uses_vn_date()
    {
        var k = await TravelKit.CreateAsync(app);
        var late = new DateTime(2026, 11, 9, 23, 45, 0, DateTimeKind.Utc); // 06:45 ngày 10/11 giờ Việt Nam
        await k.PingAsync(late, 20.99, 105.8, LocationSource.AppOpen);
        Assert.Equal(late, (await DayAsync(k))!.Stops[0].AtUtc);
        Assert.Empty((await DayAsync(k, new DateOnly(2026, 11, 9)))!.Stops);
    }
}
