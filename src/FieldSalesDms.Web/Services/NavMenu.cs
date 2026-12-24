using FieldSalesDms.Web.Domain;
using Microsoft.AspNetCore.Html;

namespace FieldSalesDms.Web.Services;

/// <summary>
/// Menu từng vai trò, đúng docs/navigation.md mục 2. Vai trò chỉ là khung: mục thiếu quyền thì ẩn,
/// việc được cấp riêng ngoài vai trò thì hiện thêm (BR-213). Icon là id trong wwwroot/img/icons.svg.
/// </summary>
public static class NavMenu
{
    /// <summary>Also: các đường dẫn khác cũng thuộc mục này, để menu vẫn sáng khi mở trang con. Perm null: ai cũng thấy.</summary>
    public record Item(string Title, string Icon, string Href, string Intro, string[]? Also = null, string? Perm = null)
    {
        public bool IsOn(string path) => path == Href || (Href != "/admin" && Under(path, Href)) || (Also?.Any(a => Under(path, a)) ?? false);
        private static bool Under(string path, string root) => path == root || path.StartsWith(root + "/");
    }

    /// <summary>Ô biểu tượng hai tông ở menu trái (design-system.md): cùng nhóm việc giữ cùng màu ở mọi vai trò.</summary>
    private static readonly Dictionary<string, (string Icon, string Tone)> Tiles = new()
    {
        ["Điều hành"] = ("n-map", "blue"), ["Trực tiếp hôm nay"] = ("n-map", "blue"),
        ["Việc cần làm"] = ("n-check", "blue"), ["Hồ sơ cần xử lý"] = ("n-check", "blue"),
        ["Số liệu ngày"] = ("n-day", "cyan"),
        ["Thị trường"] = ("n-trend", "green"), ["Sản phẩm & thông báo"] = ("n-pack", "green"),
        ["Thông báo"] = ("n-pack", "green"), ["Duyệt phiếu nhận"] = ("n-receipt", "green"), ["Chờ xác minh"] = ("n-check", "green"),
        ["Đội ngũ"] = ("n-team", "violet"), ["Chuyên viên & kế hoạch"] = ("n-team", "violet"),
        ["Truy xuất hàng"] = ("n-route", "violet"), ["Hành trình chuyên viên"] = ("n-route", "violet"),
        ["Phân công khu vực"] = ("pin", "violet"), ["Xếp loại & KPI"] = ("trophy", "violet"),
        ["Hàng hóa"] = ("n-box", "amber"), ["Nhà phân phối"] = ("n-truck", "amber"),
        ["Cuối tháng"] = ("n-close", "amber"), ["Điều chỉnh tồn"] = ("scale", "amber"),
        ["Báo cáo"] = ("n-report", "rose"), ["Báo cáo tùy chọn"] = ("n-tune", "rose"),
        ["Điểm bán"] = ("n-store", "orange"), ["Tra cứu chứng từ"] = ("n-find", "orange"),
        ["Thiết lập"] = ("n-gear", "slate"), ["Lưu trữ"] = ("n-archive", "slate"),
    };

    /// <summary>Ô của mục menu; mục chưa có trong bảng dùng icon nét trên nền xám xanh.</summary>
    public static (string Icon, string Tone) Tile(Item it) => Tiles.GetValueOrDefault(it.Title, (it.Icon, "slate"));

    /// <summary>Ô của thẻ số: lấy màu và hình của mục menu (nhóm việc) mà con số thuộc về, ví dụ "Hàng hóa".</summary>
    public static IHtmlContent ChipOf(string group) => Tiles.TryGetValue(group, out var t) ? Chip(t.Icon, t.Tone) : HtmlString.Empty;

