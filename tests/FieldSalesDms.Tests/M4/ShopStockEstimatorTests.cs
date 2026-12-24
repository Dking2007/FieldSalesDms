using FieldSalesDms.Web.Services;

namespace FieldSalesDms.Tests.M4;

public class ShopStockEstimatorTests
{
    [Fact]
    public void BR212_estimate_left_after_seven_of_fourteen_days()
    {
        var e = ShopStockEstimator.Estimate(50, 14, 7);
        Assert.Equal((25, false, false, 14), (e.LeftApprox, e.LikelyOut, e.AskWhy, e.CycleDays));
    }

    [Fact]
    public void BR212_overdue_twice_cycle_asks_why()
    {
        var e = ShopStockEstimator.Estimate(50, 14, 30);
        Assert.Null(e.LeftApprox);
        Assert.True(e.AskWhy);
        Assert.False(e.LikelyOut);
    }

    [Fact]
    public void BR212_past_cycle_likely_out()
    {
        var e = ShopStockEstimator.Estimate(50, 14, 20);
        Assert.Null(e.LeftApprox);
        Assert.True(e.LikelyOut);
        Assert.False(e.AskWhy);
    }
}
