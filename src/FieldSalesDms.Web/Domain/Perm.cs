namespace FieldSalesDms.Web.Domain;

/// <summary>
/// Quyền theo từng việc (BR-213). Chuỗi là mã nội bộ, giao diện chỉ hiện Label.
/// Thêm quyền mới thì thêm cả vào bảng BR-213 trong business-rules.md.
/// </summary>
public static class Perm
{
    public const string CatalogView = "catalog.view";
    public const string CatalogEdit = "catalog.edit";
    public const string UsersManage = "users.manage";
    public const string SettingsEdit = "settings.edit";
    public const string OutletsVerify = "outlets.verify";
    public const string AnnouncementsSend = "announcements.send";
    public const string AreasAssign = "areas.assign";
    public const string MarketView = "market.view";
    public const string TrendView = "trend.view";
    public const string ReceiptsCheck = "receipts.check";
    public const string StockAdjust = "stock.adjust";
    public const string ComplianceManage = "compliance.manage";
    public const string SettlementManage = "settlement.manage";
    public const string DataCorrect = "data.correct";
    public const string MonthClose = "month.close";
    public const string MonthReopen = "month.reopen";
    public const string ReportsView = "reports.view";
    public const string TraceView = "trace.view";
    public const string MapLive = "map.live";
    public const string TravelView = "travel.view";
    public const string KpiView = "kpi.view";
    public const string KpiManage = "kpi.manage";
    public const string ArchiveOpen = "archive.open";
    public const string AuditView = "audit.view";
    public const string RolesManage = "roles.manage";
    public const string SessionManage = "session.manage";
    public const string ReportTemplatesEdit = "reports.templates";

    /// <summary>ClaimType trong AspNetRoleClaims.</summary>
    public const string ClaimType = "perm";

    public record Def(string Key, string Group, string Label, bool Supervisor, bool Analyst)
    {
        public bool DefaultFor(string role) => role switch
        {
            AppRoles.Admin => true,
            AppRoles.Supervisor => Supervisor,
            AppRoles.Analyst => Analyst,
            _ => false,
        };
    }

    private const string Catalog = "Danh mục", Market = "Điểm bán và thị trường", Stock = "Hàng và sổ sách", Watch = "Theo dõi";

    public static readonly IReadOnlyList<Def> All =
    [
        new(CatalogView, Catalog, "Xem danh mục, sản phẩm, giá", true, true),
        new(CatalogEdit, Catalog, "Sửa danh mục, sản phẩm, giá, nhà phân phối", true, false),
        new(UsersManage, Catalog, "Tạo, khóa tài khoản, đặt lại mật khẩu", true, false),
        new(SettingsEdit, Catalog, "Sửa cấu hình", true, false),
        new(ReportTemplatesEdit, Catalog, "Sửa mẫu báo cáo giấy (đầu trang, ô ký, cột)", false, true),
        new(OutletsVerify, Market, "Duyệt điểm bán mới, gộp trùng", true, false),
        new(AnnouncementsSend, Market, "Gửi thông báo", true, false),
        new(AreasAssign, Market, "Phân công khu vực", true, false),
        new(MarketView, Market, "Xem thị trường, dự kiến", false, true),
        new(TrendView, Market, "Xem diễn biến sản lượng theo tuần", true, false),
        new(ReceiptsCheck, Stock, "Kiểm tra phiếu nhận hàng", false, true),
        new(StockAdjust, Stock, "Điều chỉnh tồn", false, true),
        new(ComplianceManage, Stock, "Hồ sơ cần xử lý, yêu cầu bổ sung", false, true),
        new(SettlementManage, Stock, "Kiểm kê, đối chiếu tháng", false, true),
        new(DataCorrect, Stock, "Sửa phiếu sau khi chốt ngày", false, true),
        new(MonthClose, Stock, "Chốt sổ tháng", false, true),
        new(MonthReopen, Stock, "Mở lại sổ đã chốt", false, false),
        new(ReportsView, Watch, "Báo cáo, luồng hàng, xuất Excel", true, true),
        new(TraceView, Watch, "Truy xuất hàng", true, true),
        new(MapLive, Watch, "Bản đồ trực tiếp", true, false),
        new(TravelView, Watch, "Hành trình từng ngày của chuyên viên", true, false),
        new(KpiView, Watch, "Xem điểm KPI, xếp loại", false, false),
        new(KpiManage, Watch, "Sửa trọng số KPI", false, false),
        new(ArchiveOpen, Watch, "Mở kho lưu trữ", false, true),
        new(AuditView, Watch, "Xem nhật ký sửa đổi", false, false),
        new(SessionManage, Watch, "Chuẩn bị, phát hành phiên tháng", false, false),
        new(RolesManage, Catalog, "Phân quyền", false, false),
    ];

    /// <summary>
    /// Quyền thêm sau khi bộ quyền mặc định đầu tiên đã được nạp (M8). Máy đang chạy từ trước khi có bảng RoleDefaultGrants
    /// chỉ được bật thêm các quyền này (nếu là mặc định của vai trò); các quyền cũ giữ nguyên như Trưởng phòng đã chỉnh.
    /// Quyền thêm từ nay về sau không cần ghi vào đây: thiếu dòng RoleDefaultGrants là tự bật một lần.
    /// </summary>
    public static readonly IReadOnlySet<string> AddedBeforeTracking = new HashSet<string> { ReportTemplatesEdit, AuditView };

    /// <summary>Chỉ Trưởng phòng có, không bỏ và không cấp cho ai khác.</summary>
    public static bool IsLocked(string perm) => perm == RolesManage;

    /// <summary>Vị trí là dữ liệu cá nhân (BR-126, BR-207): không bật cho cả vai trò Tổng hợp, cấp riêng thì phải có hạn.</summary>
    public static bool IsLocation(string perm) => perm is MapLive or TravelView;

    public static Def? Find(string perm) => All.FirstOrDefault(d => d.Key == perm);
    public static string Label(string perm) => Find(perm)?.Label ?? "";
}