    /// <summary>Ô biểu tượng hai tông màu nhóm việc: menu trái, đầu trang, thẻ số. icon, tone do code đặt.</summary>
    public static IHtmlContent Chip(string icon, string tone) =>
        new HtmlString($"<i class=\"ni {tone}\"><svg{(icon.StartsWith("n-") ? "" : " class=\"i\"")} aria-hidden=\"true\"><use href=\"/img/icons.svg#{icon}\" /></svg></i>");

    private static readonly Item Settings =new("Thiết lập", "gear", "/admin/settings", "Danh mục, người dùng, cấu hình.",
        SettingsTabs.All.Select(t => t.Href).Where(h => h != "/admin/audit").ToArray()); // Nhật ký có mục riêng trong menu

    private static readonly Item Market = new("Thị trường", "activity", "/admin/thi-truong", "Bán theo thời gian và khu vực, dự kiến, mặt hàng, nhóm điểm bán.",
        ["/admin/dien-bien"], Perm: Perm.MarketView);
    private static readonly Item Audit = new("Nhật ký sửa đổi", "history", "/admin/audit", "Ai sửa gì, lúc nào, giá trị cũ và mới, lý do.", Perm: Perm.AuditView);
    private static readonly Item Receipts = new("Duyệt phiếu nhận", "truck", "/admin/duyet-phieu-nhan", "Ảnh chứng từ cạnh số liệu: đạt hoặc cần bổ sung.", Perm: Perm.ReceiptsCheck);
    private static readonly Item MonthEnd = new("Cuối tháng", "cal", "/admin/cuoi-thang", "Kiểm kê, đối chiếu tháng, báo cáo mẫu giấy, chốt sổ.", Perm: Perm.SettlementManage);
    private static readonly Item Archive = new("Lưu trữ", "book", "/admin/luu-tru", "Năm, quý, tháng, tuần, ngày.", Perm: Perm.ArchiveOpen);

    public static readonly Item[] Admin =
    [
        new("Điều hành", "map", "/admin", "Bản đồ đi sâu từ tỉnh tới điểm bán, việc đang diễn ra hôm nay.",
            ["/admin/dieu-hanh", "/admin/tong-quan", "/admin/truc-tiep", "/admin/diem-ban", "/admin/outlets"]),
        new("Số liệu ngày", "clock", "/admin/so-lieu-ngay", "Bán, phiếu đơn, nhập hàng từng ngày, từng chuyên viên.", ["/admin/phien-thang"], Perm: Perm.ReportsView),
        Market with { Also = ["/admin/dien-bien", "/admin/san-pham"] },
        new("Đội ngũ", "users", "/admin/doi-ngu", "Chuyên viên, xếp loại, hồ sơ từng người.", ["/admin/ke-hoach"]),
        new("Hàng hóa", "box", "/admin/hang-hoa/chuoi-hang", "Chuỗi hàng, truy xuất hàng, hàng trên tay, luồng nhận, bán, tồn.", ["/admin/hang-hoa", "/admin/distributors", "/admin/duyet-phieu-nhan", "/admin/dieu-chinh-ton"], Perm: Perm.ReportsView),
        new("Báo cáo", "file", "/admin/bao-cao/phan-tich", "Phân tích có dẫn chứng, báo cáo tổng hợp, báo cáo tùy chọn.", ["/admin/bao-cao", "/admin/tra-cuu", "/admin/cuoi-thang", "/admin/luu-tru"], Perm: Perm.ReportsView),
        Audit,
        Settings,
    ];

    public static readonly Item[] Supervisor =
    [
        new("Việc cần làm", "check", "/admin", "Điểm chờ xác minh, điểm có nguy cơ, kế hoạch chưa trình."),
        new("Số liệu ngày", "clock", "/admin/so-lieu-ngay", "Bán, phiếu đơn, nhập hàng từng ngày, từng chuyên viên.", ["/admin/phien-thang"], Perm: Perm.ReportsView),
        new("Điểm bán", "store", "/admin/diem-ban", "Bản đồ và danh sách điểm bán của phân hiệu.", ["/admin/outlets"], Perm: Perm.CatalogView),
        new("Chuyên viên & kế hoạch", "cal", "/admin/ke-hoach", "Lịch tuần từng chuyên viên, đi đúng kế hoạch chưa."),
        new("Nhà phân phối", "truck", "/admin/distributors", "Danh sách, đăng ký mới, số nhập và bán ra.", Perm: Perm.CatalogView),
        new("Sản phẩm & thông báo", "bell", "/admin/san-pham", "Sản phẩm mới, độ phủ, gửi thông báo.", Perm: Perm.CatalogView),
        new("Báo cáo", "file", "/admin/bao-cao", "Báo cáo trong phạm vi phân hiệu, diễn biến, báo cáo tùy chọn.", ["/admin/dien-bien"], Perm: Perm.ReportsView),
        Settings,
    ];

    public static readonly Item[] Analyst =
    [
        new("Hồ sơ cần xử lý", "alert", "/admin/ho-so", "Thiếu chứng từ, đã yêu cầu bổ sung, quá hạn."),
        new("Số liệu ngày", "clock", "/admin/so-lieu-ngay", "Bán, phiếu đơn, nhập hàng từng ngày, từng chuyên viên.", ["/admin/phien-thang"], Perm: Perm.ReportsView),
        // BR-221: Tổng hợp xem Thị trường (market.view mặc định), navigation.md mục 2 thêm cùng lúc
        Market,
        Receipts,
        MonthEnd,
        new("Truy xuất hàng", "route", "/admin/hang-hoa/truy-xuat", "Bao bán ra từ lần nhập nào, đi tới đâu.", Perm: Perm.TraceView),
        Archive,
        new("Tra cứu chứng từ", "search", "/admin/tra-cuu/phieu-don", "Tìm và sửa phiếu, bắt buộc ghi lý do.", Perm: Perm.ReportsView),
        new("Báo cáo tùy chọn", "file", "/admin/bao-cao/tuy-chon", "Chọn khoảng ngày, cách xem, cột rồi xuất Excel.", Perm: Perm.ReportsView),
    ];

    /// <summary>Mục hiện thêm cho người được cấp việc không thuộc bộ mặc định của vai trò.</summary>
    private static readonly Item[] Extras =
    [
        new("Chờ xác minh", "check", "/admin/diem-ban/cho-xac-minh", "Điểm bán mới chờ duyệt, gộp trùng.", Perm: Perm.OutletsVerify),
        new("Thông báo", "bell", "/admin/san-pham/thong-bao", "Soạn và gửi thông báo cho chuyên viên.", Perm: Perm.AnnouncementsSend),
        new("Phân công khu vực", "pin", "/admin/s/phan-cong", "Ai phụ trách khu vực nào.", Perm: Perm.AreasAssign),
        Market, Receipts, MonthEnd,
        new("Điều chỉnh tồn", "scale", "/admin/dieu-chinh-ton", "Lập phiếu thêm hoặc bớt hàng trên tay.", Perm: Perm.StockAdjust),
        new("Hồ sơ cần xử lý", "alert", "/admin/ho-so", "Thiếu chứng từ, đã yêu cầu bổ sung, quá hạn.", Perm: Perm.ComplianceManage),
        new("Trực tiếp hôm nay", "map", "/admin/truc-tiep", "Vị trí lần cuối dùng phần mềm của chuyên viên.", Perm: Perm.MapLive),
        // Hành trình từng ngày nằm trong hồ sơ chuyên viên; trang Kế hoạch tuần là nơi chọn người để mở hồ sơ (navigation.md không có mục riêng)
        new("Hành trình chuyên viên", "route", "/admin/ke-hoach", "Chọn chuyên viên để xem các điểm đã đến trong từng ngày.", Perm: Perm.TravelView),
        new("Xếp loại & KPI", "trophy", "/admin/doi-ngu/kpi", "Điểm và xếp loại chuyên viên theo tháng.", Perm: Perm.KpiView),
        Archive, Audit,
        .. SettingsTabs.All,
    ];

    /// <summary>
    /// Menu con của Điều hành (navigation.md mục 2): Bản đồ, Tổng quan, Trực tiếp. Diễn biến (A42) chuyển sang tab "Diễn biến tuần" của Thị trường ở M7b.
    /// </summary>
    public static readonly IReadOnlyList<Item> OperationsTabs =
    [
        new("Bản đồ", "map", "/admin", ""),
        new("Tổng quan", "activity", "/admin/tong-quan", ""),
        new("Trực tiếp", "map", "/admin/truc-tiep", "", Perm: Perm.MapLive),
    ];

    /// <summary>
    /// Tab của mục Thị trường (market-intelligence §4): Theo thời gian và khu vực (A30) · Sản phẩm (A18) · Diễn biến tuần (A42) · Nhóm điểm bán.
    /// Tab thiếu quyền thì ẩn.
    /// </summary>
    public static IReadOnlyList<Item> MarketTabs(UserScope s) => new Item[]
    {
        new("Theo thời gian và khu vực", "activity", "/admin/thi-truong", "", Perm: Perm.MarketView),
        new("Sản phẩm", "tag", "/admin/san-pham", "", Perm: Perm.CatalogView),
        new("Diễn biến tuần", "chart", "/admin/dien-bien", "", Perm: Perm.TrendView),
        new("Nhóm điểm bán", "users", "/admin/thi-truong/nhom-diem-ban", "", Perm: Perm.MarketView),
    }.Where(i => i.Perm is null || s.Can(i.Perm)).ToList();

    /// <summary>Tab của mục Đội ngũ (navigation.md mục 2): Danh sách (A41, chỉ Trưởng phòng) · Xếp loại & KPI (A24, quyền kpi.view). Hồ sơ từng người mở từ hai tab này.</summary>
    public static IReadOnlyList<Item> TeamTabs(UserScope s) =>
    [
        .. s.Role == AppRoles.Admin ? [new Item("Danh sách", "users", "/admin/doi-ngu", "")] : Array.Empty<Item>(),
        .. s.Can(Perm.KpiView) ? [new Item("Xếp loại & KPI", "trophy", "/admin/doi-ngu/kpi", "", Perm: Perm.KpiView)] : Array.Empty<Item>(),
    ];

    /// <summary>Tab của mục Báo cáo: Báo cáo tổng hợp (A9) · Diễn biến (A42, quyền trend.view) · Báo cáo tùy chọn (A37). Phân tích & dẫn chứng (A39) chưa làm. _SubNav ẩn tab thiếu quyền.</summary>
    public static readonly IReadOnlyList<Item> ReportTabs =
    [
        new("Phân tích & dẫn chứng", "chart", "/admin/bao-cao/phan-tich", "", Perm: Perm.MarketView),
        new("Báo cáo tổng hợp", "file", "/admin/bao-cao", ""),
        new("Diễn biến", "chart", "/admin/dien-bien", "", Perm: Perm.TrendView),
        new("Báo cáo tùy chọn", "sliders", "/admin/bao-cao/tuy-chon", ""),
    ];

    /// <summary>Trưởng phòng xem Diễn biến ở mục Thị trường (navigation.md), nên không lặp lại ở Báo cáo.</summary>
    public static IReadOnlyList<Item> ReportTabsFor(System.Security.Claims.ClaimsPrincipal user) =>
        user.IsInRole(AppRoles.Admin) ? ReportTabs.Where(t => t.Href != "/admin/dien-bien").ToList() : ReportTabs;

    /// <summary>Hai tab của mục "Sản phẩm & thông báo" (A18, A17).</summary>
    public static readonly IReadOnlyList<Item> ProductTabs =
    [
        new("Sản phẩm", "tag", "/admin/san-pham", ""),
        new("Thông báo", "bell", "/admin/san-pham/thong-bao", ""),
    ];

    /// <summary>Các tab của mục "Điểm bán" (A2, A27, A19). Perm null: ai xem được điểm bán cũng thấy.</summary>
    public static readonly IReadOnlyList<Item> OutletTabs =
    [
        new("Bản đồ", "map", "/admin/diem-ban", ""),
        new("Danh sách", "list", "/admin/diem-ban/danh-sach", "", ["/admin/outlets"]),
        new("Chờ xác minh", "check", "/admin/diem-ban/cho-xac-minh", "", Perm: Perm.OutletsVerify),
        new("Đề xuất sửa", "pen", "/admin/diem-ban/de-xuat", "", Perm: Perm.OutletsVerify),
        new("Báo đóng cửa", "x", "/admin/diem-ban/dong-cua", "", Perm: Perm.OutletsVerify),
    ];

    public static IReadOnlyList<Item> OutletTabsFor(IReadOnlySet<string> perms) => OutletTabs.Where(t => t.Perm is null || perms.Contains(t.Perm)).ToList();

    /// <summary>Thanh dưới của điện thoại: 4 mục và nút Phiếu đơn ở giữa.</summary>
    public static readonly Item[] Field =
    [
        new("Hôm nay", "home", "/field", "Điểm nên ghé, việc cần bổ sung, thông báo."),
        new("Điểm bán", "store", "/field/diem-ban", "Điểm bán của tôi, thêm điểm, lịch sử từng điểm."),
        new("Phiếu đơn", "plus", "/field/phieu-don", "Lập phiếu bán hoặc không bán."),
        new("Hàng", "box", "/field/hang", "Hàng trên tay, nhận hàng, kiểm kê cuối tháng.", ["/field/kiem-ke"]),
        new("Tôi", "user", "/field/toi", "Kế hoạch tuần, kết quả, chốt ngày, sản phẩm.", ["/field/ke-hoach", "/field/thong-bao", "/field/lich-su", "/field/san-pham", "/field/thang", "/field/thiet-bi", "/field/vi-tri", "/field/s"]),
    ];

    public static IReadOnlyList<Item> For(string? role, IReadOnlySet<string> perms)
    {
        var frame = role switch { AppRoles.Admin => Admin, AppRoles.Supervisor => Supervisor, AppRoles.Analyst => Analyst, _ => null };
        if (frame is null) return Field;

        var menu = new List<Item>();
        foreach (var it in frame)
        {
            if (it != Settings) { if (it.Perm is null || perms.Contains(it.Perm)) menu.Add(it); }
            else if (SettingsTabs.For(perms) is { Count: > 0 } tabs)
                menu.Add(tabs.Any(t => t.Href == it.Href) ? it : it with { Href = tabs[0].Href });
        }
        foreach (var it in Extras)
            if (perms.Contains(it.Perm!) && !Perm.Find(it.Perm!)!.DefaultFor(role!) && !menu.Any(m => m.IsOn(it.Href)))
                menu.Add(it);
        return menu;
    }

    public static Item? Find(IEnumerable<Item> menu, string slug) => menu.FirstOrDefault(i => i.Href.EndsWith("/s/" + slug));

    /// <summary>Có mục này trong phần mềm, dù người đang xem có thể không có quyền.</summary>
    public static bool Exists(string slug) => Find([.. Admin, .. Supervisor, .. Analyst, .. Extras], slug) is not null;
}
