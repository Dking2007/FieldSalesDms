using FieldSalesDms.Web.Domain;
using FieldSalesDms.Web.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace FieldSalesDms.Web.Pages.Account.TwoFactor;

/// <summary>Bước hai của đăng nhập (BR-205): mã 6 số trên ứng dụng xác thực, hoặc một mã dự phòng.</summary>
[AllowAnonymous]
public class LoginModel(SignInManager<AppUser> signIn) : PageModel
{
    [BindProperty] public string Code { get; set; } = "";
    [BindProperty(SupportsGet = true)] public string? ReturnUrl { get; set; }
    [BindProperty(SupportsGet = true)] public bool Remember { get; set; }
    [BindProperty(SupportsGet = true)] public bool UseRecovery { get; set; }
    public string? Error { get; private set; }

    public async Task<IActionResult> OnGetAsync() =>
        await signIn.GetTwoFactorAuthenticationUserAsync() is null ? RedirectToPage("/Account/Login") : Page();

    public async Task<IActionResult> OnPostAsync()
    {
        if (await signIn.GetTwoFactorAuthenticationUserAsync() is not { } user) return RedirectToPage("/Account/Login");
        var r = UseRecovery
            ? await signIn.TwoFactorRecoveryCodeSignInAsync(TwoFactorService.CleanRecovery(Code))
            : await signIn.TwoFactorAuthenticatorSignInAsync(TwoFactorService.Clean(Code), Remember, rememberClient: false);
        if (r.IsLockedOut) { Error = "Nhập sai nhiều lần, tài khoản tạm khóa 15 phút."; return Page(); }
        if (!r.Succeeded) { Error = "Mã không đúng."; return Page(); }
        if (user.MustChangePassword) return RedirectToPage("/Account/ChangePassword");
        return LocalRedirect(Url.IsLocalUrl(ReturnUrl) ? ReturnUrl! : "/");
    }
}
