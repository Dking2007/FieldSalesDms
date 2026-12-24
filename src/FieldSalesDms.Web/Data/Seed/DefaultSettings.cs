namespace FieldSalesDms.Web.Data.Seed;

/// <summary>Kiểu giá trị của một mục cấu hình, để màn A13 kiểm và hiện đúng (SettingRules).</summary>
public enum SettingKind { Text, Int, Decimal, Bool, IntList, TimeRange, WeekdayRange }

/// <summary>Thứ tự bắt buộc của danh sách số.</summary>
public enum ListOrder { None, Ascending, Descending }

/// <summary>
/// Giá trị mặc định, chép từ docs/business-rules.md mục "Cấu hình". Đổi mặc định thì sửa cả hai nơi
/// (test A13_config_table_in_business_rules_matches_default_settings kiểm tập khóa).
/// Nhóm, kiểu, đơn vị, giới hạn nằm ở code, không lưu trong bảng Setting.
/// </summary>
public static class DefaultSettings
{
    public const string Visit = "Phiếu đơn và ảnh", Lifecycle = "Vòng đời điểm bán", Stock = "Hàng và đối chiếu", Rep = "Chuyên viên và kế hoạch",
        Map = "Bản đồ và trực tiếp", Distributor = "Nhà phân phối", Report = "Báo cáo", Security = "Bảo mật và dữ liệu", Kpi = "KPI";

    /// <summary>Thứ tự nhóm trên màn hình.</summary>
    public static readonly IReadOnlyList<string> Groups = [Visit, Lifecycle, Stock, Rep, Map, Distributor, Report, Security, Kpi];

    /// <param name="Count">Số phần tử bắt buộc của danh sách (IntList).</param>
    /// <param name="AllowEmpty">Được để trống ("đặt sau").</param>
    public record Item(string Key, string Value, string Label, string Group, SettingKind Kind, string? Unit = null,
        double? Min = null, double? Max = null, int? Count = null, ListOrder Order = ListOrder.None, bool AllowEmpty = false, bool AdminOnly = false);

