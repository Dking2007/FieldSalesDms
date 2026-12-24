using FieldSalesDms.Web.Domain;
using FieldSalesDms.Web.Services;
using FieldSalesDms.Web.Services.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace FieldSalesDms.Web.Pages.Admin.Outlets;

/// <summary>A19 Báo đóng cửa (BR-138): ảnh chuyên viên chụp, lý do; Xác nhận đóng cửa hoặc Không đồng ý (bắt buộc lý do).</summary>
[HasPermission(Perm.OutletsVerify)]
public class ClosuresModel(OutletLifecycleService lifecycle, ScopeService scope, IClock clock) : PageModel
{
    public IReadOnlyList<ClosureRequest> Rows { get; private set; } = [];
    public IReadOnlyList<NavMenu.Item> Tabs { get; private set; } = [];
    public (int Id, string Message)? Error { get; private set; }
    public string? Done { get; private set; }

    public bool IsOverdue(ClosureRequest r) => r.RequestedAtUtc < clock.UtcNow.AddDays(-OutletVerificationService.OverdueDays);

    public async Task OnGetAsync() => await LoadAsync(await scope.CurrentAsync());

    public async Task<IActionResult> OnPostConfirmAsync(int id, string? note)
    {
        var s = await scope.CurrentAsync();
        return await After(s, id, await lifecycle.ConfirmClosureAsync(s, id, note), "Đã xác nhận đóng cửa.");
    }

    public async Task<IActionResult> OnPostRejectAsync(int id, string? note)
    {
        var s = await scope.CurrentAsync();
        return await After(s, id, await lifecycle.RejectClosureAsync(s, id, note), "Đã ghi không đồng ý, điểm bán giữ nguyên.");
    }

    private async Task<IActionResult> After(UserScope s, int id, string? error, string message)
    {
        if (error is null && Request.Headers["HX-Request"] != "true") return this.Saved(message);
        await LoadAsync(s);
        (Error, Done) = (error is null ? null : (id, error), error is null ? message : null);
        return Page();
    }

    private async Task LoadAsync(UserScope s)
    {
        Tabs = NavMenu.OutletTabsFor(s.Perms);
        // Quá 3 ngày lên đầu (lifecycle §3), rồi cũ trước
        Rows = (await lifecycle.PendingClosuresAsync(s)).OrderByDescending(IsOverdue).ThenBy(r => r.RequestedAtUtc).ToList();
    }
}
