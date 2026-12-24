using FieldSalesDms.Web.Services.Insights;

namespace FieldSalesDms.Tests.Insights;

/// <summary>Mô hình dự báo viết tay (M7b Task 3, market-intelligence §2.2, BR-168). Hàm thuần, số tính tay.</summary>
public class ForecastModelTests
{
    private static readonly DateOnly Monday = new(2026, 1, 5);

    private static List<WeekValue> Series(params double[] v) => v.Select((x, i) => new WeekValue(Monday.AddDays(7 * i), x)).ToList();

    [Fact]
    public void MI_auto_picks_model_by_history_length()
    {
        Assert.Equal("MA4", ForecastModels.Auto(Series(Enumerable.Repeat(10.0, 5).ToArray()), 8).Model);
        Assert.Equal("Holt", ForecastModels.Auto(Series(Enumerable.Range(0, 20).Select(i => 100.0 + i).ToArray()), 8).Model);
        Assert.Equal("HoltWintersTet", ForecastModels.Auto(Series(Enumerable.Range(0, 104).Select(i => 100.0 + i % 7).ToArray()), 8).Model);
    }

    [Fact]
    public void MI_ma4_is_mean_of_last_4()
    {
        var r = ForecastModels.MovingAverage4(Series(10, 20, 30, 40), 8);
        Assert.Equal(8, r.Points.Count);
        Assert.All(r.Points, p => Assert.Equal(25, p.Predicted, 6));
        Assert.Equal(Monday.AddDays(28), r.Points[0].WeekStart);
    }

    [Fact]
    public void MI_holt_follows_linear_trend()
    {
        var r = ForecastModels.Holt(Series(Enumerable.Range(0, 20).Select(i => 100.0 + 10 * i).ToArray()), 8);
        Assert.InRange(r.Points[0].Predicted, 300 * 0.97, 300 * 1.03);
    }

    [Fact]
    public void MI_holt_winters_puts_tet_peak_in_correct_week_2027()
    {
        // Nền 1.000 bao/tuần, mùa vụ dương lịch ±5%, tuần trước Tết ×2,3, tuần Tết ×0,6; dự báo 8 tuần từ 28/12/2026
        var start = new DateOnly(2024, 1, 1);
        var h = new List<WeekValue>();
        for (var w = start; w <= new DateOnly(2026, 12, 21); w = w.AddDays(7))
        {
            var i = (w.DayNumber - start.DayNumber) / 7;
            var v = 1000 * (1 + 0.05 * Math.Sin(2 * Math.PI * i / 52));
            v *= LunarCalendar.TetWeekOffset(w) switch { -1 => 2.3, 0 => 0.6, _ => 1.0 };
            h.Add(new(w, v));
        }
        var r = ForecastModels.HoltWintersTet(h, 8);
        Assert.Equal("HoltWintersTet", r.Model);
        Assert.Equal(new DateOnly(2026, 12, 28), r.Points[0].WeekStart);
        var peak = r.Points.MaxBy(p => p.Predicted)!;
        Assert.Equal(new DateOnly(2027, 1, 25), peak.WeekStart);
        Assert.InRange(peak.Predicted, 2000, 2600);
        Assert.True(r.Points.Single(p => p.WeekStart == new DateOnly(2027, 2, 1)).Predicted < 1000);
    }

    [Fact]
    public void MI_holt_winters_survives_tet_weeks_without_any_sale()
    {
        var start = new DateOnly(2024, 1, 1);
        var h = Enumerable.Range(0, 155).Select(i => start.AddDays(7 * i)).Select(w => new WeekValue(w, LunarCalendar.TetWeekOffset(w) == 0 ? 0 : 1000)).ToList();
        var r = ForecastModels.HoltWintersTet(h, 8);
        Assert.Equal(8, r.Points.Count);
        Assert.All(r.Points.Where(p => LunarCalendar.TetWeekOffset(p.WeekStart) != 0), p => Assert.InRange(p.Predicted, 900, 1100));
        Assert.InRange(r.Points.Single(p => LunarCalendar.TetWeekOffset(p.WeekStart) == 0).Predicted, 0, 100);
    }

    [Fact]
    public void MI_interval_is_1_28_sigma_and_never_negative()
    {
        var r = ForecastModels.Holt(Series(5, 0, 9, 1, 8, 0, 7, 2, 6, 0), 8);
        Assert.True(r.ResidualSigma > 0);
        Assert.All(r.Points, p =>
        {
            Assert.Equal(1.28 * r.ResidualSigma, p.High80 - p.Predicted, 6);
            Assert.True(p.Low80 >= 0);
            Assert.True(p.Predicted >= 0);
        });
    }
}
