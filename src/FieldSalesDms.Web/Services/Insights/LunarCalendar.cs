namespace FieldSalesDms.Web.Services.Insights;

/// <summary>
/// Tết Nguyên Đán (mùng 1 tháng Giêng âm lịch Việt Nam) 2020–2040, viết cứng (câu hỏi mở 8 của M7b). Đối chiếu với lịch âm Việt Nam chính thức;
/// trong khoảng này trùng với lịch âm Trung Quốc (test so với <see cref="System.Globalization.ChineseLunisolarCalendar"/>), ngoài khoảng thì có năm khác nhau nên không suy ra.
/// Dùng cho mùa vụ quanh Tết của dự báo (market-intelligence §2.2) và mốc Tết trên biểu đồ (BR-218, BR-221).
/// </summary>
public static class LunarCalendar
{
    public const int MinOffset = -6, MaxOffset = 3;

    private static readonly DateOnly[] Table =
    [
        new(2020, 1, 25), new(2021, 2, 12), new(2022, 2, 1), new(2023, 1, 22), new(2024, 2, 10), new(2025, 1, 29), new(2026, 2, 17),
        new(2027, 2, 6), new(2028, 1, 26), new(2029, 2, 13), new(2030, 2, 3), new(2031, 1, 23), new(2032, 2, 11), new(2033, 1, 31),
        new(2034, 2, 19), new(2035, 2, 8), new(2036, 1, 28), new(2037, 2, 15), new(2038, 2, 4), new(2039, 1, 24), new(2040, 2, 12),
    ];

    public static int FirstYear => Table[0].Year;
    public static int LastYear => Table[^1].Year;

    /// <summary>Mọi ngày Tết trong bảng, tăng dần.</summary>
    public static IReadOnlyList<DateOnly> All => Table;

    public static bool Has(int year) => year >= FirstYear && year <= LastYear;

    public static DateOnly TetDate(int year) =>
        Has(year) ? Table[year - FirstYear] : throw new ArgumentOutOfRangeException(nameof(year), year, $"Chưa có ngày Tết của năm {year} (bảng {FirstYear}–{LastYear}).");

    /// <summary>Thứ Hai của tuần chứa Tết năm đó.</summary>
    public static DateOnly TetWeek(int year) => WeekMath.WeekStartOf(TetDate(year));

    /// <summary>
    /// Số tuần từ tuần chứa Tết gần nhất (âm: trước Tết) tới tuần bắt đầu <paramref name="weekStart"/>, không giới hạn khoảng.
    /// Null khi không có Tết nào trong bảng ở năm đó hay năm sau.
    /// </summary>
    public static int? RawWeekOffset(DateOnly weekStart)
    {
        var w = WeekMath.WeekStartOf(weekStart);
        int? best = null;
        foreach (var y in new[] { w.Year - 1, w.Year, w.Year + 1 })
        {
            if (!Has(y)) continue;
            var o = (w.DayNumber - TetWeek(y).DayNumber) / 7;
            if (best is null || Math.Abs(o) < Math.Abs(best.Value)) best = o;
        }
        return best;
    }

    /// <summary>Độ lệch tuần so với Tết khi nằm trong cửa sổ Tết [−6, +3]; ngoài cửa sổ trả null.</summary>
    public static int? TetWeekOffset(DateOnly weekStart) =>
        RawWeekOffset(weekStart) is int o && o >= MinOffset && o <= MaxOffset ? o : null;

    /// <summary>
    /// Tuần cùng kỳ năm trước để so mùa vụ: trong cửa sổ Tết lấy tuần có cùng độ lệch so với Tết năm trước, ngoài cửa sổ lùi đúng 364 ngày (trùng thứ).
    /// </summary>
    public static DateOnly AlignedLastYearWeek(DateOnly weekStart)
    {
        var w = WeekMath.WeekStartOf(weekStart);
        if (TetWeekOffset(w) is int o)
        {
            var tetYear = TetYearOf(w, o);
            if (Has(tetYear - 1)) return TetWeek(tetYear - 1).AddDays(7 * o);
        }
        return w.AddDays(-364);
    }

    private static int TetYearOf(DateOnly w, int offset)
    {
        var tetWeek = w.AddDays(-7 * offset);
        return Has(tetWeek.Year) && TetWeek(tetWeek.Year) == tetWeek ? tetWeek.Year : tetWeek.Year + 1;
    }
}
