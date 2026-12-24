using FieldSalesDms.Web.Domain;
using FieldSalesDms.Web.Services;

namespace FieldSalesDms.Tests.M6;

/// <summary>Công thức chấm KPI với bộ điểm tính tay của bản kế hoạch (BR-112, 113, 115).</summary>
public class KpiFormulaTests
{
    /// <summary>12 điểm của KpiScenario trong bản kế hoạch (K03 = 75, K11 = 100), trọng số mặc định.</summary>
    public static readonly (string Code, KpiGroup Group, decimal? Score, int Weight)[] Plan =
    [
        ("K01", KpiGroup.Result, 120.00m, 25), ("K02", KpiGroup.Result, 107.14m, 15), ("K03", KpiGroup.Result, 75.00m, 10),
        ("K04", KpiGroup.Activity, 13.33m, 8), ("K05", KpiGroup.Activity, 100.00m, 8), ("K06", KpiGroup.Activity, 104.17m, 7), ("K07", KpiGroup.Activity, 40.00m, 7),
        ("K08", KpiGroup.Discipline, 92.59m, 6), ("K09", KpiGroup.Discipline, 83.33m, 4), ("K10", KpiGroup.Discipline, 94.44m, 4),
        ("K11", KpiGroup.Discipline, 100.00m, 3), ("K12", KpiGroup.Discipline, 100.38m, 3),
    ];

    [Fact]
    public void BR112_score_is_capped_at_120()
    {
        Assert.Equal(120.00m, KpiFormulas.Score(7_500_000, 5_600_000));
        Assert.Equal(107.14m, KpiFormulas.Score(300, 280));
        Assert.Equal(13.33m, KpiFormulas.Score(2, 15));
        Assert.Equal(100.38m, KpiFormulas.Score(99.375m, 99));
    }

    [Fact]
    public void BR112_score_null_when_target_zero_or_missing()
    {
        Assert.Null(KpiFormulas.Score(10, 0));
        Assert.Null(KpiFormulas.Score(10, null));
        Assert.Null(KpiFormulas.Score(null, 10));
        Assert.Equal(0m, KpiFormulas.Score(0, 10));
    }

    [Fact]
    public void BR112_total_weighted_over_active_kpis_with_score() =>
        Assert.Equal(91.41m, KpiFormulas.Total(Plan.Select(p => (p.Score, p.Weight, true))));

    [Fact]
    public void BR115_total_excludes_k12_until_settlement_approved() =>
        Assert.Equal(91.13m, KpiFormulas.Total(Plan.Select(p => (p.Code == "K12" ? null : p.Score, p.Weight, true))));

    [Fact]
    public void BR111_inactive_kpi_left_out_of_total() =>
        Assert.Equal(KpiFormulas.Total(Plan.Where(p => p.Code != "K07").Select(p => (p.Score, p.Weight, true))),
            KpiFormulas.Total(Plan.Select(p => (p.Score, p.Weight, p.Code != "K07"))));

    [Fact]
    public void BR112_total_null_when_nothing_scored() => Assert.Null(KpiFormulas.Total([(null, 25, true), (90m, 10, false)]));

    [Theory]
    [InlineData("90.00", "A")]
    [InlineData("89.99", "B")]
    [InlineData("75", "B")]
    [InlineData("74.99", "C")]
    [InlineData("60", "C")]
    [InlineData("59.99", "D")]
    [InlineData("89.995", "A")]
    public void BR113_grade_thresholds_90_75_60(string total, string grade) =>
        Assert.Equal(grade, KpiFormulas.Grade(decimal.Parse(total, System.Globalization.CultureInfo.InvariantCulture), [90, 75, 60]));

    [Fact]
    public void BR111_K12_stock_accuracy()
    {
        Assert.Equal(99.375m, KpiFormulas.StockAccuracy([(500, 495), (300, 300)]));
        Assert.Equal(100m, KpiFormulas.StockAccuracy([(0, 0)]));
        Assert.Equal(0m, KpiFormulas.StockAccuracy([(0, 3)]));
    }

    [Fact]
    public void BR111_group_scores_for_radar()
    {
        var g = KpiFormulas.GroupScores(Plan.Select(p => (p.Group, p.Score, p.Weight, true)));
        Assert.Equal(107.14m, g[KpiGroup.Result]);
        Assert.Equal(63.86m, g[KpiGroup.Activity]);
        Assert.Equal(93.39m, g[KpiGroup.Discipline]);
    }
}
