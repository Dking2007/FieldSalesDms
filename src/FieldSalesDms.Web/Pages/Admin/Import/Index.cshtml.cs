using FieldSalesDms.Web.Services;
using Microsoft.AspNetCore.Mvc;

namespace FieldSalesDms.Web.Pages.Admin.Import;

public class IndexModel(DataLoadService load, ScopeService scope, IClock clock, PermissionService perms) : CatalogPageModel(perms)
{
    public IReadOnlyList<LoadStep> Steps { get; private set; } = [];
    public IReadOnlyList<ReadinessItem> Readiness { get; private set; } = [];

    public async Task<IActionResult> OnGetAsync()
    {
        if (!CanEdit) return Forbid();
        var s = await scope.CurrentAsync();
        Steps = DataLoadService.Steps(await load.CountsAsync(s));
        Readiness = DataReadiness.Evaluate(await load.FirstVisitDayAsync(s), clock.BusinessDate(clock.UtcNow));
        return Page();
    }
}
