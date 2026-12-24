using FieldSalesDms.Web.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace FieldSalesDms.Web.Pages.Admin;

/// <summary>Chỗ giữ cho các mục menu chưa làm. Vào được khi mục đó có trong menu của người đang xem.</summary>
public class SectionModel(PermissionService perms) : PageModel
{
    public NavMenu.Item Item { get; private set; } = null!;

    public async Task<IActionResult> OnGetAsync(string slug)
    {
        if (NavMenu.Find(await perms.MenuAsync(User), slug) is { } item) { Item = item; return Page(); }
        return NavMenu.Exists(slug) ? Forbid() : NotFound();
    }
}
