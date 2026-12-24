using FieldSalesDms.Web.Domain;
using FieldSalesDms.Web.Services;
using FieldSalesDms.Web.Services.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace FieldSalesDms.Web.Pages.Admin.Sessions;

/// <summary>Một tuần trong phiên: mỗi ngày làm việc phiếu đơn, sản lượng, phiếu nhận, chuyên viên đã chốt ngày / có hoạt động.</summary>
[HasPermission(Perm.ReportsView)]
public class WeekModel(SessionViewService views, ScopeService scope) : PageModel
{
    [BindProperty(SupportsGet = true)] public int Year { get; set; }
    [BindProperty(SupportsGet = true)] public int Month { get; set; }
    [BindProperty(SupportsGet = true)] public int Week { get; set; }
    public IReadOnlyList<SessionTreeYear> Tree { get; private set; } = [];
    public SessionWeekView View { get; private set; } = null!;

    public async Task<IActionResult> OnGetAsync()
    {
        var s = await scope.CurrentAsync();
        if (s.IsRep) return Forbid();
        if (Month is < 1 or > 12 || Year is < 2000 or > 2100 || SessionViewService.WeeksOf(Year, Month).All(w => w.Week != Week)) return NotFound();
        Tree = await views.TreeAsync(s, Year, Month);
        View = await views.WeekAsync(s, Year, Month, Week);
        return Page();
    }
}
