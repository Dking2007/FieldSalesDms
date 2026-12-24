using FieldSalesDms.Tests.M4;
using FieldSalesDms.Web.Data;
using FieldSalesDms.Web.Domain;
using FieldSalesDms.Web.Jobs;
using FieldSalesDms.Web.Services;
using FieldSalesDms.Web.Services.Lifecycle;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace FieldSalesDms.Tests.M5;

/// <summary>OutletLifecycleService.RecomputeOutletsAsync và OutletStatsJob (BR-103, 130, 132, 139, 157, 159). Mỗi test tự tạo chuyên viên, điểm bán.</summary>
[Collection(nameof(AppCollection))]
public class OutletStatsJobTests(AppFixture app)
{
    private static readonly DateOnly T = new(2026, 12, 16);
    private static readonly LifecycleSettings S = LifecycleSettings.Default;

    private async Task Recompute(int outletId, DateOnly today, LifecycleSettings? s = null)
    {
        using var scope = app.Factory.Services.CreateScope();
        await scope.ServiceProvider.GetRequiredService<OutletLifecycleService>().RecomputeOutletsAsync([outletId], today, s ?? S);
    }

    private Task<Outlet> Outlet(int id) => app.Db(db => db.Outlets.AsNoTracking().SingleAsync(o => o.Id == id));

    private async Task<(AppUser Rep, Product P, int Outlet)> Setup(LifecycleStage stage = LifecycleStage.Prospect)
    {
        var rep = await app.NewRepAsync();
        var p = await app.NewProductAsync("Hàng " + TestData.Unique());
        var o = await app.NewOutletAtAsync(rep.Id);
        if (stage != LifecycleStage.Prospect) await app.EditOutlet(o, x => x.LifecycleStage = stage);
        return (rep, p, o);
    }

    /// <summary>count lần mua cách đều step ngày, lần cuối là last.</summary>
    private async Task Weekly(AppUser rep, Product p, int outlet, DateOnly last, int count, int qty = 20, int step = 7)
    {
        for (var i = count - 1; i >= 0; i--) await app.AddVisitAsync(outlet, rep.Id, last.AddDays(-step * i), (p.Id, qty));
    }

    [Fact]
    public async Task BR103_job_writes_revenue_last_visit_last_sale_and_tier()
    {
        var (rep, p, o) = await Setup();
        await app.AddVisitAsync(o, rep.Id, T.AddDays(-100), (p.Id, 100)); // ngoài 90 ngày: 1.500.000
        await app.AddVisitAsync(o, rep.Id, T.AddDays(-40), (p.Id, 40));   // 600.000
        await app.AddVisitAsync(o, rep.Id, T.AddDays(-10), (p.Id, 20));   // 300.000
        await app.AddVisitAsync(o, rep.Id, T.AddDays(-2));                // Không bán
        await app.AddCancelledVisitAsync(o, rep.Id, T.AddDays(-1), (p.Id, 50));

        await Recompute(o, T, S with { TierThresholds = TierRules.ParseThresholds("100000,500000,1000000,5000000") });
        var x = await Outlet(o);
        Assert.Equal(900_000m, x.Revenue90d);
        Assert.Equal(OutletTier.Silver, x.Tier);
        Assert.Equal(T.AddDays(-10).ToDateTime(new TimeOnly(3, 0), DateTimeKind.Utc), x.LastSaleAtUtc);
        Assert.Equal(T.AddDays(-2).ToDateTime(new TimeOnly(3, 0), DateTimeKind.Utc), x.LastVisitAtUtc);
        Assert.Equal(T.AddDays(-100).ToDateTime(new TimeOnly(3, 0), DateTimeKind.Utc), x.FirstSaleAtUtc);
        Assert.NotNull(x.HealthScore);

        await Recompute(o, T); // chưa đặt ngưỡng hạng → chưa có hạng
        Assert.Equal(OutletTier.None, (await Outlet(o)).Tier);
    }

    [Fact]
    public async Task BR133_job_writes_cycle_only_with_three_sale_days()
    {
        var (rep, p, o) = await Setup();
        await Weekly(rep, p, o, T.AddDays(-1), 2);
        await Recompute(o, T);
        var two = await Outlet(o);
        Assert.Null(two.OrderCycleDays);
        Assert.Null(two.NextExpectedSaleAt);
        Assert.Equal(LifecycleStage.New, two.LifecycleStage);

        await app.AddVisitAsync(o, rep.Id, T.AddDays(-15), (p.Id, 20));
        await Recompute(o, T);
        var three = await Outlet(o);
        Assert.Equal(7, three.OrderCycleDays);
        Assert.Equal(T.AddDays(6), three.NextExpectedSaleAt);
        Assert.Equal(Regularity.Regular, three.Regularity);
    }

