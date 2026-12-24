using FieldSalesDms.Web.Domain;
using FieldSalesDms.Web.Services;
using Microsoft.Extensions.DependencyInjection;
using static FieldSalesDms.Tests.PlanKit;

namespace FieldSalesDms.Tests;

[Collection(nameof(AppCollection))]
public class PlanReviewTests(AppFixture app)
{
    /// <summary>Kế hoạch tuần 52 đã trình CN 20/12: T4 Nhận hàng, T5 Tân Hương, còn lại ở xã c. Trả mã kế hoạch và các xã.</summary>
    private async Task<(int PlanId, int TanHuong, int FieldSales)> SubmittedPlan(AppUser rep)
    {
        var (c, tanHuong, tanLap) = (await app.NewCommuneAsync(), await app.NewCommuneAsync("Tân Hương"), await app.NewCommuneAsync("Tân Lập"));
        using var _ = app.Clock.Freeze(Vn(12, 20));
        await app.FillWeek(rep, W52, c);
        await app.SetDayOk(rep, D(23), PlanDayType.Restock);
        await app.SetDayOk(rep, D(24), PlanDayType.Field, tanHuong);
        Assert.Null(await app.PlanAs(rep, (p, s) => p.SubmitAsync(s, W52)));
        return ((await app.LoadPlan(rep.Id, W52)).Id, tanHuong, tanLap);
    }

    [Fact]
    public async Task BR14_compare_marks_only_changed_days()
    {
        var rep = await app.NewRepAsync();
        var (id, tanHuong, tanLap) = await SubmittedPlan(rep);
        using (app.Clock.Freeze(Vn(12, 22)))
            await app.SetDayOk(rep, D(24), PlanDayType.Field, tanLap);

        var cmp = (await app.PlanAs(rep, (p, s) => p.CompareAsync(s, id)))!;
        Assert.Equal(1, cmp.RevisionNo);
        var thu = cmp.Days.Single(d => d.Date == D(24));
        Assert.True(thu.Changed);
        Assert.Equal([await app.CommuneName(tanHuong)], thu.Submitted!.Communes);
        Assert.Equal([await app.CommuneName(tanLap)], thu.Current.Communes);
        var wed = cmp.Days.Single(d => d.Date == D(23));
        Assert.False(wed.Changed);
        Assert.Equal("Nhận hàng", wed.Current.Label);
        Assert.Single(cmp.Days, d => d.Changed);

        var draftRep = await app.NewRepAsync();
        using (app.Clock.Freeze(Vn(12, 20)))
            await app.SetDayOk(draftRep, D(24), PlanDayType.Off);
        var draftId = (await app.LoadPlan(draftRep.Id, W52)).Id;
        var draft = (await app.PlanAs(draftRep, (p, s) => p.CompareAsync(s, draftId)))!;
        Assert.All(draft.Days, d => { Assert.Null(d.Submitted); Assert.False(d.Changed); });
    }

    [Fact]
    public async Task BR220_weekly_plan_has_no_supervisor_note_or_approval()
    {
        Assert.Null(typeof(WeeklyPlan).GetProperty("SupervisorNote"));
        Assert.Null(typeof(WeeklyPlan).GetProperty("NotedById"));
        Assert.Null(typeof(PlanService).GetMethod("SaveNoteAsync"));
        Assert.DoesNotContain(Enum.GetNames<PlanStatus>(), n => n.Contains("Approv"));
        await Task.CompletedTask;
    }

    [Fact]
    public async Task BR15_office_roles_view_plans_in_scope()
    {
        var rep = await app.NewRepAsync();
        var (id, _, _) = await SubmittedPlan(rep);
        var admin = await app.NewUserAsync(AppRoles.Admin);
        var analyst = await app.NewUserAsync(AppRoles.Analyst);
        var sup = await app.NewSupervisorAsync(app.BranchAId);
        foreach (var u in new[] { admin, analyst, sup })
            Assert.NotNull(await app.PlanAs(u, (p, s) => p.CompareAsync(s, id)));
    }

