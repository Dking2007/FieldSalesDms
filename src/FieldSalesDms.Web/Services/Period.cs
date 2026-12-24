using System.Globalization;

namespace FieldSalesDms.Web.Services;

public enum PeriodKind { Day, Week, Month, Quarter, Year }

/// <summary>
/// Kỳ xem số liệu trên các trang văn phòng (navigation.md mục 1.2): đọc từ query <c>ky</c> (ngay, tuan, thang, quy, nam) và <c>ngay</c> (yyyy-MM-dd).
/// Tuần bắt đầu thứ Hai (ISO). Hàm thuần, không đọc đồng hồ: trang truyền "hôm nay" theo giờ Việt Nam.
/// </summary>
public sealed record Period(PeriodKind Kind, DateOnly From, DateOnly To)
{
    private static readonly (PeriodKind Kind, string Slug, string Title)[] Kinds =
    [
        (PeriodKind.Day, "ngay", "Hôm nay"), (PeriodKind.Week, "tuan", "Tuần"), (PeriodKind.Month, "thang", "Tháng"),
        (PeriodKind.Quarter, "quy", "Quý"), (PeriodKind.Year, "nam", "Năm"),
    ];

    public static IReadOnlyList<(PeriodKind Kind, string Slug, string Title)> Choices => Kinds;

    public static string Slug(PeriodKind kind) => Kinds.First(k => k.Kind == kind).Slug;

    /// <summary>Thiếu hoặc sai tham số thì là tháng chứa hôm nay.</summary>
    public static Period Parse(string? ky, string? ngay, DateOnly today)
    {
        var kind = Kinds.FirstOrDefault(k => k.Slug == ky?.Trim().ToLowerInvariant()) is { Slug: not null } hit ? hit.Kind : PeriodKind.Month;
        var anchor = DateOnly.TryParseExact(ngay?.Trim(), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var d) ? d : today;
        return Of(kind, anchor);
    }

    /// <summary>Kỳ loại kind chứa ngày anchor.</summary>
    public static Period Of(PeriodKind kind, DateOnly anchor)
    {
        switch (kind)
        {
            case PeriodKind.Day: return new(kind, anchor, anchor);
            case PeriodKind.Week:
                var monday = anchor.AddDays(-(((int)anchor.DayOfWeek + 6) % 7));
                return new(kind, monday, monday.AddDays(6));
            case PeriodKind.Quarter:
                var q = new DateOnly(anchor.Year, (anchor.Month - 1) / 3 * 3 + 1, 1);
                return new(kind, q, q.AddMonths(3).AddDays(-1));
            case PeriodKind.Year: return new(kind, new(anchor.Year, 1, 1), new(anchor.Year, 12, 31));
            default:
                var m = new DateOnly(anchor.Year, anchor.Month, 1);
                return new(PeriodKind.Month, m, m.AddMonths(1).AddDays(-1));
        }
    }

    public Period Previous() => Of(Kind, From.AddDays(-1));

    public Period Next() => Of(Kind, To.AddDays(1));

    /// <summary>Cùng kỳ năm trước. Tuần lấy tuần ISO cùng số của năm trước (năm trước không có tuần 53 thì tuần 52).</summary>
    public Period SameLastYear()
    {
        if (Kind != PeriodKind.Week) return Of(Kind, From.AddYears(-1));
        var (year, week) = (ISOWeek.GetYear(From.ToDateTime(TimeOnly.MinValue)), ISOWeek.GetWeekOfYear(From.ToDateTime(TimeOnly.MinValue)));
        var w = Math.Min(week, ISOWeek.GetWeeksInYear(year - 1));
        return Of(PeriodKind.Week, DateOnly.FromDateTime(ISOWeek.ToDateTime(year - 1, w, DayOfWeek.Monday)));
    }

    /// <summary>Cắt ngày cuối về asOf (kỳ đang chạy dở). asOf trước ngày đầu thì giữ một ngày đầu.</summary>
    public Period ToDate(DateOnly asOf) => asOf >= To ? this : this with { To = asOf < From ? From : asOf };

    public bool Contains(DateOnly d) => d >= From && d <= To;

    public string Label => Kind switch
    {
        PeriodKind.Day => $"Ngày {From:dd/MM/yyyy}",
        PeriodKind.Week => $"Tuần {ISOWeek.GetWeekOfYear(From.ToDateTime(TimeOnly.MinValue))}/{ISOWeek.GetYear(From.ToDateTime(TimeOnly.MinValue))}",
        PeriodKind.Quarter => $"Quý {(From.Month - 1) / 3 + 1}/{From.Year}",
        PeriodKind.Year => $"Năm {From.Year}",
        _ => $"Tháng {From.Month}/{From.Year}",
    };

    /// <summary>Tham số query của kỳ này, ví dụ <c>ky=thang&amp;ngay=2026-11-01</c>.</summary>
    public string Query => $"ky={Slug(Kind)}&ngay={From:yyyy-MM-dd}";
}
