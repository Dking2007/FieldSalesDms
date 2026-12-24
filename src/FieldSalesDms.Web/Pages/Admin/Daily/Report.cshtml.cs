using System.Globalization;
using FieldSalesDms.Web.Domain;
using FieldSalesDms.Web.Services;
using FieldSalesDms.Web.Services.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace FieldSalesDms.Web.Pages.Admin.Daily;

/// <summary>
/// Báo cáo theo ngày (A43, BR-195), tab của mục Số liệu ngày: tuần này, tuần trước, từ đầu tháng; lọc phân hiệu; bảng từng ngày và bảng chuyên viên × ngày; Xuất Excel.
/// Quyền xem báo cáo (Trưởng phòng, Tổng hợp cả phòng; Giám sát phân hiệu được giao, BR-53). Không có vị trí, không có nút giao việc (BR-126, BR-219).
/// </summary>
[HasPermission(Perm.ReportsView)]
public class ReportModel(DailyReportService daily, ScopeService scope, IClock clock) : PageModel
{
    [BindProperty(SupportsGet = true, Name = "khoang")] public string? Khoang { get; set; }
    [BindProperty(SupportsGet = true, Name = "ph")] public int? BranchId { get; set; }
    [BindProperty(SupportsGet = true, Name = "so")] public string? So { get; set; }

    public DailyReport Report { get; private set; } = null!;
    public DailyMetric Metric { get; private set; }
    public DateTime NowLocal => clock.ToLocal(Report.NowUtc);

    /// <summary>Tab của mục Số liệu ngày (navigation.md mục 2): Trong ngày (A38), Báo cáo theo ngày (A43).</summary>
    public static readonly IReadOnlyList<NavMenu.Item> Tabs = [new("Trong ngày", "clock", "/admin/so-lieu-ngay", ""), new("Báo cáo theo ngày", "clock", "/admin/so-lieu-ngay/bao-cao", "")];

    public async Task OnGetAsync()
    {
        await LoadAsync();
        ViewData[PageChrome.SubNav] = Tabs;
    }

    public async Task<IActionResult> OnGetExcelAsync()
    {
        await LoadAsync();
        var r = Report;
        var bytes = ExcelExportService.Build(DailyReportService.ExcelTable(r), "Báo cáo theo ngày",
            $"Từ ngày {r.From:dd/MM/yyyy} đến ngày {r.To:dd/MM/yyyy}, {r.ScopeName}" + (r.To == r.Today ? $", hôm nay tính đến {clock.ToLocal(r.NowUtc):HH:mm}" : ""));
        return File(bytes, ExcelStyle.ContentType, $"BaoCaoTheoNgay_{r.From:yyyy-MM-dd}_{r.To:yyyy-MM-dd}.xlsx");
    }

    private async Task LoadAsync()
    {
        var s = await scope.CurrentAsync();
        Metric = DailyReportService.ParseMetric(So);
        BranchId = BranchFilter.Resolve(Request, "ph", BranchId, s);
        Report = await daily.GetAsync(s, DailyReportService.ParseRange(Khoang), BranchId, clock.BusinessDate(clock.UtcNow));
    }

    public string Link(DailyRange? range = null, int? branch = -1, DailyMetric? metric = null, bool excel = false)
    {
        var q = new List<string> { "khoang=" + DailyReportService.Slug(range ?? Report.Range) };
        var b = branch == -1 ? Report.BranchId : branch;
        q.Add("ph=" + BranchFilter.Arg(b));
        var m = metric ?? Metric;
        if (m != DailyMetric.Quantity) q.Add("so=" + DailyReportService.Slug(m));
        if (excel) q.Add("handler=Excel");
        return "/admin/so-lieu-ngay/bao-cao?" + string.Join("&", q);
    }

    /// <summary>Bấm một ô: hồ sơ chuyên viên đúng ngày nếu được xem hành trình (BR-126), không thì danh sách phiếu đơn của người đó trong ngày.</summary>
    public string DayHref(DateOnly d, Guid? repId, int? branchId)
    {
        if (repId is { } r && Report.CanTravel) return $"/admin/doi-ngu/{r}/hanh-trinh?thang={d:yyyy-MM}&ngay={d:yyyy-MM-dd}";
        var q = $"/admin/tra-cuu/phieu-don?From={d:yyyy-MM-dd}&To={d:yyyy-MM-dd}";
        if (repId is { } rep) q += "&cv=" + rep;
        else q += "&phanHieu=" + BranchFilter.Arg(branchId ?? Report.BranchId);
        return q;
    }

    private static readonly CultureInfo Vi = CultureInfo.GetCultureInfo("vi-VN");

    public static string Show(DailyCell c, DailyMetric m) => m == DailyMetric.Revenue ? Millions(c.Revenue) : c.Value(m).ToString("#,##0", Vi);

    public static string Millions(decimal v) => (v / 1_000_000m).ToString("#,##0.#", Vi);
}
