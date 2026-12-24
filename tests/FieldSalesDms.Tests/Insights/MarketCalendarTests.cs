using System.Globalization;
using FieldSalesDms.Web.Services.Insights;

namespace FieldSalesDms.Tests.Insights;

/// <summary>Lịch Tết và lịch kỳ của màn Thị trường (M7b Task 2, BR-221, BR-183). Hàm thuần, không cần CSDL.</summary>
public class MarketCalendarTests
{
    private static DateOnly D(int y, int m, int d) => new(y, m, d);
    private static readonly DateOnly Start = D(2023, 1, 1), End = D(2027, 12, 31);

    [Fact]
    public void MI_tet_dates_table()
    {
        Assert.Equal(D(2027, 2, 6), LunarCalendar.TetDate(2027));
        Assert.Equal(D(2024, 2, 10), LunarCalendar.TetDate(2024));
        Assert.Equal(D(2026, 2, 17), LunarCalendar.TetDate(2026));
        Assert.Equal(-1, LunarCalendar.TetWeekOffset(D(2027, 1, 25)));
        Assert.Equal(0, LunarCalendar.TetWeekOffset(D(2027, 2, 1)));
        Assert.Equal(-5, LunarCalendar.TetWeekOffset(D(2026, 12, 28)));
        Assert.Null(LunarCalendar.TetWeekOffset(D(2026, 12, 14))); // 7 tuần trước Tết: ngoài cửa sổ [−6, +3]
        Assert.Null(LunarCalendar.TetWeekOffset(D(2026, 7, 6)));
        Assert.Throws<ArgumentOutOfRangeException>(() => LunarCalendar.TetDate(2041));
    }

    [Fact]
    public void MI_tet_table_matches_lunisolar_calendar_2020_2040()
    {
        var cal = new ChineseLunisolarCalendar();
        for (var y = 2020; y <= 2040; y++)
            Assert.Equal(DateOnly.FromDateTime(cal.ToDateTime(y, 1, 1, 0, 0, 0, 0)), LunarCalendar.TetDate(y));
    }

    [Fact]
    public void MI_yoy_around_tet_aligns_by_lunar_offset()
    {
        // Tết 17/02/2026, tuần 09/02 lệch −1; Tết 29/01/2025 → tuần lệch −1 là 20/01/2025, không phải 10/02/2025
        Assert.Equal(D(2025, 1, 20), LunarCalendar.AlignedLastYearWeek(D(2026, 2, 9)));
        // Ngoài cửa sổ Tết thì lùi đúng 364 ngày
        Assert.Equal(D(2025, 7, 7), LunarCalendar.AlignedLastYearWeek(D(2026, 7, 6)));
    }

    [Fact]
    public void BR221_weeks_start_monday_and_are_cut_at_month_edges()
    {
        var dec = MarketCalendar.Of(MarketLevel.Month, D(2025, 12, 10), Start, End);
        var weeks = MarketCalendar.Parts(dec, MarketLevel.Week);
        Assert.Equal(D(2025, 12, 1), weeks[0].From); // 1/12/2025 là Thứ Hai
        Assert.All(weeks.Skip(1), w => Assert.Equal(DayOfWeek.Monday, w.From.DayOfWeek));
        var last = weeks[^1];
        Assert.Equal((D(2025, 12, 29), D(2025, 12, 31)), (last.From, last.To));
        Assert.Equal("Từ 29/12 đến 31/12/2025", last.Label);
    }

