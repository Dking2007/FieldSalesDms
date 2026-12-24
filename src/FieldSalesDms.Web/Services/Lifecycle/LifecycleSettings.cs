namespace FieldSalesDms.Web.Services.Lifecycle;

/// <summary>
/// Tham số vòng đời điểm bán, nạp từ cấu hình (khóa trong DefaultSettings) bằng OutletLifecycleService.LoadSettingsAsync.
/// VisitFrequencyByTier: số ngày giữa hai lần ghé theo thứ tự Kim cương, Vàng, Bạc, Đồng, Tiềm năng (lifecycle.md §1.2).
/// TierThresholds: ngưỡng doanh thu 90 ngày Đồng, Bạc, Vàng, Kim cương; null = chưa đặt (mọi điểm chưa có hạng, BR-183).
/// Không có sức tải tuần của chuyên viên: đã bỏ theo BR-135, BR-220.
/// </summary>
public sealed record LifecycleSettings(int OnboardingDays, int ProspectMaxVisits, int AtRiskMinDays, int AtRiskMaxDays,
    int DormantOutletDays, int LostOutletDays, int DefaultOrderCycleDays, decimal HabitEwmaAlpha,
    int NewOutletDays, int StaleOutletDays, IReadOnlyList<int> VisitFrequencyByTier,
    IReadOnlyList<decimal>? TierThresholds, int NewProductDays)
{
    /// <summary>Giá trị mặc định như DefaultSettings (dùng khi đọc cấu hình lỗi và trong test thuần).</summary>
    public static readonly LifecycleSettings Default = new(90, 3, 21, 45, 60, 180, 14, 0.4m, 30, 30, [7, 7, 14, 14, 30], null, 90);
}
