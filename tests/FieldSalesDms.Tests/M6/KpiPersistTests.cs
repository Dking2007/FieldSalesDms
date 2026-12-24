using System.Text.Json;
using FieldSalesDms.Web.Domain;
using FieldSalesDms.Web.Jobs;
using FieldSalesDms.Web.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using static FieldSalesDms.Tests.M6.KpiScenario;

namespace FieldSalesDms.Tests.M6;

/// <summary>
/// Lưu, chốt, tính lại KPI (BR-116) và KpiJob. Tổng điểm của KpiScenario (tháng 11/2037): không có sản phẩm MỚI nên K03 không vào tổng,
/// K12 chờ đối chiếu tháng → (3000 + 1607,10 + 106,64 + 800 + 729,19 + 280 + 555,54 + 333,32 + 377,76 + 300) / 87 = 92,98.
/// Bản kế hoạch ghi 91,13 vì tính cả K03 = 75; trong CSDL dùng chung độ phủ toàn phòng không cố định được nên K03 thử riêng ở KpiMeasureTests.
/// </summary>
[Collection(nameof(AppCollection))]
public class KpiPersistTests(AppFixture app)
{
    private const decimal ScenarioTotal = 92.98m;

    private Task<KpiMonthlyScore> ComputeAsync(KpiScenario s, DateOnly? asOf = null) =>
        s.Use<KpiService, KpiMonthlyScore>(k => k.ComputeAsync(s.Rep.Id, Year, Month, asOf ?? MonthEnd));

    private Task<int> SetWeightsAsync(params (string Code, int Weight)[] w) => Db(app, async db =>
    {
        foreach (var (code, weight) in w) await db.KpiDefinitions.Where(k => k.Code == code).ExecuteUpdateAsync(x => x.SetProperty(k => k.Weight, weight));
        return 0;
    });

    private Task<int> RestoreWeightsAsync() => SetWeightsAsync(FieldSalesDms.Web.Data.Seed.DefaultKpis.All.Select(k => (k.Code, k.Weight)).ToArray());

    [Fact]
    public async Task BR116_compute_upserts_12_results_and_monthly_score()
    {
        var s = await CreateAsync(app);
        var score = await ComputeAsync(s);
        await ComputeAsync(s); // lần hai ghi đè, không thêm dòng
        var rows = await Db(app, db => db.KpiResults.AsNoTracking().Where(r => r.RepId == s.Rep.Id).ToListAsync());
        Assert.Equal(12, rows.Count);
        Assert.Equal(1, await Db(app, db => db.KpiMonthlyScores.CountAsync(x => x.RepId == s.Rep.Id)));
        Assert.Equal((ScenarioTotal, "A", false, MonthEnd, 24), (score.TotalScore, score.Grade, score.IsFinal, score.AsOf, score.WorkingDays));
        Assert.Equal(120.00m, rows.Single(r => r.KpiCode == "K01").Score);
        Assert.Equal(KpiMissing.AwaitingSettlement, rows.Single(r => r.KpiCode == "K12").MissingReason);
        Assert.Null(rows.Single(r => r.KpiCode == "K12").Score);
        var groups = JsonSerializer.Deserialize<Dictionary<string, decimal?>>(score.GroupScores)!;
        Assert.Equal(115.18m, groups["Result"]); // (3000 + 1607,10) / 40, K03 chưa có điểm
        Assert.Equal(63.86m, groups["Activity"]);
    }

    [Fact]
    public async Task BR116_finalized_month_ignores_new_visits_and_weight_changes()
    {
        var s = await CreateAsync(app);
        await ComputeAsync(s);
        await Db(app, db => db.KpiMonthlyScores.Where(x => x.RepId == s.Rep.Id).ExecuteUpdateAsync(x => x.SetProperty(m => m.IsFinal, true)));
        await Db(app, db => db.KpiResults.Where(x => x.RepId == s.Rep.Id).ExecuteUpdateAsync(x => x.SetProperty(m => m.IsFinal, true)));
        await s.AddVisitsAsync([new(s.Outlets[0], new(Year, Month, 20), 40, 25_000)]);
        await SetWeightsAsync(("K01", 30));
        try
        {
            var again = await ComputeAsync(s);
            await s.Use<KpiService, int>(k => k.RecomputeOpenMonthsAsync());
            Assert.Equal(ScenarioTotal, again.TotalScore);
            var stored = await Db(app, db => db.KpiMonthlyScores.AsNoTracking().SingleAsync(x => x.RepId == s.Rep.Id));
            Assert.Equal((ScenarioTotal, true), (stored.TotalScore, stored.IsFinal));
            Assert.Equal(7_500_000m, await Db(app, db => db.KpiResults.Where(r => r.RepId == s.Rep.Id && r.KpiCode == "K01").Select(r => r.Actual).SingleAsync()));
        }
        finally { await RestoreWeightsAsync(); }
    }

