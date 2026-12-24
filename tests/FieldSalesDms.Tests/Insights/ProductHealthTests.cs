using FieldSalesDms.Web.Services.Insights;

namespace FieldSalesDms.Tests.Insights;

/// <summary>Đánh giá mặt hàng (BR-223). Hàm thuần, số tính tay.</summary>
public class ProductHealthTests
{
    private static readonly int[] Steady = [100, 100, 100, 100, 100, 100, 100, 100, 100, 100, 100, 100];

    private static ProductHealthRow Judge(int buyers, int again, int outlets = 100, int? sinceLaunch = null) =>
        ProductHealthService.Judge(1, "Sản phẩm A", 0, buyers, again, outlets, Steady, sinceLaunch, false, 20);

    [Theory]
    [InlineData(80, 60, ProductVerdict.Pillar)]
    [InlineData(40, 30, ProductVerdict.RoomToGrow)]
    [InlineData(80, 20, ProductVerdict.LowRepeat)]
    [InlineData(40, 10, ProductVerdict.Weak)]
    [InlineData(50, 25, ProductVerdict.Pillar)] // đúng vạch 50% tính là đạt
    public void BR223_verdict_comes_from_reach_and_repeat(int buyers, int again, ProductVerdict expected) => Assert.Equal(expected, Judge(buyers, again).Verdict);

    [Fact]
    public void BR223_no_verdict_for_new_products_or_under_min_outlets()
    {
        Assert.Equal(ProductVerdict.NotEnough, Judge(19, 19).Verdict);
        Assert.Equal(ProductVerdict.Trial, Judge(80, 60, sinceLaunch: 44).Verdict);
        Assert.Equal(ProductVerdict.Pillar, Judge(80, 60, sinceLaunch: 45).Verdict);
        var nobody = Judge(0, 0, outlets: 0);
        Assert.Equal((ProductVerdict.NotEnough, 0.0, null), (nobody.Verdict, nobody.Reach, nobody.Repeat));
    }

    [Fact]
    public void BR223_few_outlets_near_the_line_are_marked_borderline()
    {
        Assert.True(Judge(24, 13).Borderline);
        Assert.False(Judge(90, 80).Borderline);
        var (low, high) = ProductHealthService.Wilson(50, 100);
        Assert.InRange(low, 43, 44.5);
        Assert.InRange(high, 55.5, 57);
        Assert.Equal((0.0, 100.0), ProductHealthService.Wilson(0, 0));
    }

    [Fact]
    public void BR223_trend_ignores_one_big_order_and_random_swings()
    {
        Assert.Equal(TrendCall.Flat, ProductHealthService.TrendOf(Steady).Call);
        Assert.Equal(TrendCall.Flat, ProductHealthService.TrendOf([100, 104, 97, 101, 99, 103, 98, 102, 100, 96, 101, 900]).Call);
        var down = ProductHealthService.TrendOf([155, 150, 145, 140, 135, 130, 125, 120, 115, 110, 105, 100]);
        Assert.Equal(TrendCall.Down, down.Call);
        Assert.Equal(-3.9, down.WeeklyPct);
        Assert.Equal(TrendCall.Up, ProductHealthService.TrendOf([0, 0, 0, 0, 10, 20, 30, 40, 50, 60, 70, 80]).Call);
        Assert.Equal(TrendCall.Unknown, ProductHealthService.TrendOf([0, 0, 0, 0, 0, 0, 0, 10, 20, 30, 40, 50]).Call);
    }

    private static List<ShopFacts> Shops(Func<int, bool> buys) =>
        [.. Enumerable.Range(1, 200).Select(i => new ShopFacts(i, i % 2 == 0 ? "Grocery" : "Cafe", i % 4, buys(i) ? new HashSet<int> { 1, 9 } : new HashSet<int> { 1 }))];

    [Fact]
    public void BR223_prospects_rank_lookalikes_first_and_pass_their_own_check()
    {
        // Tạp hóa lấy mặt hàng 9 ở 80% số điểm, quán nước 20%
        var r = ProductHealthService.Rank(Shops(i => i / 2 % 5 < (i % 2 == 0 ? 4 : 1)), 9);
        Assert.True(r.Reliable);
        Assert.All(r.Chance.Keys, id => Assert.False(i9(id)));
        Assert.True(r.Chance.Where(x => x.Key % 2 == 0).Min(x => x.Value) > r.Chance.Where(x => x.Key % 2 == 1).Max(x => x.Value));
        static bool i9(int i) => i / 2 % 5 < (i % 2 == 0 ? 4 : 1);
    }

    [Fact]
    public void BR223_prospects_hidden_when_there_is_nothing_to_learn()
    {
        Assert.Null(ProductHealthService.Rank(Shops(i => i <= 19), 9).Accuracy);
        Assert.False(ProductHealthService.Rank(Shops(i => new Random(i * 7919).Next(2) == 0), 9).Reliable);
        Assert.Null(ProductHealthService.Rank([], 9).Accuracy);
    }
}
