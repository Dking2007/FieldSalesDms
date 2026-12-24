using FieldSalesDms.Web.Domain;
using FieldSalesDms.Web.Services;
using Microsoft.Extensions.DependencyInjection;

namespace FieldSalesDms.Tests;

public class StockAlertRuleTests
{
    [Fact]
    public void BR27_low_when_on_hand_below_avg_times_low_days()
    {
        Assert.Equal(StockLevel.Low, StockAlerts.Classify(40, 10, 5, 45));
        Assert.Equal(StockLevel.Normal, StockAlerts.Classify(50, 10, 5, 45));
    }

    [Fact]
    public void BR27_high_when_on_hand_above_avg_times_over_days()
    {
        Assert.Equal(StockLevel.High, StockAlerts.Classify(451, 10, 5, 45));
        Assert.Equal(StockLevel.Normal, StockAlerts.Classify(450, 10, 5, 45));
    }

    [Fact]
    public void BR27_no_sales_means_no_alert()
    {
        Assert.Equal(StockLevel.NoSalesData, StockAlerts.Classify(500, 0, 5, 45));
        Assert.Equal(StockLevel.NoSalesData, StockAlerts.Classify(0, 0, 5, 45));
    }

    [Fact]
    public void BR211_suggest_rounds_up_to_tens_and_never_negative()
    {
        Assert.Equal(30, RestockAdvisor.Suggest(12.5m, 4, 30));
        Assert.Equal(0, RestockAdvisor.Suggest(12.5m, 4, 60));
        Assert.Equal(70, RestockAdvisor.Suggest(10m, 6, 0));
        Assert.Equal(0, RestockAdvisor.Suggest(0m, 6, 0));
    }

    [Fact]
    public void BR211_explains_restock_date_from_plan()
    {
        var plan = new RestockPlan(RestockBasis.WeeklyPlan, new DateOnly(2026, 12, 19), 4, new Dictionary<int, int>());
        Assert.Equal("Tính theo số bán trung bình của anh/chị, đủ đến lần nhận hàng sau (Thứ Bảy 19/12).", plan.Explanation);
    }

    [Fact]
    public void BR211_with_restock_date_counts_working_days()
    {
        Assert.Equal((RestockBasis.WeeklyPlan, 4), StockService.ResolveDaysToNext(new(2026, 12, 19), new(2026, 12, 15)));
        Assert.Equal((RestockBasis.WeeklyPlan, 1), StockService.ResolveDaysToNext(new(2026, 12, 21), new(2026, 12, 19)));
        Assert.Equal((RestockBasis.WeeklyPlan, 1), StockService.ResolveDaysToNext(new(2026, 12, 15), new(2026, 12, 15)));
    }
}

[Collection(nameof(AppCollection))]
public class StockAlertTests(AppFixture app)
{
    private static readonly DateTime Now = new(2026, 12, 15, 3, 0, 0, DateTimeKind.Utc);

    private async Task<T> Stock<T>(Func<StockService, Task<T>> act)
    {
        using var scope = app.Factory.Services.CreateScope();
        return await act(scope.ServiceProvider.GetRequiredService<StockService>());
    }

    private async Task<(AppUser Rep, Product ProdA)> RepWithProductA(int qty)
    {
        var rep = await app.NewRepAsync();
        var d = await app.NewDistributorAsync();
        var prodA = await app.NewProductAsync("Sản phẩm A");
        await using var scope = app.ScopeAs(rep.Id, AppRoles.Rep);
        var sp = scope.ServiceProvider;
        var r = await sp.GetRequiredService<StockService>().CreateReceiptAsync(await sp.GetRequiredService<ScopeService>().CurrentAsync(),
            new(Guid.NewGuid(), d, await app.MainWarehouseAsync(d), await app.NewPhotoAsync(rep.Id), null, null, [new(prodA.Id, qty)]));
        Assert.True(r.Ok, r.Error);
        return (rep, prodA);
    }

    [Fact]
    public async Task BR211_without_plan_falls_back_to_six_working_days()
    {
        Assert.Equal((RestockBasis.DefaultWeek, 6), StockService.ResolveDaysToNext(null, new(2026, 12, 15)));
        var rep = await app.NewRepAsync();
        using var _ = app.Clock.Freeze(Now);
        var plan = await Stock(s => s.SuggestRestockAsync(rep.Id));
        Assert.Equal(RestockBasis.NoSalesData, plan.Basis);
        Assert.Empty(plan.QtyByProduct);
        Assert.Equal("Chưa đủ số bán để gợi ý.", plan.Explanation);
    }

    [Fact]
    public async Task BR27_average_daily_sales_divides_by_working_days()
    {
        using var _ = app.Clock.Freeze(Now);
        var (rep, prodA) = await RepWithProductA(100);
        Assert.Equal(0m, await Stock(s => s.AverageDailySalesAsync(rep.Id, prodA.Id, 28, new(2026, 12, 15))));
    }

    [Fact]
    public async Task BR27_stock_status_lists_on_hand_without_guessing_when_no_sales()
    {
        using var _ = app.Clock.Freeze(Now);
        var (rep, prodA) = await RepWithProductA(100);
        var row = Assert.Single(await Stock(s => s.GetStockStatusAsync(rep.Id)));
        Assert.Equal((prodA.Id, "Sản phẩm A", 100, 0m, (int?)null, StockLevel.NoSalesData, 0), (row.ProductId, row.ProductName, row.OnHand, row.AvgDaily28, row.DaysCover, row.Level, row.SuggestQty));
    }
}
