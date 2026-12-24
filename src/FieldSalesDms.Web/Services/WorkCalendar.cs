namespace FieldSalesDms.Web.Services;

/// <summary>Ngày làm việc: thứ Hai tới thứ Bảy, Chủ nhật nghỉ (BR-01).</summary>
public static class WorkCalendar
{
    public static bool IsWorkingDay(DateOnly d) => d.DayOfWeek != DayOfWeek.Sunday;

    /// <summary>Số ngày làm việc trong khoảng (fromExclusive, toInclusive]. Khoảng rỗng hoặc ngược thì 0.</summary>
    public static int WorkingDaysBetween(DateOnly fromExclusive, DateOnly toInclusive)
    {
        var days = toInclusive.DayNumber - fromExclusive.DayNumber;
        if (days <= 0) return 0;
        var (weeks, rest) = (days / 7, days % 7);
        var count = weeks * 6;
        for (var i = 1; i <= rest; i++)
            if (IsWorkingDay(fromExclusive.AddDays(weeks * 7 + i))) count++;
        return count;
    }

    /// <summary>Các ngày làm việc từ from đến to, cả hai đầu (M6, BR-115).</summary>
    public static IEnumerable<DateOnly> Days(DateOnly from, DateOnly to)
    {
        for (var d = from; d <= to; d = d.AddDays(1))
            if (IsWorkingDay(d)) yield return d;
    }

    /// <summary>Số ngày làm việc từ from đến to, cả hai đầu. Khoảng ngược thì 0.</summary>
    public static int Count(DateOnly from, DateOnly to) => to < from ? 0 : WorkingDaysBetween(from.AddDays(-1), to);
}
