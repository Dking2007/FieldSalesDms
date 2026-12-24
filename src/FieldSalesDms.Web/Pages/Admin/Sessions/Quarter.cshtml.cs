using FieldSalesDms.Web.Domain;
using FieldSalesDms.Web.Services;
using FieldSalesDms.Web.Services.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace FieldSalesDms.Web.Pages.Admin.Sessions;

/// <summary>Phiên tháng theo quý: ba tháng so cùng kỳ, hướng xử lý đạt / tổng.</summary>
[HasPermission(Perm.ReportsView)]
public class QuarterModel(SessionViewService views, ScopeService scope) : PageModel
{
    [BindProperty(SupportsGet = true)] public int Year { get; set; }
    [BindProperty(SupportsGet = true)] public int Quarter { get; set; }
    public IReadOnlyList<SessionTreeYear> Tree { get; private set; } = [];
    public SessionPeriodView View { get; private set; } = null!;

    public async Task<IActionResult> OnGetAsync()
    {
        var s = await scope.CurrentAsync();
        if (s.IsRep) return Forbid();
        if (Quarter is < 1 or > 4 || Year is < 2000 or > 2100) return NotFound();
        Tree = await views.TreeAsync(s, Year, Quarter * 3 - 2);
        View = await views.QuarterAsync(s, Year, Quarter);
        return Page();
    }
}
