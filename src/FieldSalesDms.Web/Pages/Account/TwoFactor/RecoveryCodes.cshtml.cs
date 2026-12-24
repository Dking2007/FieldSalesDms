using FieldSalesDms.Web.Domain;
using FieldSalesDms.Web.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace FieldSalesDms.Web.Pages.Account.TwoFactor;

/// <summary>Tạo lại 10 mã dự phòng (mã cũ hết hiệu lực). Chỉ người đã bật hai lớp.</summary>
[Authorize]
public class RecoveryCodesModel(UserManager<AppUser> users, TwoFactorService tfa) : PageModel
{
    public IReadOnlyList<string>? Codes { get; private set; }
    public int Left { get; private set; }

    public async Task<IActionResult> OnGetAsync()
    {
        var user = await users.GetUserAsync(User);
        if (user is null) return Challenge();
        if (!user.TwoFactorEnabled) return RedirectToPage("/Account/TwoFactor/Setup");
        Left = await users.CountRecoveryCodesAsync(user);
        return Page();
    }

    public async Task<IActionResult> OnPostAsync()
    {
        var user = await users.GetUserAsync(User);
        if (user is null) return Challenge();
        if (!user.TwoFactorEnabled) return RedirectToPage("/Account/TwoFactor/Setup");
        Codes = await tfa.NewRecoveryCodesAsync(user);
        return Page();
    }
}
