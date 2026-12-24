namespace FieldSalesDms.Web.Services;

/// <summary>Nút chọn nhanh khoảng ngày của Báo cáo tùy chọn (BR-192).</summary>
public enum QuickRange { ThisWeek, ThisMonth, ThisQuarter, ThisYear, SamePeriodLastYear }

/// <summary>Khoảng ngày nghiệp vụ: tuần từ Thứ Hai, các kỳ chạy đến hôm nay (BR-192).</summary>
public static class DateRanges
{
    public const string StartAfterEnd = "Ngày bắt đầu đang sau ngày kết thúc. Sửa lại để xem và xuất.";

    /// <summary>SamePeriodLastYear: khoảng (from, to) đang chọn lùi đúng 1 năm (29/02 thành 28/02); không truyền thì lấy tháng này.</summary>
    public static (DateOnly From, DateOnly To) Resolve(QuickRange r, DateOnly today, DateOnly? from = null, DateOnly? to = null) => r switch
    {
        QuickRange.ThisWeek => (WeekMath.WeekStartOf(today), today),
        QuickRange.ThisMonth => (new DateOnly(today.Year, today.Month, 1), today),
        QuickRange.ThisQuarter => (new DateOnly(today.Year, (today.Month - 1) / 3 * 3 + 1, 1), today),
        QuickRange.ThisYear => (new DateOnly(today.Year, 1, 1), today),
        _ => ((from ?? new DateOnly(today.Year, today.Month, 1)).AddYears(-1), (to ?? today).AddYears(-1)),
    };
}
