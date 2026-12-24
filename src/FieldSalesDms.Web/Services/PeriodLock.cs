namespace FieldSalesDms.Web.Services;

/// <summary>Khóa sổ theo tháng (BR-75). Bản thật là MonthClosePeriodLock (M7), đọc bảng MonthClose.</summary>
public interface IPeriodLock
{
    /// <summary>True khi tháng chứa date đã chốt sổ: không ai sửa chứng từ của tháng đó nữa.</summary>
    Task<bool> IsMonthClosedAsync(DateOnly date);
}
