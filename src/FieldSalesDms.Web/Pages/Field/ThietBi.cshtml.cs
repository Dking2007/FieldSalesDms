using FieldSalesDms.Web.Pages;
using FieldSalesDms.Web.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace FieldSalesDms.Web.Pages.Field;

/// <summary>Máy đang đăng nhập của chính chuyên viên (BR-203): mất máy thì đăng xuất máy đó từ máy khác.</summary>
public class ThietBiModel(SessionService sessions, ScopeService scope, IClock clock) : PageModel
{
    public List<SessionRow> Rows { get; private set; } = [];
    public DateTime Local(DateTime utc) => clock.ToLocal(utc);

    public async Task<IActionResult> OnGetAsync()
    {
        var s = await scope.CurrentAsync();
        Rows = await sessions.ListAsync(s, s.UserId, SessionService.CurrentKey(HttpContext)) ?? [];
        return Page();
    }

    public async Task<IActionResult> OnPostRevokeAsync(Guid sessionId)
    {
        if (!await sessions.RevokeAsync(await scope.CurrentAsync(), sessionId)) return NotFound();
        return this.Saved("Đã đăng xuất máy đó.");
    }
}
