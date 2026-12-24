using FieldSalesDms.Web.Domain;
using FieldSalesDms.Web.Services;
using FieldSalesDms.Web.Services.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace FieldSalesDms.Web.Pages.Admin.Outlets;

/// <summary>A19 Đề xuất sửa (BR-57): bảng cũ / mới / hiện tại; Duyệt hoặc Từ chối (bắt buộc lý do). Thông tin đã đổi sau đề xuất thì phải bấm "Vẫn duyệt".</summary>
[HasPermission(Perm.OutletsVerify)]
public class RequestsModel(OutletVerificationService verify, ScopeService scope) : PageModel
{
    public IReadOnlyList<ChangeRequestView> Rows { get; private set; } = [];
    public IReadOnlyList<NavMenu.Item> Tabs { get; private set; } = [];
    public (int Id, string Message)? Error { get; private set; }
    public string? Done { get; private set; }

    public async Task OnGetAsync() => await LoadAsync(await scope.CurrentAsync());

    public async Task<IActionResult> OnPostApproveAsync(int id, string? note, bool force)
    {
        var s = await scope.CurrentAsync();
        return await After(s, id, await verify.ApproveChangeAsync(s, id, note, force), "Đã duyệt, thông tin điểm bán đã cập nhật.");
    }

    public async Task<IActionResult> OnPostRejectAsync(int id, string? note)
    {
        var s = await scope.CurrentAsync();
        return await After(s, id, await verify.RejectChangeAsync(s, id, note), "Đã từ chối đề xuất.");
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
        Rows = await verify.ListChangeRequestsAsync(s, ChangeRequestKind.Edit);
    }
}