    [Fact]
    public async Task BR130_job_writes_stage_history_once_when_stage_changes()
    {
        var (rep, p, o) = await Setup(LifecycleStage.Active);
        await Weekly(rep, p, o, T.AddDays(-22), 8);

        await Recompute(o, T);
        var night1 = await Outlet(o);
        Assert.Equal(LifecycleStage.Active, night1.LifecycleStage);
        Assert.Equal(LifecycleStage.AtRisk, night1.PendingStage);
        Assert.NotNull(night1.PendingSinceUtc);
        Assert.Equal(0, await app.Db(db => db.OutletStageHistories.CountAsync(h => h.OutletId == o)));

        await Recompute(o, T.AddDays(1));
        await Recompute(o, T.AddDays(1));
        var night2 = await Outlet(o);
        Assert.Equal(LifecycleStage.AtRisk, night2.LifecycleStage);
        Assert.Null(night2.PendingStage);
        Assert.NotNull(night2.StageChangedAtUtc);
        var h = await app.Db(db => db.OutletStageHistories.Where(x => x.OutletId == o).ToListAsync());
        var row = Assert.Single(h);
        Assert.Equal((LifecycleStage.Active, LifecycleStage.AtRisk), (row.FromStage, row.ToStage));
        Assert.Null(row.ChangedById);
        Assert.Equal("Tự tính hằng đêm", row.Reason);
    }

    [Fact]
    public async Task BR160_job_rerun_same_date_keeps_pending()
    {
        var (rep, p, o) = await Setup(LifecycleStage.Active);
        await Weekly(rep, p, o, T.AddDays(-22), 8);
        await Recompute(o, T);
        await Recompute(o, T);
        var x = await Outlet(o);
        Assert.Equal(LifecycleStage.Active, x.LifecycleStage);
        Assert.Equal(LifecycleStage.AtRisk, x.PendingStage);
    }

    [Fact]
    public async Task BR132_job_marks_comeback_when_dormant_outlet_bought_again()
    {
        var (rep, p, o) = await Setup(LifecycleStage.Dormant);
        await Weekly(rep, p, o, T.AddDays(-100), 6);
        await app.AddVisitAsync(o, rep.Id, T.AddDays(-1), (p.Id, 20));

        await Recompute(o, T);
        var x = await Outlet(o);
        Assert.Equal(LifecycleStage.Active, x.LifecycleStage);
        Assert.Equal(T.AddDays(29), x.ComebackUntil);
        var h = Assert.Single(await app.Db(db => db.OutletStageHistories.Where(y => y.OutletId == o).ToListAsync()));
        Assert.Equal("Quay lại", h.Reason);
        Assert.Equal(LifecycleStage.Dormant, h.FromStage);
    }

    [Fact]
    public async Task BR139_job_upserts_outlet_habit()
    {
        var (rep, p, o) = await Setup();
        await app.AddVisitAsync(o, rep.Id, T.AddDays(-15), (p.Id, 20));
        await app.AddVisitAsync(o, rep.Id, T.AddDays(-8), (p.Id, 20));
        await app.AddVisitAsync(o, rep.Id, T.AddDays(-1), (p.Id, 50));

        await Recompute(o, T);
        await Recompute(o, T);
        var habits = await app.Db(db => db.OutletHabits.Where(h => h.OutletId == o).ToListAsync());
        var h = Assert.Single(habits);
        var usual = System.Text.Json.JsonDocument.Parse(h.UsualQuantities).RootElement.EnumerateArray().Single();
        Assert.Equal((p.Id, 30), (usual.GetProperty("productId").GetInt32(), usual.GetProperty("qty").GetInt32()));
        var mix = System.Text.Json.JsonDocument.Parse(h.ProductMix).RootElement.EnumerateArray().Single();
        Assert.Equal(100m, mix.GetProperty("pct").GetDecimal());
        Assert.Equal(1.00m, h.SuccessRate90d);
        Assert.Equal(450_000m, h.AvgOrderValue);
    }

    [Fact]
    public async Task BR159_job_opens_and_closes_signals_without_duplicates()
    {
        var (rep, p, o) = await Setup(LifecycleStage.Active);
        await Weekly(rep, p, o, T.AddDays(-10), 4);
        await app.AddVisitAsync(o, rep.Id, T.AddDays(-3));
        await app.AddVisitAsync(o, rep.Id, T.AddDays(-2));
        await app.AddVisitAsync(o, rep.Id, T.AddDays(-1));

        await Recompute(o, T);
        await Recompute(o, T);
        var open = await app.Db(db => db.HabitSignals.Where(x => x.OutletId == o && x.Kind == HabitSignalKind.NoSaleStreak).ToListAsync());
        var sig = Assert.Single(open);
        Assert.Equal(T, sig.OpenedOn);
        Assert.Null(sig.ClosedOn);

        await app.AddVisitAsync(o, rep.Id, T, (p.Id, 20));
        await Recompute(o, T.AddDays(1));
        var after = Assert.Single(await app.Db(db => db.HabitSignals.Where(x => x.OutletId == o && x.Kind == HabitSignalKind.NoSaleStreak).ToListAsync()));
        Assert.Equal(T.AddDays(1), after.ClosedOn);
    }

