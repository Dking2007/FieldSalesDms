using FieldSalesDms.Web.Domain;
using FieldSalesDms.Web.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace FieldSalesDms.Web.Pages.Field.DiemBan;

/// <summary>Chuyên viên phụ trách báo điểm bán đã đóng cửa (BR-138): ảnh bắt buộc, Giám sát xác nhận ở văn phòng.</summary>
public class CloseModel(OutletService outlets, OutletLifecycleService lifecycle, ScopeService scope) : PageModel
{
    public string OutletName { get; private set; } = "";
    [BindProperty] public Guid? PhotoId { get; set; }
    [BindProperty] public string? Reason { get; set; }
    public string? Error { get; private set; }
    public bool Done { get; private set; }

    public async Task<IActionResult> OnGetAsync(int id)
    {
        var s = await scope.CurrentAsync();
        if (await outlets.FindAsync(s, id) is not { } o || o.LifecycleStage is LifecycleStage.Closed or LifecycleStage.Archived) return NotFound();
        OutletName = o.Name;
        return Page();
    }

    public async Task<IActionResult> OnPostAsync(int id)
    {
        var s = await scope.CurrentAsync();
        if (await outlets.FindAsync(s, id) is not { } o) return NotFound();
        OutletName = o.Name;
        Error = await lifecycle.ReportClosureAsync(s, id, PhotoId, Reason);
        Done = Error is null;
        return Page();
    }
}