    [Fact]
    public async Task BR51_supervisor_sees_other_branch_plan_but_other_rep_does_not()
    {
        var rep = await app.NewRepAsync(app.BranchBId);
        using var _f = app.Clock.Freeze(Vn(12, 20));
        await app.SetDayOk(rep, D(24), PlanDayType.Off);
        var id = (await app.LoadPlan(rep.Id, W52)).Id;
        var supA = await app.NewSupervisorAsync(app.BranchAId);
        var otherRep = await app.NewRepAsync(app.BranchBId);
        Assert.NotNull(await app.PlanAs(supA, (p, s) => p.CompareAsync(s, id)));
        Assert.Null(await app.PlanAs(otherRep, (p, s) => p.CompareAsync(s, id)));
        Assert.NotNull(await app.PlanAs(await app.NewSupervisorAsync(app.BranchBId), (p, s) => p.CompareAsync(s, id)));
    }

    [Fact]
    public async Task BR211_restock_date_comes_from_weekly_plan()
    {
        var rep = await app.NewRepAsync();
        using var _ = app.Clock.Freeze(Vn(12, 15));
        await app.SetDayOk(rep, D(19), PlanDayType.Restock);
        using var scope = app.Factory.Services.CreateScope();
        var sp = scope.ServiceProvider;
        Assert.Equal(D(19), await sp.GetRequiredService<PlanService>().NextRestockDateAsync(rep.Id, D(15)));
        Assert.Null(await sp.GetRequiredService<PlanService>().NextRestockDateAsync(rep.Id, D(19)));
        Assert.IsType<PlanService>(sp.GetRequiredService<IRestockScheduleSource>());
        var plan = await sp.GetRequiredService<StockService>().SuggestRestockAsync(rep.Id);
        Assert.Equal(D(19), plan.NextRestockDate);
        Assert.Equal(4, plan.DaysToNext);
        Assert.Equal(RestockBasis.NoSalesData, plan.Basis);
    }

    [Fact]
    public async Task BR16_planned_communes_for_date()
    {
        var rep = await app.NewRepAsync();
        var (tanLap, vuSon) = (await app.NewCommuneAsync("Tân Lập"), await app.NewCommuneAsync("Vũ Sơn"));
        var o1 = await app.NewOutletAsync("O1", rep: rep.Id, communeId: vuSon);
        var o2 = await app.NewOutletAsync("O2", rep: rep.Id, communeId: tanLap);
        using var _ = app.Clock.Freeze(Vn(12, 20));
        await app.SetDayOk(rep, D(21), PlanDayType.Field, tanLap, vuSon);
        await app.ToggleOk(rep, D(21), o1);
        await app.ToggleOk(rep, D(21), o2);
        await app.SetDayOk(rep, D(26), PlanDayType.Off);

        using var scope = app.Factory.Services.CreateScope();
        var plans = scope.ServiceProvider.GetRequiredService<PlanService>();
        Assert.Equal(new[] { tanLap, vuSon }.Order(), (await plans.PlannedCommuneIdsAsync(rep.Id, D(21))).Order());
        Assert.Equal([o1, o2], await plans.PlannedOutletIdsAsync(rep.Id, D(21)));
        Assert.Empty(await plans.PlannedCommuneIdsAsync(rep.Id, D(26)));
        Assert.Equal(PlanDayType.Off, await plans.DayTypeAsync(rep.Id, D(26)));
        Assert.Equal(PlanDayType.Field, await plans.DayTypeAsync(rep.Id, D(21)));
        Assert.Null(await plans.DayTypeAsync(rep.Id, D(28)));
        Assert.Equal(W52, (await plans.FindAsync(rep.Id, W52))!.WeekStart);
        Assert.Null(await plans.FindAsync(rep.Id, D(28)));
    }
}

[Collection(nameof(AppCollection))]
public class PlanRestockPageTests(AppFixture app)
{
    [Fact]
    public async Task BR211_F6_explains_restock_date_from_plan()
    {
        var rep = await app.NewRepAsync();
        var product = await M4.M4Data.NewProductAsync(app, "Sản phẩm A");
        var outlet = await M4.M4Data.NewOutletAtAsync(app, rep.Id);
        using (app.Clock.Freeze(PlanKit.Vn(12, 10))) await M4.M4Data.ReceiveAsync(app, rep, product.Id, 100);
        await M4.M4Data.InsertVisitAsync(app, rep.Id, outlet, lines: [(product.Id, 30)], visitedAtUtc: PlanKit.Vn(12, 12));
        using var _ = app.Clock.Freeze(PlanKit.Vn(12, 15));
        await app.SetDayOk(rep, PlanKit.D(19), PlanDayType.Restock);
        var html = await (await app.ClientAsync(rep.UserName!)).GetStringAsync("/field/hang");
        Assert.Contains("đủ đến lần nhận hàng sau (Thứ Bảy 19/12)", html);
    }
}