    [Fact]
    public async Task BR111_weight_change_recomputes_provisional_month()
    {
        var s = await CreateAsync(app);
        await ComputeAsync(s);
        await SetWeightsAsync(("K01", 30), ("K04", 3));
        try
        {
            await s.Use<KpiService, int>(k => k.RecomputeOpenMonthsAsync());
            var stored = await Db(app, db => db.KpiMonthlyScores.AsNoTracking().SingleAsync(x => x.RepId == s.Rep.Id));
            Assert.Equal(99.11m, stored.TotalScore); // (8089,55 + 120×5 − 13,33×5) / 87, K12 vẫn chờ
        }
        finally { await RestoreWeightsAsync(); }
    }

    [Fact]
    public async Task BR111_default_target_change_rescored_on_open_month_but_not_rep_override()
    {
        var s = await CreateAsync(app);
        await ComputeAsync(s);
        await Db(app, db => db.KpiDefinitions.Where(k => k.Code == "K04").ExecuteUpdateAsync(x => x.SetProperty(k => k.DefaultTarget, 4m)));
        try
        {
            await s.Use<KpiService, int>(k => k.RecomputeOpenMonthsAsync());
            var k04 = await Db(app, db => db.KpiResults.AsNoTracking().SingleAsync(r => r.RepId == s.Rep.Id && r.KpiCode == "K04"));
            Assert.Equal((4m, 50.00m), (k04.Target, k04.Score));
        }
        finally { await Db(app, db => db.KpiDefinitions.Where(k => k.Code == "K04").ExecuteUpdateAsync(x => x.SetProperty(k => k.DefaultTarget, 15m))); }
    }

    [Fact]
    public async Task BR116_unfinalize_allows_recompute()
    {
        var s = await CreateAsync(app);
        await ComputeAsync(s);
        await Db(app, db => db.KpiMonthlyScores.Where(x => x.RepId == s.Rep.Id).ExecuteUpdateAsync(x => x.SetProperty(m => m.IsFinal, true)));
        await s.Use<KpiService, int>(async k => { await k.UnfinalizeMonthAsync(Year, Month, default); return 0; });
        await s.AddVisitsAsync([new(s.Outlets[9], new(Year, Month, 20), 10, 25_000)]); // điểm 9 có phiếu → độ phủ 100%
        var again = await ComputeAsync(s);
        Assert.False(again.IsFinal);
        Assert.NotEqual(ScenarioTotal, again.TotalScore);
    }

    [Fact]
    public async Task BR146_new_rep_flagged_and_still_scored()
    {
        var s = await CreateAsync(app, repStart: new(Year, 10, 15));
        var score = await ComputeAsync(s);
        Assert.True(score.IsNewRep);
        Assert.NotNull(score.TotalScore);
        var old = await CreateAsync(app, baseline: false, full: false);
        Assert.False((await ComputeAsync(old)).IsNewRep);
    }

