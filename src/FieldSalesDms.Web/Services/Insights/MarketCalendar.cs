namespace FieldSalesDms.Web.Services.Insights;

/// <summary>Cấp thời gian của màn Thị trường (BR-221): Nhiều năm → Năm → Quý → Tháng → Tuần → Ngày.</summary>
public enum MarketLevel { Years, Year, Quarter, Month, Week, Day }

/// <summary>Một kỳ (cả hai đầu tính). <see cref="Shown"/> là ngày cuối để hiện nhãn tuần (Thứ Bảy, Chủ nhật không bán).</summary>
public sealed record MarketPeriod(MarketLevel Level, DateOnly From, DateOnly To, string Label, string Short)
{
    public bool Contains(DateOnly d) => d >= From && d <= To;
    public int Days => To.DayNumber - From.DayNumber + 1;
}

/// <summary>
/// Lịch của màn Thị trường (BR-221), hàm thuần để bảng số, Excel và biểu đồ dùng chung:
/// kỳ chứa một ngày, chia kỳ thành kỳ con cộng lại <b>đúng bằng</b> kỳ cha (tuần bị cắt ở đầu và cuối tháng, quý, năm; tuần tính từ Thứ Hai;
/// Chủ nhật không có cột), cùng kỳ năm trước (cùng ngày dương lịch; riêng tuần và ngày lùi đúng 364 ngày để trùng thứ).
/// </summary>
public static class MarketCalendar
{
    private static readonly string[] DayNames = ["Chủ nhật", "Thứ Hai", "Thứ Ba", "Thứ Tư", "Thứ Năm", "Thứ Sáu", "Thứ Bảy"];

    /// <summary>Cấp con chọn được khi đang xem một cấp (kiểu Trải dài).</summary>
    public static IReadOnlyList<MarketLevel> Grains(MarketLevel level) => level switch
    {
        MarketLevel.Years => [MarketLevel.Year, MarketLevel.Quarter, MarketLevel.Month],
        MarketLevel.Year => [MarketLevel.Quarter, MarketLevel.Month, MarketLevel.Week],
        MarketLevel.Quarter => [MarketLevel.Month, MarketLevel.Week, MarketLevel.Day],
        MarketLevel.Month => [MarketLevel.Week, MarketLevel.Day],
        MarketLevel.Week => [MarketLevel.Day],
        _ => [],
    };

    /// <summary>Cấp con khi mới mở một cấp.</summary>
    public static MarketLevel DefaultGrain(MarketLevel level) => level switch
    {
        MarketLevel.Years or MarketLevel.Year => MarketLevel.Month,
        MarketLevel.Quarter => MarketLevel.Week,
        _ => MarketLevel.Day,
    };

    public static string Name(MarketLevel l) => l switch
    {
        MarketLevel.Years => "Nhiều năm", MarketLevel.Year => "Năm", MarketLevel.Quarter => "Quý", MarketLevel.Month => "Tháng", MarketLevel.Week => "Tuần", _ => "Ngày",
    };

    public static string Slug(MarketLevel l) => l switch
    {
        MarketLevel.Years => "nhieu-nam", MarketLevel.Year => "nam", MarketLevel.Quarter => "quy", MarketLevel.Month => "thang", MarketLevel.Week => "tuan", _ => "ngay",
    };

    public static MarketLevel? FromSlug(string? s) => s switch
    {
        "nhieu-nam" => MarketLevel.Years, "nam" => MarketLevel.Year, "quy" => MarketLevel.Quarter, "thang" => MarketLevel.Month, "tuan" => MarketLevel.Week, "ngay" => MarketLevel.Day, _ => null,
    };

    public static string DayName(DateOnly d) => DayNames[(int)d.DayOfWeek];

    private static string Dm(DateOnly d) => $"{d.Day}/{d.Month}";

    /// <summary>Kỳ cấp <paramref name="level"/> chứa ngày <paramref name="d"/>, cắt trong khoảng có số [start, end].</summary>
    public static MarketPeriod Of(MarketLevel level, DateOnly d, DateOnly start, DateOnly end)
    {
        d = d < start ? start : d > end ? end : d;
        switch (level)
        {
            case MarketLevel.Years:
                return new(level, start, end, start.Year == end.Year ? $"Năm {start.Year}" : $"{start.Year} đến {end.Year}", "");
            case MarketLevel.Year:
                return new(level, new DateOnly(d.Year, 1, 1), new DateOnly(d.Year, 12, 31), $"Năm {d.Year}", d.Year.ToString());
            case MarketLevel.Quarter:
            {
                var q = (d.Month - 1) / 3;
                var from = new DateOnly(d.Year, q * 3 + 1, 1);
                return new(level, from, from.AddMonths(3).AddDays(-1), $"Quý {q + 1}/{d.Year}", $"Quý {q + 1}");
            }
            case MarketLevel.Month:
            {
                var from = new DateOnly(d.Year, d.Month, 1);
                return new(level, from, from.AddMonths(1).AddDays(-1), $"Tháng {d.Month}/{d.Year}", $"T{d.Month}");
            }
            case MarketLevel.Week:
            {
                var mon = WeekMath.WeekStartOf(d);
                var sat = mon.AddDays(5);
                return new(level, mon, mon.AddDays(6), $"Tuần {Dm(mon)} đến {Dm(sat)}/{sat.Year}", Dm(mon));
            }
            default:
                return new(level, d, d, $"{DayName(d)} {Dm(d)}/{d.Year}", d.Day.ToString());
        }
    }

