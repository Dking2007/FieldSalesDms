using FieldSalesDms.Web.Domain;
using FieldSalesDms.Web.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace FieldSalesDms.Web.Pages.Field.Notices;

/// <summary>Chi tiết một thông báo. Mở trang là đã xem (BR-82); bắt buộc mà chưa xác nhận thì có nút "Đã hiểu".</summary>
public class DetailModel(AnnouncementService notices, ScopeService scope) : PageModel
{
    public Announcement Notice { get; private set; } = null!;
    public bool Acknowledged { get; private set; }

    public async Task<IActionResult> OnGetAsync(int id)
    {
        var s = await scope.CurrentAsync();
        if (await notices.GetForRepAsync(s, id) is not { } n) return NotFound();
        await notices.MarkViewedAsync(s, id);
        Notice = n;
        Acknowledged = (await notices.ReadOfAsync(s.UserId, id))?.AcknowledgedAtUtc is not null;
        return Page();
    }

    public async Task<IActionResult> OnPostAsync(int id)
    {
        var error = await notices.AcknowledgeAsync(await scope.CurrentAsync(), id);
        return error is null ? this.Saved("Đã ghi nhận bạn đã hiểu.", null, new { id }) : NotFound();
    }
}
