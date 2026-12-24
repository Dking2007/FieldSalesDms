using FieldSalesDms.Web.Services;

namespace FieldSalesDms.Tests.M6;

public class MiniChartTests
{
    [Theory]
    [InlineData(7.84, "up", "Tăng", "▲</span> 7,8%</i> so kỳ trước")]
    [InlineData(-7.3, "down", "Giảm", "▼</span> 7,3%</i> so kỳ trước")]
    public void Delta_shows_sign_word_and_colour(double pct, string css, string word, string text)
    {
        var html = MiniChart.Delta((decimal)pct, "kỳ trước").ToString()!;
        Assert.Contains($"class=\"dl {css}\"", html);
        Assert.Contains(word, html);
        Assert.Contains(text, html);
    }

    [Fact]
    public void Delta_says_equal_when_change_rounds_to_zero()
    {
        Assert.Equal("<em class=\"dl\">Bằng kỳ trước</em>", MiniChart.Delta(-0.04m, "kỳ trước").ToString());
        Assert.Equal("<em class=\"dl\">Không đổi</em>", MiniChart.Delta(0m).ToString());
    }

    [Fact]
    public void Delta_says_not_enough_numbers_when_missing() => Assert.Contains("Chưa đủ số để so sánh", MiniChart.Delta(null, "kỳ trước").ToString());

    [Theory]
    [InlineData(64.6, 64.6, 100)]
    [InlineData(28.6, 64.6, 44.3)] // từng vẽ thành 18 vì cắt trục
    [InlineData(1, 1000, 4)]
    [InlineData(0, 0, 4)]
    public void Bar_height_is_proportional_to_the_number(double value, double max, double expected) => Assert.Equal(expected, MiniChart.BarPct(value, max), 1);
}
