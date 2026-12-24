using FieldSalesDms.Web.Domain;
using FieldSalesDms.Web.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace FieldSalesDms.Web.Pages.Field.Notices;

/// <summary>Màn chặn (BR-81): thông báo bắt buộc cũ nhất chưa xác nhận, toàn màn hình, nút to "Đã hiểu". Hết thông báo chờ thì về Hôm nay.</summary>
public class RequiredModel(AnnouncementService notices, ScopeService scope) : PageModel
{
    public Announcement Notice { get; private set; } = null!;
    public int Remaining { get; private set; }

    public async Task<IActionResult> OnGetAsync()
    {
        var s = await scope.CurrentAsync();
        var pending = await notices.PendingAckAsync(s);
        if (pending.Count == 0) return Redirect("/field");
        Notice = pending[0];
        Remaining = pending.Count - 1;
        await notices.MarkViewedAsync(s, Notice.Id);
        return Page();
    }

    public async Task<IActionResult> OnPostAsync(int id)
    {
        var s = await scope.CurrentAsync();
        await notices.AcknowledgeAsync(s, id);
        return await notices.HasPendingAckAsync(s) ? RedirectToPage() : Redirect("/field");
    }
}
