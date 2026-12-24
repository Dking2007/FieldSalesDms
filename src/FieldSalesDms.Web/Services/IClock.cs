namespace FieldSalesDms.Web.Services;

/// <summary>Đồng hồ: lưu thời gian UTC; "ngày nghiệp vụ" tính theo giờ Việt Nam (Asia/Ho_Chi_Minh, UTC+7, không đổi giờ mùa hè).</summary>
public interface IClock
{
    DateTime UtcNow { get; }
    DateOnly BusinessDate(DateTime utc);
    DateTime ToLocal(DateTime utc);

    /// <summary>00:00 giờ Việt Nam của ngày nghiệp vụ, đổi ra UTC.</summary>
    DateTime StartOfDayUtc(DateOnly businessDate);

    /// <summary>Giờ Việt Nam (chuyên viên chọn khi nhập bù) đổi ra UTC.</summary>
    DateTime FromLocal(DateTime vnLocal);
}

public class SystemClock : IClock
{
    private static readonly TimeZoneInfo Vn = FindVn();

    public DateTime UtcNow => DateTime.UtcNow;

    public DateTime ToLocal(DateTime utc) => TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(utc, DateTimeKind.Utc), Vn);

    public DateOnly BusinessDate(DateTime utc) => DateOnly.FromDateTime(ToLocal(utc));

    public DateTime StartOfDayUtc(DateOnly businessDate) =>
        TimeZoneInfo.ConvertTimeToUtc(businessDate.ToDateTime(TimeOnly.MinValue, DateTimeKind.Unspecified), Vn);

    public DateTime FromLocal(DateTime vnLocal) =>
        DateTime.SpecifyKind(TimeZoneInfo.ConvertTimeToUtc(DateTime.SpecifyKind(vnLocal, DateTimeKind.Unspecified), Vn), DateTimeKind.Utc);

    private static TimeZoneInfo FindVn()
    {
        try { return TimeZoneInfo.FindSystemTimeZoneById("Asia/Ho_Chi_Minh"); }
        catch (TimeZoneNotFoundException) { return TimeZoneInfo.CreateCustomTimeZone("Asia/Ho_Chi_Minh", TimeSpan.FromHours(7), "Giờ Việt Nam", "Giờ Việt Nam"); }
    }
}