    /// <summary>
    /// Chia kỳ cha thành các kỳ con cấp <paramref name="grain"/>, phủ kín kỳ cha nên cộng lại đúng bằng kỳ cha:
    /// tuần bị cắt ở hai đầu; đoạn tuần chỉ còn một Chủ nhật thì gộp vào đoạn liền trước (hoặc liền sau nếu là đoạn đầu);
    /// cấp ngày bỏ Chủ nhật, trừ Chủ nhật có số (<paramref name="sundayHasData"/>) để tổng vẫn khớp.
    /// </summary>
    public static IReadOnlyList<MarketPeriod> Parts(MarketPeriod parent, MarketLevel grain, Func<DateOnly, bool>? sundayHasData = null)
    {
        var list = new List<MarketPeriod>();
        DateOnly? carry = null; // đầu đoạn Chủ nhật lẻ ở đầu kỳ, gộp vào đoạn sau
        for (var i = parent.From; i <= parent.To;)
        {
            var x = Of(grain, i, parent.From, parent.To);
            var (a, b) = (Max(x.From, parent.From), Min(x.To, parent.To));
            i = b.AddDays(1);
            var lonelySunday = a == b && a.DayOfWeek == DayOfWeek.Sunday;
            if (grain == MarketLevel.Day && a.DayOfWeek == DayOfWeek.Sunday && !(sundayHasData?.Invoke(a) ?? false)) continue;
            if (grain == MarketLevel.Week && lonelySunday)
            {
                if (list.Count > 0) list[^1] = list[^1] with { To = b };
                else carry = a;
                continue;
            }
            if (carry is { } c) { a = c; carry = null; }
            list.Add(grain == MarketLevel.Week && (a != x.From || b != x.To) ? CutWeek(a, b) : x with { From = a, To = b });
        }
        if (carry is { } last) list.Add(CutWeek(last, parent.To)); // kỳ chỉ có một Chủ nhật
        return list;
    }

    /// <summary>Đoạn tuần bị cắt: "Thứ Hai 29/12/2025" khi chỉ còn một ngày bán, "Từ 29/12 đến 31/12/2025" khi nhiều ngày.</summary>
    private static MarketPeriod CutWeek(DateOnly a, DateOnly b)
    {
        var shownEnd = b.DayOfWeek == DayOfWeek.Sunday && b > a ? b.AddDays(-1) : b;
        var label = a == shownEnd ? $"{DayName(a)} {Dm(a)}/{a.Year}" : $"Từ {Dm(a)} đến {Dm(shownEnd)}/{shownEnd.Year}";
        return new(MarketLevel.Week, a, b, label, Dm(a));
    }

    /// <summary>
    /// Khoảng cùng kỳ năm trước của [from, to] ở cấp đó (BR-221): năm, quý, tháng lấy cùng ngày dương lịch năm trước (29/2 thành 28/2);
    /// tuần, ngày lùi đúng 364 ngày. Null khi lùi ra ngoài <paramref name="start"/>.
    /// </summary>
    public static (DateOnly From, DateOnly To)? SameLastYear(MarketLevel level, DateOnly from, DateOnly to, DateOnly start)
    {
        var r = level is MarketLevel.Week or MarketLevel.Day ? (from.AddDays(-364), to.AddDays(-364)) : (Back(from), BackEnd(to));
        return r.Item1 < start ? null : r;
    }

    /// <summary>Cùng ngày năm trước; 29/2 thành 28/2.</summary>
    public static DateOnly Back(DateOnly d) => d.AddYears(-1);

    /// <summary>Ngày cuối cùng kỳ năm trước: cuối tháng thì vẫn là cuối tháng (28/2/2025 → 29/2/2024 cho trọn tháng 2 năm nhuận).</summary>
    public static DateOnly BackEnd(DateOnly d)
    {
        var b = d.AddYears(-1);
        var lastOfMonth = d.AddDays(1).Day == 1;
        return lastOfMonth ? new DateOnly(b.Year, b.Month, DateTime.DaysInMonth(b.Year, b.Month)) : b;
    }

    private static DateOnly Max(DateOnly a, DateOnly b) => a > b ? a : b;
    private static DateOnly Min(DateOnly a, DateOnly b) => a < b ? a : b;
}
