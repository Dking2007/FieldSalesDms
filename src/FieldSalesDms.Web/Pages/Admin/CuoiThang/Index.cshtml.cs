using FieldSalesDms.Web.Domain;
using FieldSalesDms.Web.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;

namespace FieldSalesDms.Web.Pages.Admin.CuoiThang;

/// <summary>
/// Cuối tháng, bước 1–2 (A22): mỗi chuyên viên một dòng, đã kiểm kê chưa, đối chiếu tháng đang ở bước nào. Bấm một dòng mở bản đối chiếu.
/// Tổng hợp làm; Giám sát, Trưởng phòng xem trong phạm vi ScopeService.
/// </summary>
public class IndexModel(SettlementService settlement, ScopeService scope, IClock clock) : PageModel
{
    [BindProperty(SupportsGet = true, Name = "thang")] public string? MonthText { get; set; }
    [BindProperty(SupportsGet = true, Name = "phanHieu")] public int? BranchId { get; set; }

    public MonthEndNav Nav { get; private set; } = null!;
    public IReadOnlyList<SettlementRow> Rows { get; private set; } = [];
    public List<Branch> Branches { get; private set; } = [];

    public async Task<IActionResult> OnGetAsync()
    {
        var s = await scope.CurrentAsync();
        if (!MonthEndNav.CanView(s)) return Forbid();
        var (y, m) = MonthEndNav.Parse(MonthText, clock.BusinessDate(clock.UtcNow));
        Nav = new MonthEndNav(1, y, m);
        Branches = await scope.Branches(s).OrderBy(b => b.Name).ToListAsync();
        BranchId = BranchFilter.Resolve(Request, "phanHieu", BranchId, s);
        Rows = await settlement.ListMonthAsync(s, y, m, BranchId);
        return Page();
    }
}
