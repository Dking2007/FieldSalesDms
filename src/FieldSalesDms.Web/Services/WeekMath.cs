using System.Globalization;
using System.Text.RegularExpressions;

namespace FieldSalesDms.Web.Services;

/// <summary>Tuần làm việc Thứ Hai – Thứ Bảy (BR-01); Chủ nhật thuộc tuần vừa qua.</summary>
public static partial class WeekMath
{
    private static readonly string[] Names = ["Chủ nhật", "Thứ Hai", "Thứ Ba", "Thứ Tư", "Thứ Năm", "Thứ Sáu", "Thứ Bảy"];
    private static readonly string[] Short = ["CN", "T2", "T3", "T4", "T5", "T6", "T7"];

    public static DateOnly WeekStartOf(DateOnly d) => d.AddDays(-(((int)d.DayOfWeek + 6) % 7));

    public static IReadOnlyList<DateOnly> WorkDays(DateOnly weekStart) => Enumerable.Range(0, 6).Select(weekStart.AddDays).ToList();

    /// <summary>Thứ Sáu, Thứ Bảy, Chủ nhật thì mở tuần sau để lập; còn lại tuần này.</summary>
    public static DateOnly DefaultPlanningWeek(DateOnly today) =>
        today.DayOfWeek is DayOfWeek.Friday or DayOfWeek.Saturday or DayOfWeek.Sunday ? WeekStartOf(today).AddDays(7) : WeekStartOf(today);

    public static int IsoWeek(DateOnly weekStart) => ISOWeek.GetWeekOfYear(weekStart.ToDateTime(TimeOnly.MinValue));

    /// <summary>
    /// Hạn trình (BR-13): Chủ nhật trước weekStart, giờ "HH:mm" ở cuối cấu hình PlanSubmitDeadline (ví dụ "Chủ nhật 23:59"), hết giây thứ 59 giờ Việt Nam.
    /// Đọc không được thì dùng 23:59.
    /// </summary>
    public static DateTime DeadlineUtc(DateOnly weekStart, string? setting, IClock clock)
    {
        var (h, m) = (23, 59);
        if (Hhmm().Match(setting ?? "") is { Success: true } x && int.Parse(x.Groups[1].Value) is var hh and < 24 && int.Parse(x.Groups[2].Value) is var mm and < 60)
            (h, m) = (hh, mm);
        return clock.StartOfDayUtc(weekStart.AddDays(-1)).AddHours(h).AddMinutes(m).AddSeconds(59).AddMilliseconds(999);
    }

    /// <summary>"Thứ Năm 24/12".</summary>
    public static string DayLabel(DateOnly d) => $"{Names[(int)d.DayOfWeek]} {d:dd/MM}";

    public static string DayName(DayOfWeek d) => Names[(int)d];

    /// <summary>"T5" cho thẻ ngày nhỏ.</summary>
    public static string ShortName(DateOnly d) => Short[(int)d.DayOfWeek];

    /// <summary>"21–26/12" hoặc "28/12–02/01".</summary>
    public static string RangeLabel(DateOnly weekStart)
    {
        var end = weekStart.AddDays(5);
        return end.Month == weekStart.Month ? $"{weekStart:dd}–{end:dd/MM}" : $"{weekStart:dd/MM}–{end:dd/MM}";
    }

    [GeneratedRegex(@"(\d{1,2}):(\d{2})\s*$")]
    private static partial Regex Hhmm();
}
