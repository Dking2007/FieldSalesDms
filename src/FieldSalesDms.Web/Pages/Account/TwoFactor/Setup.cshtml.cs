using FieldSalesDms.Web.Domain;
using FieldSalesDms.Web.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace FieldSalesDms.Web.Pages.Account.TwoFactor;

/// <summary>Bật xác thực hai lớp (BR-205): quét mã QR hoặc gõ khóa vào ứng dụng xác thực, nhập mã 6 số, nhận 10 mã dự phòng.</summary>
[Authorize]
public class SetupModel(UserManager<AppUser> users, SignInManager<AppUser> signIn, TwoFactorService tfa) : PageModel
{
    [BindProperty] public string Code { get; set; } = "";
    public string Key { get; private set; } = "";
    public string Uri { get; private set; } = "";
    public string QrSvg { get; private set; } = "";
    public bool Required { get; private set; }
    public bool AlreadyOn { get; private set; }
    public string? Error { get; private set; }
    public IReadOnlyList<string>? RecoveryCodes { get; private set; }

    private async Task<AppUser?> Load()
    {
        var user = await users.GetUserAsync(User);
        if (user is null) return null;
        Required = TwoFactorService.Required(User);
        AlreadyOn = user.TwoFactorEnabled;
        var (key, created) = await tfa.KeyAsync(user);
        if (created) await signIn.RefreshSignInAsync(user); // tạo khóa làm đổi security stamp; giữ phiên đang đăng nhập
        (Key, Uri) = (TwoFactorService.Grouped(key), TwoFactorService.OtpAuthUri(key, user.UserName!));
        QrSvg = TwoFactorService.QrSvg(Uri);
        return user;
    }

    public async Task<IActionResult> OnGetAsync() => await Load() is null ? Challenge() : Page();

    public async Task<IActionResult> OnPostAsync()
    {
        var user = await Load();
        if (user is null) return Challenge();
        if (AlreadyOn) return Page();
        RecoveryCodes = await tfa.EnableAsync(user, Code);
        if (RecoveryCodes is null) { Error = "Mã không đúng. Xem lại giờ trên điện thoại và nhập mã đang hiện."; return Page(); }
        AlreadyOn = true;
        await signIn.RefreshSignInAsync(user); // thêm dấu đã bật hai lớp vào phiên
        return Page();
    }
}
