using FieldSalesDms.Web.Domain;
using FieldSalesDms.Web.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace FieldSalesDms.Web.Pages.Admin.Products.Notices;

/// <summary>Theo dõi một thông báo (BR-82): từng chuyên viên đích đã xem, đã xác nhận lúc nào; người chưa đọc lên đầu, có số điện thoại để gọi. Gỡ thông báo đang hiện.</summary>
public class TrackModel(AnnouncementService notices, ScopeService scope) : PageModel
{
    public AnnouncementTracking T { get; private set; } = null!;

    public async Task<IActionResult> OnGetAsync(int id)
    {
        var s = await scope.CurrentAsync();
        if (!s.Can(Perm.AnnouncementsSend) && !s.Can(Perm.ReportsView)) return Forbid();
        if (await notices.GetTrackingAsync(s, id) is not { } t) return NotFound();
        T = t;
        return Page();
    }

    public async Task<IActionResult> OnPostWithdrawAsync(int id)
    {
        var s = await scope.CurrentAsync();
        if (!s.Can(Perm.AnnouncementsSend)) return Forbid();
        var error = await notices.WithdrawAsync(s, id);
        if (error is null) return this.Saved("Đã gỡ thông báo. Chuyên viên không còn thấy nữa.", null, new { id });
        TempData["Err"] = error;
        return RedirectToPage(new { id });
    }
}
