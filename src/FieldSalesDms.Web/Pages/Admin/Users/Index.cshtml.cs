using FieldSalesDms.Web.Domain;
using FieldSalesDms.Web.Services;
using FieldSalesDms.Web.Services.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace FieldSalesDms.Web.Pages.Admin.Users;

[HasPermission(Perm.UsersManage)]
public class IndexModel(UserAdminService users, ScopeService scope, IClock clock) : PageModel
{
    [BindProperty(SupportsGet = true, Name = "q")] public string? Q { get; set; }
    public PagedList<UserRow> Rows { get; private set; } = null!;

    public async Task OnGetAsync(int p = 1) => Rows = await users.ListAsync(await scope.CurrentAsync(), Q, p);

    public string Seen(DateTime? utc)
    {
        if (utc is null) return "Chưa dùng";
        var (at, today) = (clock.ToLocal(utc.Value), clock.BusinessDate(clock.UtcNow));
        return DateOnly.FromDateTime(at) == today ? at.ToString("HH:mm") + " hôm nay" : at.ToString("dd/MM/yyyy");
    }
}
