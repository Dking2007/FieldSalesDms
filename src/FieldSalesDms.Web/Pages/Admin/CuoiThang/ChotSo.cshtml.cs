using FieldSalesDms.Web.Domain;
using FieldSalesDms.Web.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace FieldSalesDms.Web.Pages.Admin.CuoiThang;

/// <summary>
/// A16 Chốt sổ (BR-75) và mở sổ (BR-76): điều kiện chốt, báo cáo tổng hợp xem trước (BR-74), cờ dồn cuối tháng (BR-156), các tháng đã chốt.
/// Chốt: người có quyền chốt sổ (Tổng hợp, Trưởng phòng). Mở: người có quyền mở sổ (Trưởng phòng). Giám sát chỉ xem phân hiệu mình.
/// </summary>
public class ChotSoModel(MonthCloseService months, MonthSummaryService summaries, ScopeService scope, SettingService settings, IClock clock) : PageModel
{
    [BindProperty(SupportsGet = true, Name = "thang")] public string? MonthText { get; set; }

    public MonthEndNav Nav { get; private set; } = null!;
    public UserScope Scope { get; private set; } = null!;
    public CloseChecklist Check { get; private set; } = null!;
    public MonthSummary Summary { get; private set; } = null!;
    public IReadOnlyList<MonthClose> History { get; private set; } = [];
    public string? Error { get; private set; }
    public bool CanClose => Scope.Can(Perm.MonthClose);
    public bool CanReopen => Scope.Can(Perm.MonthReopen);
    /// <summary>File tổng hợp lúc chốt là số toàn phòng: chỉ người thấy mọi phân hiệu tải được (Giám sát cũng thấy cả phòng, BR-51).</summary>
    public bool CanDownloadClosed => Scope.BranchIds is null;

    public async Task<IActionResult> OnGetAsync()
    {
        var s = await scope.CurrentAsync();
        if (!MonthEndNav.CanView(s) || s.IsRep) return Forbid();
        await LoadAsync(s);
        return Page();
    }

    public async Task<IActionResult> OnGetExcelAsync()
    {
        var s = await scope.CurrentAsync();
        if (!MonthEndNav.CanView(s) || s.IsRep) return Forbid();
        var (y, m) = MonthEndNav.Parse(MonthText, clock.BusinessDate(clock.UtcNow));
        var summary = await summaries.GetMonthSummaryAsync(s, y, m);
        var spikes = await summaries.GetMonthEndSpikesAsync(s, y, m);
        var bytes = ExcelExportService.MonthSummary(summary, await settings.GetAsync("CompanyName") ?? ExcelExportService.CompanyName, spikes);
        return File(bytes, ExcelStyle.ContentType, $"TongHop_{y:0000}-{m:00}.xlsx");
    }

    /// <summary>File Excel lưu lúc chốt sổ (lần chốt mới nhất).</summary>
    public async Task<IActionResult> OnGetClosedFileAsync()
    {
        var s = await scope.CurrentAsync();
        if (!MonthEndNav.CanView(s) || s.BranchIds is not null) return Forbid();
        var (y, m) = MonthEndNav.Parse(MonthText, clock.BusinessDate(clock.UtcNow));
        var row = await months.GetAsync(y, m);
        return await months.ExcelFileAsync(y, m) is { } path && row is not null
            ? PhysicalFile(path, ExcelStyle.ContentType, $"TongHop_{y:0000}-{m:00}_v{row.Version}.xlsx") : NotFound();
    }

    public async Task<IActionResult> OnPostCloseAsync(string? lyDo)
    {
        var s = await scope.CurrentAsync();
        if (!s.Can(Perm.MonthClose)) return Forbid();
        var (y, m) = MonthEndNav.Parse(MonthText, clock.BusinessDate(clock.UtcNow));
        var (_, error) = await months.CloseAsync(s, y, m, lyDo);
        if (error is null) return this.Saved($"Đã chốt sổ tháng {m:00}/{y}.", null, new { thang = $"{y:0000}-{m:00}" });
        Error = error;
        await LoadAsync(s);
        return Page();
    }

    public async Task<IActionResult> OnPostReopenAsync(string? lyDo)
    {
        var s = await scope.CurrentAsync();
        if (!s.Can(Perm.MonthReopen)) return Forbid();
        var (y, m) = MonthEndNav.Parse(MonthText, clock.BusinessDate(clock.UtcNow));
        var error = await months.ReopenAsync(s, y, m, lyDo);
        if (error is null) return this.Saved($"Đã mở sổ tháng {m:00}/{y}.", null, new { thang = $"{y:0000}-{m:00}" });
        Error = error;
        await LoadAsync(s);
        return Page();
    }

    private async Task LoadAsync(UserScope s)
    {
        Scope = s;
        var (y, m) = MonthEndNav.Parse(MonthText, clock.BusinessDate(clock.UtcNow));
        Nav = new MonthEndNav(4, y, m);
        Check = await months.GetChecklistAsync(y, m);
        Summary = await summaries.GetMonthSummaryAsync(s, y, m);
        History = (await months.HistoryAsync()).Take(12).ToList();
    }
}
