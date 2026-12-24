using FieldSalesDms.Web.Domain;
using FieldSalesDms.Web.Services;
using FieldSalesDms.Web.Services.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace FieldSalesDms.Web.Pages.Admin.Users;

/// <summary>Buổi bàn giao máy tại văn phòng (BR-209).</summary>
[HasPermission(Perm.UsersManage)]
public class HandoverModel(UserAdminService users, ScopeService scope) : PageModel
{
    public AppUser Account { get; private set; } = null!;
    public string? Error { get; private set; }
    [BindProperty] public string? Device { get; set; }
    [BindProperty] public int[] Steps { get; set; } = [];

    public async Task<IActionResult> OnGetAsync(Guid id) => await LoadAsync(id) ? Page() : Forbid();

    public async Task<IActionResult> OnPostAsync(Guid id)
    {
        Error = await users.CompleteHandoverAsync(await scope.CurrentAsync(), id, Device, Steps);
        if (Error is null) return this.Saved("Đã bàn giao máy.", "/Admin/Users/Edit", new { id });
        return await LoadAsync(id) ? Page() : Forbid();
    }

    private async Task<bool> LoadAsync(Guid id)
    {
        if (await users.FindAsync(await scope.CurrentAsync(), id) is not { Role: AppRoles.Rep } found) return false;
        Account = found.User;
        return true;
    }
}
