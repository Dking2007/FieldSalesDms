using System.ComponentModel.DataAnnotations;
using FieldSalesDms.Web.Domain;
using FieldSalesDms.Web.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.AspNetCore.RateLimiting;

namespace FieldSalesDms.Web.Pages.Account;

[AllowAnonymous]
[EnableRateLimiting(LoginRateLimit.Policy)]
public class LoginModel(SignInManager<AppUser> signIn, UserManager<AppUser> users, ILogger<LoginModel> log, IHostEnvironment env, IConfiguration config) : PageModel
{
    [BindProperty, Display(Name = "Số điện thoại")] public string Phone { get; set; } = "";
    [BindProperty, DataType(DataType.Password), Display(Name = "Mật khẩu")] public string Password { get; set; } = "";
    [BindProperty, Display(Name = "Ghi nhớ trên máy này")] public bool Remember { get; set; } = true;
    [BindProperty] public string? ReturnUrl { get; set; }
    public string? Error { get; private set; }
    public const string WrongCredentials = "Số điện thoại hoặc mật khẩu không đúng.";

    public IReadOnlyList<(string Label, string Phone, string Password)> DemoAccounts =>
        PublicDemo.On(env, config) ? PublicDemo.Accounts(config) : [];

    public void OnGet(string? returnUrl) => ReturnUrl = returnUrl;

    public async Task<IActionResult> OnPostAsync()
    {
        var phone = PhoneNumber.Normalize(Phone);
        var user = phone is null ? null : await users.FindByNameAsync(phone);
        // Một câu chung cho sai số và sai mật khẩu, không để lộ số nào có tài khoản (security.md)
        if (user is null || string.IsNullOrEmpty(Password)) { Error = WrongCredentials; Failed(phone ?? "(số không hợp lệ)", "không có tài khoản"); return Page(); }
        if (user.Status is AccountStatus.Locked or AccountStatus.Left)
        {
            // Chỉ báo "đang bị khóa" khi mật khẩu đúng
            Error = await users.CheckPasswordAsync(user, Password) ? "Tài khoản đang bị khóa. Liên hệ Giám sát phân hiệu." : WrongCredentials;
            Failed(phone!, "tài khoản bị khóa");
            return Page();
        }

        var r = await signIn.PasswordSignInAsync(user, Password, Remember, lockoutOnFailure: true);
        if (r.IsLockedOut) { Error = "Nhập sai nhiều lần, tài khoản tạm khóa 15 phút."; Failed(phone!, "tạm khóa vì sai nhiều lần"); return Page(); }
        var skip = TwoFactorService.SkipLoginSteps(env, config);
        // Đã bật hai lớp (BR-205): sang bước nhập mã
        if (r.RequiresTwoFactor && skip) await signIn.SignInAsync(user, Remember); // mật khẩu đã đúng
        else if (r.RequiresTwoFactor) return RedirectToPage("/Account/TwoFactor/Login", new { ReturnUrl, Remember });
        else if (!r.Succeeded) { Error = WrongCredentials; Failed(phone!, "sai mật khẩu"); return Page(); }

        if (user.MustChangePassword && !skip) return RedirectToPage("/Account/ChangePassword");
        return LocalRedirect(Url.IsLocalUrl(ReturnUrl) ? ReturnUrl! : "/");
    }

    /// <summary>Ghi lần đăng nhập không thành công để phát hiện dò mật khẩu; số điện thoại bị che (PhoneMaskingEnricher), không ghi mật khẩu.</summary>
    private void Failed(string phone, string why) => log.LogWarning("Đăng nhập không thành công {Phone}: {Why}", phone, why);
}
