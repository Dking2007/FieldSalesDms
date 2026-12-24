using FieldSalesDms.Web.Domain;
using FieldSalesDms.Web.Services;
using FieldSalesDms.Web.Services.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;

namespace FieldSalesDms.Web.Pages.Admin.Outlets;

/// <summary>
/// A27 hồ sơ điểm bán 360° (BR-140). Ngoài phạm vi → 404. Nút thao tác vòng đời (lưu trữ, khôi phục, mở lại) cần quyền duyệt điểm bán,
/// "Sửa thông tin" cần quyền sửa danh mục; Tổng hợp chỉ xem.
/// </summary>
[HasPermission(Perm.CatalogView)]
public class ProfileModel(OutletProfileService profiles, OutletLifecycleService lifecycle, ScopeService scope) : PageModel
{
    public OutletProfile P { get; private set; } = null!;
    public bool CanAct { get; private set; }
    public bool CanEdit { get; private set; }
    public int? PendingClosureId { get; private set; }
    public string? Error { get; private set; }
    public string? Reason { get; private set; }

    public async Task<IActionResult> OnGetAsync(int id) => await LoadAsync(await scope.CurrentAsync(), id) ? Page() : NotFound();

    public Task<IActionResult> OnPostArchiveAsync(int id, string? reason) => Act(id, reason, "Đã lưu trữ điểm bán.", (s) => lifecycle.ArchiveAsync(s, id, reason));
    public Task<IActionResult> OnPostRestoreAsync(int id, string? reason) => Act(id, reason, "Đã khôi phục điểm bán.", (s) => lifecycle.RestoreAsync(s, id, reason));
    public Task<IActionResult> OnPostReopenAsync(int id, string? reason) => Act(id, reason, "Đã mở lại điểm bán.", (s) => lifecycle.ReopenAsync(s, id, reason));

    private async Task<IActionResult> Act(int id, string? reason, string message, Func<UserScope, Task<string?>> act)
    {
        var s = await scope.CurrentAsync();
        if (!s.Can(Perm.OutletsVerify)) return Forbid();
        var error = await act(s);
        if (error is null) return this.Saved(message, null, new { id });
        if (!await LoadAsync(s, id)) return NotFound();
        (Error, Reason) = (error, reason);
        return Page();
    }

    private async Task<bool> LoadAsync(UserScope s, int id)
    {
        if (await profiles.GetAsync(s, id) is not { } p) return false;
        P = p;
        CanAct = s.Can(Perm.OutletsVerify);
        CanEdit = s.Can(Perm.CatalogEdit);
        PendingClosureId = CanAct ? (await lifecycle.PendingClosuresAsync(s)).FirstOrDefault(r => r.OutletId == id)?.RequestId : null;
        return true;
    }
}
