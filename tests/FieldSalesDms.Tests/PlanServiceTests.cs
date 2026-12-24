using System.Text.Json;
using FieldSalesDms.Web.Data;
using FieldSalesDms.Web.Domain;
using FieldSalesDms.Web.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using static FieldSalesDms.Tests.PlanKit;

namespace FieldSalesDms.Tests;

[Collection(nameof(AppCollection))]
public class PlanServiceTests(AppFixture app)
{
    private static readonly DateTime Sunday20 = Vn(12, 20);

    [Fact]
    public async Task BR10_rep_creates_draft_plan_with_six_days()
    {
        var rep = await app.NewRepAsync();
        using var _ = app.Clock.Freeze(Sunday20);
        var r = await app.PlanAs(rep, (p, s) => p.GetOrCreateMineAsync(s, W52));
        Assert.True(r.Ok, r.Error);
        var plan = await app.LoadPlan(rep.Id, W52);
        Assert.Equal(PlanStatus.Draft, plan.Status);
        Assert.Equal(WeekMath.WorkDays(W52), plan.Days.OrderBy(d => d.Date).Select(d => d.Date));
        Assert.All(plan.Days, d => { Assert.Equal(PlanDayType.Field, d.DayType); Assert.Empty(d.Communes); });
    }

    [Fact]
    public async Task BR10_only_this_week_and_next_week()
    {
        var rep = await app.NewRepAsync();
        using var _ = app.Clock.Freeze(Vn(12, 15));
        Assert.Equal(PlanService.OnlyTwoWeeks, (await app.PlanAs(rep, (p, s) => p.GetOrCreateMineAsync(s, D(28)))).Error);
        Assert.Equal(PlanService.OnlyTwoWeeks, (await app.PlanAs(rep, (p, s) => p.GetOrCreateMineAsync(s, D(7)))).Error);
        Assert.True((await app.PlanAs(rep, (p, s) => p.GetOrCreateMineAsync(s, D(14)))).Ok);
        Assert.True((await app.PlanAs(rep, (p, s) => p.GetOrCreateMineAsync(s, D(21)))).Ok);
    }

    [Fact]
    public async Task BR11_submit_requires_commune_or_restock_or_off_for_each_day()
    {
        var rep = await app.NewRepAsync();
        var (tanLap, vuLang) = (await app.NewCommuneAsync("Tân Lập"), await app.NewCommuneAsync("Vũ Lăng"));
        using var _ = app.Clock.Freeze(Sunday20);
        await app.SetDayOk(rep, D(21), PlanDayType.Field, tanLap);
        await app.SetDayOk(rep, D(22), PlanDayType.Field, vuLang);
        await app.SetDayOk(rep, D(23), PlanDayType.Restock);
        await app.SetDayOk(rep, D(25), PlanDayType.Off);
        Assert.Equal("Thứ Năm 24/12 chưa chọn xã/phường; Thứ Bảy 26/12 chưa chọn xã/phường.", await app.PlanAs(rep, (p, s) => p.SubmitAsync(s, W52)));
        Assert.Equal(PlanStatus.Draft, (await app.LoadPlan(rep.Id, W52)).Status);
    }

    [Fact]
    public async Task BR11_restock_day_clears_communes_and_outlets()
    {
        var rep = await app.NewRepAsync();
        var tanLap = await app.NewCommuneAsync("Tân Lập");
        var o1 = await app.NewOutletAsync("Tạp hóa O1", rep: rep.Id, communeId: tanLap);
        using var _ = app.Clock.Freeze(Sunday20);
        await app.SetDayOk(rep, D(21), PlanDayType.Field, tanLap);
        await app.ToggleOk(rep, D(21), o1);
        Assert.Single((await app.LoadPlan(rep.Id, W52)).Days.Single(d => d.Date == D(21)).Outlets);
        await app.SetDayOk(rep, D(21), PlanDayType.Restock);
        var day = (await app.LoadPlan(rep.Id, W52)).Days.Single(d => d.Date == D(21));
        Assert.Equal(PlanDayType.Restock, day.DayType);
        Assert.Empty(day.Communes);
        Assert.Empty(day.Outlets);
    }

    [Fact]
    public async Task BR13_submit_at_sunday_2359_vn_is_on_time_and_monday_0000_is_late()
    {
        var (onTime, late) = (await app.NewRepAsync(), await app.NewRepAsync());
        var c = await app.NewCommuneAsync();
        using (app.Clock.Freeze(Sunday20))
        {
            await app.FillWeek(onTime, W52, c);
            await app.FillWeek(late, W52, c);
        }
        using (app.Clock.Freeze(new DateTime(2026, 12, 20, 16, 59, 59, DateTimeKind.Utc)))
            Assert.Null(await app.PlanAs(onTime, (p, s) => p.SubmitAsync(s, W52)));
        using (app.Clock.Freeze(new DateTime(2026, 12, 20, 17, 0, 0, DateTimeKind.Utc)))
            Assert.Null(await app.PlanAs(late, (p, s) => p.SubmitAsync(s, W52)));
        Assert.False((await app.LoadPlan(onTime.Id, W52)).IsLate);
        Assert.True((await app.LoadPlan(late.Id, W52)).IsLate);
    }