    [Fact]
    public async Task BR116_kpi_job_computes_yesterday_in_vn_time()
    {
        var s = await CreateAsync(app);
        // Giữ điểm vị trí của các test khác: lần chạy năm 2037 không được dọn điểm vị trí năm 2026
        var retention = await Db(app, db => db.Settings.Where(x => x.Key == "LocationRetentionMonths").Select(x => x.Value).SingleAsync());
        await Db(app, db => db.Settings.Where(x => x.Key == "LocationRetentionMonths").ExecuteUpdateAsync(x => x.SetProperty(v => v.Value, "600")));
        try
        {
            KpiMonthlyScore first, second;
            using (var scope = app.Factory.Services.CreateScope())
            {
                Assert.Equal(JobRunStatus.Finished, await scope.ServiceProvider.GetRequiredService<JobRunner>().RunAsync("KpiJob", new(Year, 12, 1), default));
                first = await scope.ServiceProvider.GetRequiredService<FieldSalesDms.Web.Data.AppDbContext>().KpiMonthlyScores.AsNoTracking().SingleAsync(x => x.RepId == s.Rep.Id && x.Month == Month);
            }
            using (var scope = app.Factory.Services.CreateScope())
            {
                Assert.Equal(JobRunStatus.Finished, await scope.ServiceProvider.GetRequiredService<JobRunner>().RunAsync("KpiJob", new(Year, 12, 1), default));
                second = await scope.ServiceProvider.GetRequiredService<FieldSalesDms.Web.Data.AppDbContext>().KpiMonthlyScores.AsNoTracking().SingleAsync(x => x.RepId == s.Rep.Id && x.Month == Month);
            }
            Assert.Equal((MonthEnd, ScenarioTotal), (first.AsOf, first.TotalScore));
            Assert.Equal((first.AsOf, first.TotalScore, first.Grade), (second.AsOf, second.TotalScore, second.Grade));
            Assert.Equal(12, await Db(app, db => db.KpiResults.CountAsync(r => r.RepId == s.Rep.Id && r.Month == Month)));
            // tháng trước chưa chốt cũng được tính lại đến hết tháng
            Assert.Equal(new DateOnly(Year, 10, 31), await Db(app, db => db.KpiMonthlyScores.Where(x => x.RepId == s.Rep.Id && x.Month == 10).Select(x => x.AsOf).SingleAsync()));
        }
        finally
        {
            await Db(app, db => db.Settings.Where(x => x.Key == "LocationRetentionMonths").ExecuteUpdateAsync(x => x.SetProperty(v => v.Value, retention)));
        }
    }

    [Fact]
    public async Task BR116_finalize_month_computes_to_month_end_then_locks()
    {
        var s = await CreateAsync(app);
        await ComputeAsync(s, new(Year, Month, 14));
        await s.Use<KpiService, int>(async k => { await k.FinalizeMonthAsync(Year, Month, default); return 0; });
        var stored = await Db(app, db => db.KpiMonthlyScores.AsNoTracking().SingleAsync(x => x.RepId == s.Rep.Id));
        Assert.Equal((MonthEnd, true, ScenarioTotal), (stored.AsOf, stored.IsFinal, stored.TotalScore));
        Assert.True(await Db(app, db => db.KpiResults.Where(r => r.RepId == s.Rep.Id).AllAsync(r => r.IsFinal)));
        await s.Use<KpiService, int>(async k => { await k.UnfinalizeMonthAsync(Year, Month, default); return 0; });
    }

    [Fact]
    public async Task BR126_job_rolls_up_and_deletes_pings_older_than_retention()
    {
        var rep = await app.NewRepAsync();
        LocationPing P(DateTime at, double lat, LocationSource src = LocationSource.AppOpen, int? refId = null) =>
            new() { RepId = rep.Id, AtUtc = at, BusinessDate = DateOnly.FromDateTime(at.AddHours(7)), Latitude = lat, Longitude = 105.0, Source = src, RefId = refId };
        await Db(app, async db =>
        {
            db.LocationPings.AddRange(
                P(new(2024, 10, 10, 1, 0, 0, DateTimeKind.Utc), 21.0),
                P(new(2024, 10, 10, 3, 0, 0, DateTimeKind.Utc), 21.01, LocationSource.Visit, 77),
                P(new(2024, 10, 10, 5, 0, 0, DateTimeKind.Utc), 21.02, LocationSource.Visit, 78),
                P(new(2026, 11, 10, 3, 0, 0, DateTimeKind.Utc), 21.0));
            await db.SaveChangesAsync();
            return 0;
        });
        using (var scope = app.Factory.Services.CreateScope())
        {
            var job = scope.ServiceProvider.GetServices<IScheduledJob>().OfType<KpiJob>().Single();
            await job.RollUpPingsAsync(new(2026, 12, 1), default);
            await job.RollUpPingsAsync(new(2026, 12, 1), default); // chạy lại không sinh thêm
        }
        var left = await Db(app, db => db.LocationPings.AsNoTracking().Where(p => p.RepId == rep.Id).ToListAsync());
        Assert.Equal([new DateOnly(2026, 11, 10)], left.Select(p => p.BusinessDate));
        var sum = await Db(app, db => db.TravelDaySummaries.AsNoTracking().SingleAsync(x => x.RepId == rep.Id));
        Assert.Equal((new DateOnly(2024, 10, 10), 3, 2), (sum.BusinessDate, sum.PingCount, sum.PlacesCount));
        Assert.InRange(sum.EstimatedMeters, 2200, 2250); // 2 × 0,01° vĩ độ ≈ 2 × 1112 m
    }
}
