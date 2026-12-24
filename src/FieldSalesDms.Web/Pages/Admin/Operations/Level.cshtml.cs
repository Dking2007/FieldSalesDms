using FieldSalesDms.Web.Domain;
using FieldSalesDms.Web.Services;
using FieldSalesDms.Web.Services.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace FieldSalesDms.Web.Pages.Admin.Operations;

/// <summary>Điều hành cấp 2–5 (navigation.md §3). Ngoài phạm vi hoặc không có → 404 (BR-53). Cấp 1 nằm ở trang chủ /admin của Trưởng phòng.</summary>
[HasPermission(Perm.ReportsView)]
public class LevelModel(OperationsMap map, ScopeService scope) : PageModel
{
    [FromRoute] public string Level { get; set; } = "";
    [FromRoute] public string Id { get; set; } = "";
    [BindProperty(SupportsGet = true, Name = "ky")] public string? Ky { get; set; }
    [BindProperty(SupportsGet = true, Name = "ngay")] public string? Ngay { get; set; }

    public OperationsMapModel Map { get; private set; } = null!;

    public async Task<IActionResult> OnGetAsync()
    {
        var m = await map.BuildAsync(DrillDownService.FromSlug(Level) ?? DrillLevel.Company, Id, Ky, Ngay, null);
        if (m is null) return NotFound();
        Map = m;
        ViewData[PageChrome.Period] = m.Period;
        ViewData[PageChrome.SubNav] = DashboardModel.OperationsTabs(await scope.CurrentAsync());
        return Page();
    }

    public async Task<IActionResult> OnGetMapAsync()
    {
        var m = await map.BuildAsync(DrillDownService.FromSlug(Level) ?? DrillLevel.Company, Id, Ky, Ngay, null);
        return m is null ? NotFound() : new JsonResult(OperationsMap.Json(m));
    }
}