    public static readonly Item[] All =
    [
        new("CompanyName", "Công ty ABC", "Tên công ty trên báo cáo", Report, SettingKind.Text),
        new("CheckInRadiusMeters", "200", "Bán kính tính là đúng vị trí điểm bán", Visit, SettingKind.Int, "m", 20, 2000),
        new("BackfillMaxDays", "2", "Được nhập bù phiếu trong", Visit, SettingKind.Int, "ngày", 0, 7),
        new("PlanSubmitDeadline", "Chủ nhật 23:59", "Hạn trình kế hoạch tuần", Rep, SettingKind.Text),
        new("RequireVisitPhoto", "true", "Bắt buộc ảnh hàng khi bán", Visit, SettingKind.Bool),
        new("PhotoMaxAgeMinutes", "10", "Không nhận ảnh chụp quá", Visit, SettingKind.Int, "phút", 1, 120),
        new("PhotoMatchMin", "0,75", "Mức giống tối thiểu khi so ảnh mặt tiền", Visit, SettingKind.Decimal, null, 0, 1),
        new("HabitEwmaAlpha", "0,4", "Hệ số làm mượt thói quen mua", Lifecycle, SettingKind.Decimal, null, 0.05, 1),
        new("RequireSignedMonthlyReport", "false", "Bắt ký báo cáo tháng", Report, SettingKind.Bool),
        new("MonthEndSpikeRatio", "1,5", "Báo tăng đột biến cuối tháng khi gấp", Stock, SettingKind.Decimal, "lần", 1, 10),
        new("NewProductDays", "90", "Tính là sản phẩm mới trong", Report, SettingKind.Int, "ngày", 1, 365),
        new("NearbyOutletRadiusMeters", "1000", "Gợi ý điểm bán quanh", Visit, SettingKind.Int, "m", 100, 10000),
        new("FamiliarPlaceRadiusMeters", "150", "Bán kính địa điểm quen", Visit, SettingKind.Int, "m", 20, 2000),
        new("WallFarZoom", "9,25", "Mức thu phóng bản đồ trên TV", Map, SettingKind.Decimal, null, 3, 18),
        new("PreferenceMinOutlets", "20", "Số điểm tối thiểu để tính ưa chuộng", Report, SettingKind.Int, "điểm", 1, 1000),
        new("CompetitionReasonNames", "Dùng hàng đối thủ,Chê giá", "Lý do không bán tính là áp lực cạnh tranh (cách nhau dấu phẩy)", Report, SettingKind.Text),
        new("DistributorOverStockDays", "30", "Báo nhà phân phối tồn quá", Distributor, SettingKind.Int, "ngày bán", 1, 365),
        new("DistributorReportDueDays", "10", "Hạn nhà phân phối báo số", Distributor, SettingKind.Int, "ngày của tháng sau", 1, 28),
        new("QuantityChips", "5,10,20,50", "Nút chọn nhanh số bao", Visit, SettingKind.IntList, "bao", 1, 1000, Order: ListOrder.Ascending),
        new("LowStockDays", "5", "Báo hàng trên tay thấp khi đủ dưới", Stock, SettingKind.Int, "ngày bán", 0, 90),
        new("OverStockDays", "45", "Báo hàng trên tay cao khi đủ trên", Stock, SettingKind.Int, "ngày bán", 1, 365),
        new("StockCountDeadlineDay", "2", "Hạn nộp kiểm kê", Stock, SettingKind.Int, "ngày của tháng sau", 1, 28),
        new("OutletTierThresholds", "", "Ngưỡng doanh thu 90 ngày cho hạng Đồng, Bạc, Vàng, Kim cương", Lifecycle, SettingKind.IntList, "đồng", 0, 1e12, Count: 4, Order: ListOrder.Ascending, AllowEmpty: true),
        new("NewOutletDays", "30", "Tính là điểm mới trong", Lifecycle, SettingKind.Int, "ngày", 1, 365),
        new("StaleOutletDays", "30", "Tính là lâu chưa ghé sau", Lifecycle, SettingKind.Int, "ngày", 1, 365),
        new("DormantOutletDays", "60", "Tính là ngủ đông sau", Lifecycle, SettingKind.Int, "ngày", 1, 365),
        new("KpiGradeThresholds", "90,75,60", "Ngưỡng xếp loại A, B, C", Kpi, SettingKind.IntList, "điểm", 0, 100, Count: 3, Order: ListOrder.Descending, AdminOnly: true),
        new("WorkHours", "06:00-20:00", "Giờ làm việc", Rep, SettingKind.TimeRange),
        new("LocationPingMinutes", "15", "Lấy vị trí khi đang dùng app mỗi", Map, SettingKind.Int, "phút", 5, 120),
        new("LocationRetentionMonths", "24", "Giữ dữ liệu vị trí", Security, SettingKind.Int, "tháng", 1, 60),
        new("OnboardingDays", "90", "Giai đoạn làm quen của điểm mới", Lifecycle, SettingKind.Int, "ngày", 7, 365),
        new("ProspectMaxVisits", "3", "Số lần ghé tối đa với điểm tiềm năng", Lifecycle, SettingKind.Int, "lần", 1, 20),
        new("AtRiskMinDays", "21", "Bắt đầu tính sắp mất sau", Lifecycle, SettingKind.Int, "ngày", 1, 365),
        new("AtRiskMaxDays", "45", "Sắp mất đến", Lifecycle, SettingKind.Int, "ngày", 1, 365),
        new("LostOutletDays", "180", "Tính là mất điểm sau", Lifecycle, SettingKind.Int, "ngày", 1, 730),
        new("DefaultOrderCycleDays", "14", "Chu kỳ lấy hàng mặc định", Lifecycle, SettingKind.Int, "ngày", 1, 90),
        new("VisitFrequencyByTier", "7,7,14,14,30", "Số ngày ghé theo hạng (Kim cương, Vàng, Bạc, Đồng, Tiềm năng)", Rep, SettingKind.IntList, "ngày", 1, 90, Count: 5),
        new("WorkingWeekdays", "1-6", "Ngày làm việc (1 là Thứ Hai, 7 là Chủ nhật)", Rep, SettingKind.WeekdayRange),
        new("SupplementDueDays", "3", "Hạn bổ sung chứng từ", Stock, SettingKind.Int, "ngày", 1, 30),
        new("NewRepDays", "60", "Tính là chuyên viên mới trong", Rep, SettingKind.Int, "ngày", 0, 365),
        new("NewRepRampPercent", "50,75,100", "Mức kỳ vọng với chuyên viên mới theo tháng", Rep, SettingKind.IntList, "%", 1, 100, Count: 3, Order: ListOrder.Ascending),
        new("ReceiptPhotoRetentionYears", "5", "Giữ ảnh phiếu nhận hàng", Security, SettingKind.Int, "năm", 1, 20),
        new("LiveRefreshSeconds", "15", "Màn trực tiếp tự cập nhật sau", Map, SettingKind.Int, "giây", 5, 300),
        new("PendingAlertHours", "72", "Báo khi phiếu chờ gửi quá", Visit, SettingKind.Int, "giờ", 1, 720),
        new("ImpossibleSpeedKmh", "120", "Tốc độ di chuyển bất thường", Map, SettingKind.Int, "km/giờ", 20, 500),
        new("ClientClockSkewMinutes", "10", "Đồng hồ điện thoại lệch tối đa", Visit, SettingKind.Int, "phút", 1, 120),
        new("AllowMultiRepPerArea", "false", "Cho phép nhiều chuyên viên một khu vực", Rep, SettingKind.Bool),
        new("ReauthIdleDays", "7", "Không dùng quá bao lâu thì phải đăng nhập lại", Security, SettingKind.Int, "ngày", 1, 30),
        new("DailyPhotoLimit", "300", "Số ảnh tối đa một ngày của một chuyên viên", Visit, SettingKind.Int, "ảnh", 1, 5000),
        new("LocationNoticeVersion", "1", "Phiên bản màn giải thích vị trí (tăng thì mọi chuyên viên phải đọc lại)", Security, SettingKind.Int, null, 1, 1000),
        new("OutletConsentVersion", "1", "Phiên bản nội dung đọc cho chủ điểm", Security, SettingKind.Int, null, 1, 1000),
    ];

    public static Item? Find(string key) => All.FirstOrDefault(i => i.Key == key);
}