    [Fact]
    public void BR221_no_sunday_columns_and_lonely_sunday_merged()
    {
        // Tháng 3/2026 bắt đầu bằng Chủ nhật 1/3: đoạn tuần chỉ có Chủ nhật gộp vào tuần sau
        var mar = MarketCalendar.Of(MarketLevel.Month, D(2026, 3, 15), Start, End);
        var weeks = MarketCalendar.Parts(mar, MarketLevel.Week);
        Assert.Equal((D(2026, 3, 1), D(2026, 3, 8)), (weeks[0].From, weeks[0].To));
        var days = MarketCalendar.Parts(mar, MarketLevel.Day);
        Assert.DoesNotContain(days, d => d.From.DayOfWeek == DayOfWeek.Sunday);
        Assert.Equal(31 - 5, days.Count); // tháng 3/2026 có 5 Chủ nhật
        // Chủ nhật có số thì vẫn có cột để tổng khớp
        var withSunday = MarketCalendar.Parts(mar, MarketLevel.Day, d => d == D(2026, 3, 8));
        Assert.Contains(withSunday, d => d.From == D(2026, 3, 8));
    }

    [Fact]
    public void BR221_children_sum_to_parent_at_every_level()
    {
        var rnd = new Random(7);
        var value = new Dictionary<DateOnly, int>();
        for (var d = Start; d <= End; d = d.AddDays(1))
            value[d] = d.DayOfWeek == DayOfWeek.Sunday ? (rnd.Next(20) == 0 ? rnd.Next(1, 9) : 0) : rnd.Next(0, 500);
        int Sum(MarketPeriod p) { var s = 0; for (var d = p.From; d <= p.To; d = d.AddDays(1)) s += value[d]; return s; }
        bool HasData(DateOnly d) => value[d] != 0;

        void Check(MarketPeriod parent)
        {
            foreach (var g in MarketCalendar.Grains(parent.Level))
            {
                var parts = MarketCalendar.Parts(parent, g, HasData);
                Assert.Equal(Sum(parent), parts.Sum(Sum));
                for (var i = 1; i < parts.Count; i++) Assert.True(parts[i].From > parts[i - 1].To, $"{parent.Label} {g}: kỳ con chồng nhau");
                if (parent.Level is MarketLevel.Years or MarketLevel.Year or MarketLevel.Quarter || g != MarketLevel.Day)
                    foreach (var p in parts.Where(p => p.Level != MarketLevel.Day && p.Level != MarketLevel.Week)) Check(p);
            }
        }
        var all = MarketCalendar.Of(MarketLevel.Years, Start, Start, End);
        Check(all);
        // Đi sâu từng tuần của một quý xuống ngày
        foreach (var w in MarketCalendar.Parts(MarketCalendar.Of(MarketLevel.Quarter, D(2024, 2, 10), Start, End), MarketLevel.Week, HasData))
            Assert.Equal(Sum(w), MarketCalendar.Parts(w with { Level = MarketLevel.Week }, MarketLevel.Day, HasData).Sum(Sum));
    }

    [Fact]
    public void BR221_same_period_last_year_handles_leap_year()
    {
        // Tháng 2/2025 so với tháng 2/2024 trọn 29 ngày
        Assert.Equal((D(2024, 2, 1), D(2024, 2, 29)), MarketCalendar.SameLastYear(MarketLevel.Month, D(2025, 2, 1), D(2025, 2, 28), Start));
        // Tháng 2/2024 so với tháng 2/2023 (28 ngày)
        Assert.Equal((D(2023, 2, 1), D(2023, 2, 28)), MarketCalendar.SameLastYear(MarketLevel.Month, D(2024, 2, 1), D(2024, 2, 29), Start));
        // Đến cùng ngày: 1/1 → 14/12/2026 so với 1/1 → 14/12/2025
        Assert.Equal((D(2025, 1, 1), D(2025, 12, 14)), MarketCalendar.SameLastYear(MarketLevel.Year, D(2026, 1, 1), D(2026, 12, 14), Start));
        // Tuần và ngày lùi 364 ngày để trùng thứ
        Assert.Equal((D(2025, 12, 15), D(2025, 12, 21)), MarketCalendar.SameLastYear(MarketLevel.Week, D(2026, 12, 14), D(2026, 12, 20), Start));
        // Trước khi có số thì không có cùng kỳ
        Assert.Null(MarketCalendar.SameLastYear(MarketLevel.Year, D(2023, 1, 1), D(2023, 12, 31), Start));
    }
}