    [Fact]
    public async Task BR13_submit_sets_submitted_without_any_approval_state()
    {
        var rep = await app.NewRepAsync();
        var c = await app.NewCommuneAsync();
        using var _ = app.Clock.Freeze(Sunday20);
        await app.FillWeek(rep, W52, c);
        Assert.Null(await app.PlanAs(rep, (p, s) => p.SubmitAsync(s, W52)));
        var plan = await app.LoadPlan(rep.Id, W52);
        Assert.Equal(PlanStatus.Submitted, plan.Status);
        Assert.Equal(Sunday20, plan.SubmittedAtUtc);
        Assert.Equal(["Draft", "Submitted"], Enum.GetNames<PlanStatus>());
    }

    [Fact]
    public async Task BR14_after_submit_only_future_days_are_editable()
    {
        var rep = await app.NewRepAsync();
        var (c, vuLe) = (await app.NewCommuneAsync(), await app.NewCommuneAsync("Vũ Lễ"));
        using (app.Clock.Freeze(Sunday20))
        {
            await app.FillWeek(rep, W52, c);
            Assert.Null(await app.PlanAs(rep, (p, s) => p.SubmitAsync(s, W52)));
        }
        using var _ = app.Clock.Freeze(Vn(12, 23));
        Assert.Equal(PlanService.PastDay, await app.PlanAs(rep, (p, s) => p.SetDayAsync(s, D(23), PlanDayType.Field, [vuLe])));
        Assert.Equal(PlanService.PastDay, await app.PlanAs(rep, (p, s) => p.SetDayAsync(s, D(22), PlanDayType.Off, [])));
        await app.SetDayOk(rep, D(24), PlanDayType.Field, vuLe);
        var plan = await app.LoadPlan(rep.Id, W52);
        Assert.Equal(1, plan.RevisionNo);
        Assert.Equal(Vn(12, 23), plan.LastEditedAtUtc);
        Assert.Equal(c, plan.Days.Single(d => d.Date == D(23)).Communes.Single().CommuneId);
    }

    [Fact]
    public async Task BR14_draft_also_blocks_today_and_past_days()
    {
        var rep = await app.NewRepAsync();
        var c = await app.NewCommuneAsync();
        using var _ = app.Clock.Freeze(Vn(12, 15));
        Assert.Equal(PlanService.PastDay, await app.PlanAs(rep, (p, s) => p.SetDayAsync(s, D(15), PlanDayType.Field, [c])));
        Assert.Equal(PlanService.PastDay, await app.PlanAs(rep, (p, s) => p.SetDayAsync(s, D(14), PlanDayType.Field, [c])));
        await app.SetDayOk(rep, D(16), PlanDayType.Field, c);
        Assert.Equal(0, (await app.LoadPlan(rep.Id, D(14))).RevisionNo);
        Assert.True(PlanService.IsEditable(D(16), D(15)));
        Assert.False(PlanService.IsEditable(D(15), D(15)));
    }

    [Fact]
    public async Task BR14_snapshot_is_immutable_after_edits_and_resubmit()
    {
        var rep = await app.NewRepAsync();
        var (c, tanHuong, tanLap) = (await app.NewCommuneAsync(), await app.NewCommuneAsync("Tân Hương"), await app.NewCommuneAsync("Tân Lập"));
        using (app.Clock.Freeze(Sunday20))
        {
            await app.FillWeek(rep, W52, c);
            await app.SetDayOk(rep, D(24), PlanDayType.Field, tanHuong);
            Assert.Null(await app.PlanAs(rep, (p, s) => p.SubmitAsync(s, W52)));
        }
        using (app.Clock.Freeze(Vn(12, 22)))
        {
            await app.SetDayOk(rep, D(24), PlanDayType.Field, tanLap);
            Assert.Null(await app.PlanAs(rep, (p, s) => p.SubmitAsync(s, W52)));
        }
        var plan = await app.LoadPlan(rep.Id, W52);
        Assert.Equal(Sunday20, plan.SubmittedAtUtc);
        var snap = JsonSerializer.Deserialize<PlanSnapshot>(plan.SubmittedSnapshot!)!;
        Assert.Equal(Sunday20, snap.SubmittedAtUtc);
        var thu = snap.Days.Single(d => d.Date == D(24));
        Assert.Equal([await app.CommuneName(tanHuong)], thu.CommuneNames);
        Assert.Equal([tanHuong], thu.CommuneIds);
        Assert.Equal(tanLap, plan.Days.Single(d => d.Date == D(24)).Communes.Single().CommuneId);
    }

