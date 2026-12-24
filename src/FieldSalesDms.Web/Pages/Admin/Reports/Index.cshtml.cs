using FieldSalesDms.Web.Domain;
using FieldSalesDms.Web.Services;
using FieldSalesDms.Web.Services.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;

namespace FieldSalesDms.Web.Pages.Admin.Reports;

/// <summary>
/// A9 Báo cáo tổng hợp: 6 mẫu (theo chuyên viên, phân hiệu, sản phẩm, kỳ, nhập tại chỗ, thực hiện kế hoạch), chọn kỳ và phân hiệu, xem trước, xuất Excel.
/// Quyền xem báo cáo (BR-213); Giám sát chỉ phân hiệu được giao (BR-53). Số lấy từ ReportService nên khớp Tổng quan và Hàng hóa (BR-222).
/// </summary>
[HasPermission(Perm.ReportsView)]
public class IndexModel(ReportService reports, ScopeService scope, KpiAccess access, IClock clock) : PageModel
{
    public const int PageSize = 25;

    [FromRoute] public string? Kind { get; set; }
    [BindProperty(SupportsGet = true, Name = "ky")] public string? Ky { get; set; }
    [BindProperty(SupportsGet = true, Name = "ngay")] public string? Ngay { get; set; }
    [BindProperty(SupportsGet = true, Name = "ph")] public int? BranchId { get; set; }
    [BindProperty(SupportsGet = true, Name = "trang")] public int PageNo { get; set; } = 1;

    public ReportKind Report { get; private set; }
    public Period Period { get; private set; } = null!;
    public DateOnly To { get; private set; }
    public ReportTable Table { get; private set; } = ReportTable.Empty;
    public List<(int Id, string Name)> Branches { get; private set; } = [];
    /// <summary>Mẫu theo chuyên viên: từng người so với cùng kỳ năm trước (cột ngang), chỉ để thấy xu hướng (BR-114).</summary>
    public IReadOnlyList<RepYearOnYear> YearOnYear { get; private set; } = [];
    /// <summary>Hàng "từng người" chỉ thành liên kết khi người xem mở được hồ sơ chuyên viên (BR-53).</summary>
    public bool CanProfile { get; private set; }
    public int Pages => Math.Max(1, (Table.Rows.Count + PageSize - 1) / PageSize);

    public async Task<IActionResult> OnGetAsync()
    {
        var s = await LoadAsync();
        if (s is null) return NotFound();
        ViewData[PageChrome.Period] = Period;
        ViewData[PageChrome.SubNav] = NavMenu.ReportTabsFor(User);
        return Page();
    }

    public async Task<IActionResult> OnGetExcelAsync()
    {
        if (await LoadAsync() is null) return NotFound();
        var bytes = ExcelExportService.Build(Table, ReportService.Title(Report), $"Từ ngày {Period.From:dd/MM/yyyy} đến ngày {To:dd/MM/yyyy}" + (BranchName is { } b ? ", " + b : ", toàn bộ phạm vi được xem"));
        return File(bytes, ExcelStyle.ContentType, $"BaoCao_{ReportService.Slug(Report)}_{Period.From:yyyy-MM-dd}_{To:yyyy-MM-dd}.xlsx");
    }

    public string? BranchName => BranchId is { } id ? Branches.FirstOrDefault(b => b.Id == id).Name : null;

    public string Link(ReportKind? kind = null, int? page = null, bool excel = false)
    {
        var q = new List<string> { Period.Query };
        q.Add("ph=" + BranchFilter.Arg(BranchId));
        if (page is > 1) q.Add("trang=" + page);
        if (excel) q.Add("handler=Excel");
        var k = kind ?? Report;
        return "/admin/bao-cao" + (k == ReportKind.ByRep && kind is null && Kind is null ? "" : "/" + ReportService.Slug(k)) + "?" + string.Join("&", q);
    }

    private async Task<UserScope?> LoadAsync()
    {
        if (Kind is not null && ReportService.FromSlug(Kind) is null) return null;
        Report = ReportService.FromSlug(Kind) ?? ReportKind.ByRep;
        var s = await scope.CurrentAsync();
        var today = clock.BusinessDate(clock.UtcNow);
        Period = Period.Parse(Ky, Ngay, today);
        To = Period.To < today ? Period.To : today < Period.From ? Period.From : today;
        Branches = (await scope.Branches(s).AsNoTracking().Where(b => b.IsActive).OrderBy(b => b.Name).Select(b => new { b.Id, b.Name }).ToListAsync()).Select(b => (b.Id, b.Name)).ToList();
        BranchId = BranchFilter.Resolve(Request, "ph", BranchId, s);
        if (BranchId is { } id && !scope.CanSeeBranch(s, id)) BranchId = null;
        Table = await reports.BuildAsync(s, Report, Period.From, To, BranchId);
        if (Report == ReportKind.ByRep)
        {
            YearOnYear = await reports.RepsVsLastYearAsync(s, Period, To, BranchId);
            CanProfile = YearOnYear.Count > 0 && await access.CanViewRepProfileAsync(s, YearOnYear[0].RepId);
        }
        PageNo = Math.Clamp(PageNo, 1, Pages);
        return s;
    }
}
