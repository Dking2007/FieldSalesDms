using FieldSalesDms.Tests.M4;
using FieldSalesDms.Web.Domain;
using FieldSalesDms.Web.Jobs;
using FieldSalesDms.Web.Services;
using FieldSalesDms.Web.Services.Insights;

namespace FieldSalesDms.Tests.Insights;

/// <summary>Màn Thị trường, phần theo thời gian (M7b Task 10, BR-221, BR-183). Năm 2039, đồng hồ đóng băng ở 16/6/2039.</summary>
[Collection(nameof(AppCollection))]
public class MarketServiceTests(AppFixture app)
{
    private static readonly DateOnly Today = new(2039, 6, 16);

    /// <summary>Bán 10 bao mỗi thứ Hai và thứ Năm từ <paramref name="from"/> tới hết hôm qua; tính lại bảng tổng hợp qua job đêm.</summary>
    private async Task<(Guid Rep, int Product, int Total)> SellTwiceWeeklyAsync(DateOnly from)
    {
        var rep = await app.NewRepAsync();
        var p = (await app.NewProductAsync()).Id;
        var o = await app.OutletAsync(rep.Id);
        var total = 0;
        for (var d = from; d < Today; d = d.AddDays(1))
            if (d.DayOfWeek is DayOfWeek.Monday or DayOfWeek.Thursday) { await app.SellAsync(rep.Id, o, d, (p, 10)); total += 10; }
        await app.RunJobAsync<SalesCubeJob>(Today);
        return (rep.Id, p, total);
    }

    private Task<MarketView?> ViewAsync(Guid rep, MarketLevel level, DateOnly? date = null, MarketLevel? grain = null) =>
        app.Svc<MarketService, MarketView?>(m => m.GetAsync(UserScope.System, ForecastService.RepKey(rep), null, level, date, grain, false));

    [Fact]
    public async Task BR221_market_children_sum_to_parent_and_split_sold_from_projected()
    {
        using var _ = app.Clock.Freeze(Today.ToDateTime(new TimeOnly(3, 0), DateTimeKind.Utc));
        var (rep, _, total) = await SellTwiceWeeklyAsync(new DateOnly(2039, 1, 3));

        var year = (await ViewAsync(rep, MarketLevel.Year, Today))!;
        Assert.Equal(Today.AddDays(-1), year.SoldThrough);
        Assert.Equal(12, year.Buckets.Count);
        Assert.Equal(total, year.Buckets.Sum(b => b.Sold));
        Assert.Equal(total, year.Tiles.Single(t => t.Period == year.Period).Sold);
        Assert.True(year.ShortRangeReady);
        Assert.False(year.LongRangeReady); // chưa đủ 52 tuần: không dự kiến xa hơn 8 tuần (BR-183)
        Assert.True(year.Buckets[5].Projected > 0); // tháng 6 giữ nhịp từ đầu tháng
        Assert.Equal(0, year.Buckets[0].Projected);
        Assert.Equal(0, year.Buckets[10].Projected);

        var june = (await ViewAsync(rep, MarketLevel.Month, new DateOnly(2039, 6, 1), MarketLevel.Week))!;
        Assert.Equal(year.Buckets[5].Total, june.Buckets.Sum(b => b.Total), 6);
        Assert.Equal(new DateOnly(2039, 6, 1), june.Buckets[0].Period.From); // tuần cắt ở đầu tháng
        Assert.All(june.Buckets.Skip(1), b => Assert.Equal(DayOfWeek.Monday, b.Period.From.DayOfWeek));

        var week = (await ViewAsync(rep, MarketLevel.Week, new DateOnly(2039, 6, 6)))!;
        Assert.DoesNotContain(week.Buckets, b => b.Period.From.DayOfWeek == DayOfWeek.Sunday);
        Assert.Equal(june.Buckets.Single(b => b.Period.From == new DateOnly(2039, 6, 6)).Total, week.Buckets.Sum(b => b.Total), 6);
    }

    [Fact]
    public async Task BR183_no_projection_with_fewer_than_4_weeks()
    {
        using var _ = app.Clock.Freeze(Today.ToDateTime(new TimeOnly(3, 0), DateTimeKind.Utc));
        var (rep, _, total) = await SellTwiceWeeklyAsync(Today.AddDays(-15));

        var v = (await ViewAsync(rep, MarketLevel.Month, Today))!;
        Assert.False(v.ShortRangeReady);
        Assert.Equal(0, v.Buckets.Sum(b => b.Projected));
        Assert.Equal(total, v.Buckets.Sum(b => b.Sold));
    }

    [Fact]
    public async Task BR221_unknown_or_out_of_scope_area_returns_null()
    {
        Assert.Null(await app.Svc<MarketService, MarketView?>(m => m.GetAsync(UserScope.System, "r" + Guid.NewGuid().ToString("N"), null, MarketLevel.Year, null, null, false)));
    }

    [Fact]
    public void BR221_projection_band_widens_by_month_and_caps_at_20_percent()
    {
        var d = new DateOnly(2039, 6, 15);
        Assert.Equal(0, MarketService.MonthsAhead(d, new DateOnly(2039, 6, 30)));
        Assert.Equal(3, MarketService.MonthsAhead(d, new DateOnly(2039, 9, 1)));
        Assert.Equal(20, MarketService.MonthsAhead(d, new DateOnly(2041, 2, 1)));
        Assert.Equal(0.06, MarketService.BandPct(0), 6);
        Assert.Equal(0.09, MarketService.BandPct(3), 6);
        Assert.Equal(0.20, MarketService.BandPct(20), 6);

        // Sổ cũ theo tháng chia cho 24 ngày làm việc của tháng 2/2039, cộng lại đúng 100
        var spread = MarketService.SpreadMonth(new DateOnly(2039, 2, 1), 100).ToList();
        Assert.Equal((24, 100.0), (spread.Count, spread.Sum(x => x.Qty)));
        Assert.All(spread, x => Assert.InRange(x.Qty, 4, 5));
    }

    [Fact]
    public async Task BR221_long_range_projection_needs_52_weeks_and_uses_season()
    {
        using var _ = app.Clock.Freeze(Today.ToDateTime(new TimeOnly(3, 0), DateTimeKind.Utc));
        var (rep, _, _) = await SellTwiceWeeklyAsync(new DateOnly(2038, 3, 1));

        var year = (await ViewAsync(rep, MarketLevel.Year, Today))!;
        Assert.True(year.LongRangeReady);
        Assert.True(year.Buckets[10].Projected > 0); // tháng 11 xa hơn 8 tuần: mức gần nhất × mùa vụ
        Assert.True(year.Buckets[0].LastYear is null); // tháng 1/2039: năm trước chưa có số → không tính cùng kỳ
        Assert.Equal(year.Buckets[4].Sold, year.Buckets[4].LastYear!.Value, 0); // tháng 5: cùng nhịp năm trước
    }
}
