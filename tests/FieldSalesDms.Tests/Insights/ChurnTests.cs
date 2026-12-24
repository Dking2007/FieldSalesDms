using FieldSalesDms.Tests.M4;
using FieldSalesDms.Web.Services.Insights;
using Microsoft.EntityFrameworkCore;

namespace FieldSalesDms.Tests.Insights;

/// <summary>Khả năng điểm thôi mua và 3 lý do (M7b Task 6, market-intelligence §2.4, BR-183).</summary>
[Collection(nameof(AppCollection))]
public class ChurnTests(AppFixture app)
{
    [Fact]
    public void MI_logistic_learns_separable_data()
    {
        var rnd = new Random(11);
        var x = Enumerable.Range(0, 400).Select(_ => new[] { rnd.NextDouble() * 10 - 5, rnd.NextDouble() * 10 - 5 }).ToArray();
        var y = x.Select(p => p[0] + 2 * p[1] > 0 ? 1 : 0).ToArray();
        var m = new LogisticRegression();
        m.Fit(x, y, lr: 0.5, epochs: 800);
        var correct = x.Select((p, i) => (m.Predict(p) >= 0.5 ? 1 : 0) == y[i]).Count(ok => ok);
        Assert.True(correct >= 380, $"{correct}/400");
    }

    [Fact]
    public void MI_logistic_reasons_ordered_by_contribution()
    {
        var m = LogisticRegression.FromWeights([2, 0.5, 1]);
        Assert.Equal([0, 2, 1], m.Explain([1, 1, 1]).Select(c => c.Feature));
    }

    [Fact]
    public void MI_churn_features_give_readable_reasons()
    {
        var t = new DateOnly(2036, 10, 31);
        // Mua đều 10 ngày một lần (40 bao), lần cuối 7/10 rồi 2 lần ghé không bán, một lần chê vì dùng hàng đối thủ.
        // 45 ngày gần nhất 30 bao, 45 ngày trước đó 80 bao → giảm 62,5%, làm tròn 63%
        var visits = new List<ChurnVisit>();
        for (var d = new DateOnly(2036, 6, 10); d <= new DateOnly(2036, 8, 20); d = d.AddDays(10)) visits.Add(new(d, true, 40, false));
        visits.Add(new(new DateOnly(2036, 9, 20), true, 20, false));
        visits.Add(new(new DateOnly(2036, 10, 7), true, 10, false));
        visits.Add(new(new DateOnly(2036, 10, 20), false, 0, true));
        visits.Add(new(new DateOnly(2036, 10, 28), false, 0, false));
        var f = ChurnFeatures.At(t, visits, 1)!;
        Assert.Equal(2.4, f.LateRatio);
        Assert.Equal(2, f.NoSaleStreak);
        Assert.Equal(1, f.CompetitorNotes);
        Assert.Equal(["Trễ 2,4 lần chu kỳ", "Giảm 63% số lượng", "2 lần ghé liền không bán"], f.RuleReasons());
        Assert.Null(ChurnFeatures.At(new DateOnly(2037, 3, 1), visits, 0)); // không mua trong 90 ngày: không phải điểm đang mua
    }

    [Fact]
    public async Task MI_churn_uses_rule_before_300_cases_and_run_is_idempotent()
    {
        Assert.Equal(ChurnService.Rule, ChurnService.MethodFor(120));
        Assert.Equal(ChurnService.Logistic, ChurnService.MethodFor(300));
        var rep = await app.NewRepAsync();
        var p = (await app.NewProductAsync()).Id;
        var o = await app.OutletAsync(rep.Id);
        await app.Db(db => db.Outlets.Where(x => x.Id == o).ExecuteUpdateAsync(u => u.SetProperty(x => x.HealthScore, 30)));
        await app.SellAsync(rep.Id, o, new DateOnly(2036, 9, 1), (p, 20));
        await app.SellAsync(rep.Id, o, new DateOnly(2036, 10, 1), (p, 20));
        var asOf = new DateOnly(2036, 10, 31);

        await app.Svc<ChurnService, int>(c => c.RunMonthlyAsync(asOf));
        await app.Svc<ChurnService, int>(c => c.RunMonthlyAsync(asOf));

        var row = Assert.Single(await app.Db(db => db.ChurnScores.Where(c => c.OutletId == o).ToListAsync()));
        Assert.Equal((ChurnService.Rule, 0.7), (row.Method, row.Probability));
    }

    [Fact]
    public async Task MI_monthly_insight_job_runs_only_on_day_1()
    {
        var rep = await app.NewRepAsync();
        var p = (await app.NewProductAsync()).Id;
        var o = await app.OutletAsync(rep.Id);
        await app.Db(db => db.Outlets.Where(x => x.Id == o).ExecuteUpdateAsync(u => u.SetProperty(x => x.HealthScore, 80)));
        await app.SellAsync(rep.Id, o, new DateOnly(2037, 1, 10), (p, 20));

        await app.RunJobAsync<FieldSalesDms.Web.Jobs.InsightMonthlyJob>(new DateOnly(2037, 2, 2));
        Assert.False(await app.Db(db => db.ChurnScores.AnyAsync(c => c.OutletId == o)));
        await app.RunJobAsync<FieldSalesDms.Web.Jobs.InsightMonthlyJob>(new DateOnly(2037, 2, 1));
        var row = Assert.Single(await app.Db(db => db.ChurnScores.Where(c => c.OutletId == o).ToListAsync()));
        Assert.Equal(new DateOnly(2037, 1, 31), row.AsOf);
    }
}