    [Fact]
    public async Task BR130_job_skips_closed_archived_and_merged_outlets()
    {
        var (rep, p, open) = await Setup();
        var closed = await app.NewOutletAtAsync(rep.Id);
        var archived = await app.NewOutletAtAsync(rep.Id);
        var merged = await app.NewOutletAtAsync(rep.Id);
        await app.EditOutlet(closed, x => x.LifecycleStage = LifecycleStage.Closed);
        await app.EditOutlet(archived, x => x.LifecycleStage = LifecycleStage.Archived);
        await app.EditOutlet(merged, x => x.MergedIntoId = open);
        foreach (var id in new[] { open, closed, archived, merged }) await app.AddVisitAsync(id, rep.Id, T.AddDays(-1), (p.Id, 10));

        int count;
        using (var scope = app.Factory.Services.CreateScope())
            count = await scope.ServiceProvider.GetRequiredService<OutletLifecycleService>().RecomputeAllAsync(T, default);
        Assert.True(count > 0);
        Assert.Equal(LifecycleStage.New, (await Outlet(open)).LifecycleStage);
        Assert.Equal(150_000m, (await Outlet(open)).Revenue90d);
        Assert.Equal(LifecycleStage.Closed, (await Outlet(closed)).LifecycleStage);
        Assert.Equal(0m, (await Outlet(closed)).Revenue90d);
        Assert.Equal(LifecycleStage.Archived, (await Outlet(archived)).LifecycleStage);
        Assert.Equal(0m, (await Outlet(merged)).Revenue90d);
        Assert.Equal(LifecycleStage.Prospect, (await Outlet(merged)).LifecycleStage);
    }

    [Fact]
    public async Task BR157_job_uses_assigned_rep_off_days()
    {
        var (rep, p, o) = await Setup(LifecycleStage.Active);
        var last = T.AddDays(-25);
        await Weekly(rep, p, o, last, 8);
        await Recompute(o, T);
        Assert.Equal(LifecycleStage.AtRisk, (await Outlet(o)).PendingStage);

        for (var d = 1; d <= 6; d++) await app.AddOffDayAsync(rep.Id, last.AddDays(8 + d)); // 6 ngày Nghỉ sau lần mua cuối
        await Recompute(o, T);
        var x = await Outlet(o);
        Assert.Equal(LifecycleStage.Active, x.LifecycleStage);
        Assert.Null(x.PendingStage);
    }

    [Fact]
    public async Task BR137_job_counts_unsold_visits_and_suggests_archive()
    {
        var (rep, _, o) = await Setup();
        for (var i = 3; i >= 1; i--) await app.AddVisitAsync(o, rep.Id, T.AddDays(-i * 5));
        await Recompute(o, T);
        var x = await Outlet(o);
        Assert.Equal(3, x.UnsoldVisitCount);
        Assert.Equal(LifecycleStage.Prospect, x.LifecycleStage);
        Assert.NotNull(x.ArchiveSuggestedOn);
    }

    [Fact]
    public async Task BR102_job_marks_outlet_that_bought_a_current_new_product()
    {
        var rep = await app.NewRepAsync();
        var fresh = await app.NewProductAsync("Mới " + TestData.Unique(), launchDate: T.AddDays(-10), status: ProductStatus.New);
        var old = await app.NewProductAsync("Cũ " + TestData.Unique());
        var (a, b) = (await app.NewOutletAtAsync(rep.Id), await app.NewOutletAtAsync(rep.Id));
        await app.AddVisitAsync(a, rep.Id, T.AddDays(-2), (fresh.Id, 10));
        await app.AddVisitAsync(b, rep.Id, T.AddDays(-2), (old.Id, 10));
        await Recompute(a, T);
        await Recompute(b, T);
        Assert.True((await Outlet(a)).HasCurrentNewProduct);
        Assert.False((await Outlet(b)).HasCurrentNewProduct);
    }

    [Fact]
    public async Task BR103_job_registered_and_runs_through_job_runner()
    {
        using var scope = app.Factory.Services.CreateScope();
        var sp = scope.ServiceProvider;
        var job = sp.GetServices<IScheduledJob>().OfType<OutletStatsJob>().Single();
        Assert.Equal("OutletStatsJob", job.Name);
        Assert.Equal(new TimeOnly(1, 0), job.RunAt);
        var runner = new JobRunner(sp.GetRequiredService<AppDbContext>(), [job], app.Clock, Options.Create(new JobOptions()), NullLogger<JobRunner>.Instance);
        Assert.Equal(JobRunStatus.Finished, await runner.RunAsync(job.Name, new DateOnly(2026, 12, 1), default));
    }
}
