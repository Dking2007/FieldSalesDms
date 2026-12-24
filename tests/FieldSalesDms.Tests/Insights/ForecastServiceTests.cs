using FieldSalesDms.Tests.M4;
using FieldSalesDms.Web.Domain;
using FieldSalesDms.Web.Services.Insights;
using Microsoft.EntityFrameworkCore;

namespace FieldSalesDms.Tests.Insights;

/// <summary>Dự báo lưu theo tuần và sai số đo được (M7b Task 4, BR-168, BR-183). Năm 2035 (1/1/2035 là thứ Hai).</summary>
[Collection(nameof(AppCollection))]
public class ForecastServiceTests(AppFixture app)
{
    private static readonly DateOnly W1 = new(2035, 9, 3), W2 = new(2035, 9, 10);

    private Task AddForecastAsync(Guid rep, int product, DateOnly run, DateOnly week, double value) => app.Db(db =>
    {
        db.Forecasts.Add(new Forecast { RunDate = run, RepId = rep, ProductId = product, WeekStart = week, Horizon = (week.DayNumber - run.DayNumber) / 7 + 1, Predicted = value, Low80 = value, High80 = value, Model = "Holt", CreatedAtUtc = DateTime.UtcNow });
        return db.SaveChangesAsync();
    });

    private Task AddAccuracyAsync(string scope, int weeks, double mape) => app.Db(db =>
    {
        for (var i = 0; i < weeks; i++) db.ForecastAccuracies.Add(new ForecastAccuracy { WeekStart = new DateOnly(2035, 3, 5).AddDays(7 * i), Scope = scope, Mape = mape, PointCount = 1 });
        return db.SaveChangesAsync();
    });

    [Fact]
    public async Task BR168_mape_uses_forecast_made_before_the_week()
    {
        var rep = await app.NewRepAsync();
        var p = (await app.NewProductAsync()).Id;
        await AddForecastAsync(rep.Id, p, W1, W2, 100); // làm từ thứ Hai tuần trước
        await AddForecastAsync(rep.Id, p, W2, W2, 140); // chạy lại trong tuần: không dùng để đo
        await app.SellAsync(rep.Id, await app.OutletAsync(rep.Id), W2.AddDays(1), (p, 120));
        await app.Svc<SalesCubeService, int>(c => c.RebuildDaysAsync([W2.AddDays(1)]));

        await app.Svc<ForecastService, int>(f => f.MeasureAsync(W2));

        var row = await app.Db(db => db.ForecastAccuracies.SingleAsync(a => a.WeekStart == W2 && a.Scope == ForecastService.ScopeKey(ForecastService.RepKey(rep.Id), p)));
        Assert.Equal(16.67, row.Mape, 2);
        Assert.Equal(1, row.PointCount);
    }

    [Fact]
    public async Task BR168_mape_skips_zero_actual_weeks()
    {
        var rep = await app.NewRepAsync();
        var p = (await app.NewProductAsync()).Id;
        var week = W2.AddDays(14);
        await AddForecastAsync(rep.Id, p, week.AddDays(-7), week, 80);

        await app.Svc<ForecastService, int>(f => f.MeasureAsync(week));

        Assert.False(await app.Db(db => db.ForecastAccuracies.AnyAsync(a => a.Scope == ForecastService.RepKey(rep.Id))));
    }

    [Fact]
    public async Task BR168_mape_over_30_percent_marks_unreliable()
    {
        var scope = "r" + Guid.NewGuid().ToString("N");
        await AddAccuracyAsync(scope, 8, 35);
        var acc = await app.Svc<ForecastService, ForecastAccuracyView>(f => f.AccuracyAsync(scope, new DateOnly(2036, 1, 1)));
        Assert.True(acc.HasEnoughData);
        Assert.True(acc.IsUnreliable);
        Assert.Equal(35, acc.Mape8w);
    }

    [Fact]
    public async Task BR183_accuracy_hidden_with_fewer_than_4_measured_weeks()
    {
        var scope = "r" + Guid.NewGuid().ToString("N");
        await AddAccuracyAsync(scope, 3, 12);
        var acc = await app.Svc<ForecastService, ForecastAccuracyView>(f => f.AccuracyAsync(scope, new DateOnly(2036, 1, 1)));
        Assert.False(acc.HasEnoughData);
        Assert.False(acc.IsUnreliable);
    }

    [Fact]
    public async Task MI_forecast_run_is_idempotent_and_needs_4_weeks()
    {
        var rep = await app.NewRepAsync();
        var (p, few) = ((await app.NewProductAsync()).Id, (await app.NewProductAsync()).Id);
        var o = await app.OutletAsync(rep.Id);
        var run = new DateOnly(2035, 11, 26); // thứ Hai
        var days = new List<DateOnly>();
        for (var i = 1; i <= 10; i++) { var d = run.AddDays(-7 * i + 1); days.Add(d); await app.SellAsync(rep.Id, o, d, (p, 50 + i)); }
        for (var i = 1; i <= 2; i++) { var d = run.AddDays(-7 * i + 2); days.Add(d); await app.SellAsync(rep.Id, o, d, (few, 30)); }
        await app.Svc<SalesCubeService, int>(c => c.RebuildDaysAsync(days));

        await app.Svc<ForecastService, int>(f => f.RunAsync(run));
        await app.Svc<ForecastService, int>(f => f.RunAsync(run));

        var rows = await app.Db(db => db.Forecasts.Where(f => f.RepId == rep.Id).ToListAsync());
        Assert.Equal(8, rows.Count(f => f.ProductId == p));
        Assert.Equal(Enumerable.Range(1, 8), rows.Where(f => f.ProductId == p).OrderBy(f => f.Horizon).Select(f => f.Horizon));
        Assert.All(rows, f => Assert.Equal("Holt", f.Model));
        Assert.DoesNotContain(rows, f => f.ProductId == few); // 2 tuần: chưa đủ dữ liệu
    }
}