    [Fact]
    public async Task BR14_submitted_field_day_cannot_become_empty()
    {
        var rep = await app.NewRepAsync();
        var c = await app.NewCommuneAsync();
        using var _ = app.Clock.Freeze(Sunday20);
        await app.FillWeek(rep, W52, c);
        Assert.Null(await app.PlanAs(rep, (p, s) => p.SubmitAsync(s, W52)));
        Assert.Equal(PlanService.EmptyFieldDay, await app.PlanAs(rep, (p, s) => p.SetDayAsync(s, D(25), PlanDayType.Field, [])));
    }

    [Fact]
    public async Task BR14_edits_after_submit_are_audited()
    {
        var rep = await app.NewRepAsync();
        var (c, other) = (await app.NewCommuneAsync(), await app.NewCommuneAsync());
        using var _ = app.Clock.Freeze(Sunday20);
        await app.FillWeek(rep, W52, c);
        Assert.Null(await app.PlanAs(rep, (p, s) => p.SubmitAsync(s, W52)));
        await app.SetDayOk(rep, D(24), PlanDayType.Field, other);

        using var scope = app.Factory.Services.CreateScope();
        var key = WeeklyPlan.Key(D(24), rep.Id);
        var logs = await scope.ServiceProvider.GetRequiredService<AppDbContext>().AuditLogs
            .Where(l => l.Entity == nameof(PlanDayCommune) && l.Key.StartsWith(key)).ToListAsync();
        Assert.StartsWith("KH-2026-12-24", key);
        Assert.Contains(logs, l => l.Action == AuditAction.Delete && l.Key.EndsWith("xa-" + c));
        Assert.Contains(logs, l => l.Action == AuditAction.Insert && l.Key.EndsWith("xa-" + other));
    }

    [Fact]
    public async Task BR55_rep_edits_only_own_plan()
    {
        var (a, b) = (await app.NewRepAsync(), await app.NewRepAsync());
        var (c, other) = (await app.NewCommuneAsync(), await app.NewCommuneAsync());
        using var _ = app.Clock.Freeze(Sunday20);
        await app.SetDayOk(a, D(24), PlanDayType.Field, c);
        await app.SetDayOk(b, D(24), PlanDayType.Field, other);
        Assert.Equal(c, (await app.LoadPlan(a.Id, W52)).Days.Single(d => d.Date == D(24)).Communes.Single().CommuneId);
        Assert.Equal(other, (await app.LoadPlan(b.Id, W52)).Days.Single(d => d.Date == D(24)).Communes.Single().CommuneId);
    }

    [Fact]
    public async Task BR55_office_user_cannot_edit_plans()
    {
        var sup = await app.NewSupervisorAsync(app.BranchAId);
        using var _ = app.Clock.Freeze(Sunday20);
        await Assert.ThrowsAsync<ForbiddenException>(() => app.PlanAs(sup, (p, s) => p.SetDayAsync(s, D(24), PlanDayType.Off, [])));
    }

    [Fact]
    public async Task BR12_outlet_must_belong_to_selected_commune()
    {
        var (rep, other) = (await app.NewRepAsync(), await app.NewRepAsync());
        var (tanLap, vuLang) = (await app.NewCommuneAsync("Tân Lập"), await app.NewCommuneAsync("Vũ Lăng"));
        var inVuLang = await app.NewOutletAsync("Ở Vũ Lăng", rep: rep.Id, communeId: vuLang);
        var notMine = await app.NewOutletAsync("Của người khác", rep: other.Id, communeId: tanLap);
        using var _ = app.Clock.Freeze(Sunday20);
        await app.SetDayOk(rep, D(21), PlanDayType.Field, tanLap);
        Assert.Equal(PlanService.OutletNotInDay, await app.PlanAs(rep, (p, s) => p.ToggleOutletAsync(s, D(21), inVuLang)));
        Assert.Equal(PlanService.OutletNotInDay, await app.PlanAs(rep, (p, s) => p.ToggleOutletAsync(s, D(21), notMine)));
    }

    [Fact]
    public async Task BR11_commune_must_be_in_rep_branch_province()
    {
        var rep = await app.NewRepAsync();
        using var _ = app.Clock.Freeze(Sunday20);
        int ninhBinh;
        using (var scope = app.Factory.Services.CreateScope())
            ninhBinh = await scope.ServiceProvider.GetRequiredService<AppDbContext>().Communes.Where(c => c.Name == "Kim Sơn").Select(c => c.Id).SingleAsync();
        Assert.Equal(PlanService.CommuneOutOfScope, await app.PlanAs(rep, (p, s) => p.SetDayAsync(s, D(22), PlanDayType.Field, [ninhBinh])));
    }
}
