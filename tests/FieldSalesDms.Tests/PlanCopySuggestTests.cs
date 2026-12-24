using FieldSalesDms.Web.Domain;
using FieldSalesDms.Web.Services;
using static FieldSalesDms.Tests.PlanKit;

namespace FieldSalesDms.Tests;

[Collection(nameof(AppCollection))]
public class PlanCopySuggestTests(AppFixture app)
{
    [Fact]
    public async Task BR12_copy_last_week_copies_day_types_communes_and_outlets()
    {
        var rep = await app.NewRepAsync();
        var tanLap = await app.NewCommuneAsync("Tân Lập");
        var o1 = await app.NewOutletAsync("O1", rep: rep.Id, communeId: tanLap);
        using (app.Clock.Freeze(Vn(12, 13)))
        {
            await app.SetDayOk(rep, D(14), PlanDayType.Field, tanLap);
            await app.ToggleOk(rep, D(14), o1);
            await app.SetDayOk(rep, D(16), PlanDayType.Restock);
            await app.SetDayOk(rep, D(19), PlanDayType.Off);
        }
        using var _ = app.Clock.Freeze(Vn(12, 20));
        var r = await app.PlanAs(rep, (p, s) => p.CopyPreviousWeekAsync(s, W52));
        Assert.True(r.Ok, r.Error);
        Assert.Equal(6, r.Value);
        var plan = await app.LoadPlan(rep.Id, W52);
        var mon = plan.Days.Single(d => d.Date == D(21));
        Assert.Equal([tanLap], mon.Communes.Select(c => c.CommuneId));
        Assert.Equal([o1], mon.Outlets.Select(o => o.OutletId));
        Assert.Equal(PlanDayType.Restock, plan.Days.Single(d => d.Date == D(23)).DayType);
        Assert.Equal(PlanDayType.Off, plan.Days.Single(d => d.Date == D(26)).DayType);
        Assert.Equal(PlanStatus.Draft, plan.Status);
    }

    [Fact]
    public async Task BR12_copy_last_week_skips_closed_or_reassigned_outlets_and_past_days()
    {
        var (rep, other) = (await app.NewRepAsync(), await app.NewRepAsync());
        var tanLap = await app.NewCommuneAsync("Tân Lập");
        var o1 = await app.NewOutletAsync("O1", rep: rep.Id, communeId: tanLap);
        var o2 = await app.NewOutletAsync("O2", rep: rep.Id, communeId: tanLap);
        var o3 = await app.NewOutletAsync("O3", rep: rep.Id, communeId: tanLap);
        using (app.Clock.Freeze(Vn(12, 6)))
        {
            foreach (var d in WeekMath.WorkDays(D(7))) await app.SetDayOk(rep, d, PlanDayType.Field, tanLap);
            foreach (var o in new[] { o1, o2, o3 }) await app.ToggleOk(rep, D(7), o);
            foreach (var o in new[] { o1, o2, o3 }) await app.ToggleOk(rep, D(17 - 7), o);
        }
        await app.EditOutlet(o2, o => o.LifecycleStage = LifecycleStage.Closed);
        await app.EditOutlet(o3, o => o.AssignedRepId = other.Id);

        using var _ = app.Clock.Freeze(Vn(12, 16));
        await app.SetDayOk(rep, D(17), PlanDayType.Field, tanLap);
        await app.ToggleOk(rep, D(17), o1);
        foreach (var d in new[] { D(18), D(19) }) await app.SetDayOk(rep, d, PlanDayType.Off);
        var r = await app.PlanAs(rep, (p, s) => p.CopyPreviousWeekAsync(s, D(14)));
        Assert.True(r.Ok, r.Error);
        Assert.Equal(3, r.Value);
        var plan = await app.LoadPlan(rep.Id, D(14));
        Assert.All(plan.Days.Where(d => d.Date <= D(16)), d => { Assert.Equal(PlanDayType.Field, d.DayType); Assert.Empty(d.Communes); });
        Assert.All(plan.Days.Where(d => d.Date >= D(17)), d => Assert.Equal([tanLap], d.Communes.Select(c => c.CommuneId)));
        Assert.Equal([o1], plan.Days.Single(d => d.Date == D(17)).Outlets.Select(o => o.OutletId));
    }

    [Fact]
    public async Task BR12_copy_requires_previous_plan_and_draft_target()
    {
        var rep = await app.NewRepAsync();
        var c = await app.NewCommuneAsync();
        using (app.Clock.Freeze(Vn(12, 20)))
            Assert.Equal(PlanService.NothingToCopy, (await app.PlanAs(rep, (p, s) => p.CopyPreviousWeekAsync(s, W52))).Error);

        using (app.Clock.Freeze(Vn(12, 13)))
            await app.FillWeek(rep, D(14), c);
        using var _ = app.Clock.Freeze(Vn(12, 20));
        await app.FillWeek(rep, W52, c);
        Assert.Null(await app.PlanAs(rep, (p, s) => p.SubmitAsync(s, W52)));
        Assert.Equal(PlanService.AlreadySubmittedCopy, (await app.PlanAs(rep, (p, s) => p.CopyPreviousWeekAsync(s, W52))).Error);
    }

    [Fact]
    public async Task BR12_suggest_never_visited_first_then_longest_unvisited()
    {
        var (rep, other) = (await app.NewRepAsync(), await app.NewRepAsync());
        var tanLap = await app.NewCommuneAsync("Tân Lập");
        var today = D(20);
        var a = await app.NewOutletAsync("A", rep: rep.Id, communeId: tanLap);
        var b = await app.NewOutletAsync("B", rep: rep.Id, communeId: tanLap);
        var c = await app.NewOutletAsync("C", rep: rep.Id, communeId: tanLap);
        var d = await app.NewOutletAsync("D", rep: rep.Id, communeId: tanLap);
        var e = await app.NewOutletAsync("E", rep: other.Id, communeId: tanLap);
        await app.EditOutlet(a, o => o.LastVisitAtUtc = Vn(11, 30, 9));
        await app.EditOutlet(c, o => o.LastVisitAtUtc = Vn(12, 17, 9));
        await app.EditOutlet(d, o => o.LifecycleStage = LifecycleStage.Closed);

        var list = await app.PlanAs(rep, (p, s) => p.SuggestOutletsAsync(s, tanLap, today));
        Assert.Equal([b, a, c], list.Select(x => x.OutletId));
        Assert.Equal(20, list.Single(x => x.OutletId == a).DaysSinceVisit);
        Assert.Null(list.Single(x => x.OutletId == b).DaysSinceVisit);
        Assert.DoesNotContain(list, x => x.OutletId == e || x.OutletId == d);
    }
}
