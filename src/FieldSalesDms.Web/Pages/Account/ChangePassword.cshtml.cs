using System.ComponentModel.DataAnnotations;
using FieldSalesDms.Web.Domain;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace FieldSalesDms.Web.Pages.Account;

[Authorize]
public class ChangePasswordModel(SignInManager<AppUser> signIn, UserManager<AppUser> users) : PageModel
{
    [BindProperty, DataType(DataType.Password)] public string Current { get; set; } = "";
    [BindProperty, DataType(DataType.Password)] public string New { get; set; } = "";
    [BindProperty, DataType(DataType.Password)] public string Confirm { get; set; } = "";
    public List<string> Errors { get; } = [];

    /// <summary>Lần đầu đăng nhập phải đổi mật khẩu: không hiện nút quay lại.</summary>
    public bool Forced { get; private set; }

    public async Task OnGetAsync() => Forced = (await users.GetUserAsync(User))?.MustChangePassword ?? false;

    public async Task<IActionResult> OnPostAsync()
    {
        var user = await users.GetUserAsync(User);
        if (user is null) return Challenge();
        Forced = user.MustChangePassword;
        if (New != Confirm) { Errors.Add("Hai lần gõ mật khẩu mới không giống nhau."); return Page(); }
        if (New == Current) { Errors.Add("Mật khẩu mới phải khác mật khẩu đang dùng."); return Page(); }

        var r = await users.ChangePasswordAsync(user, Current, New);
        if (!r.Succeeded) { Errors.AddRange(r.Errors.Select(e => e.Description)); return Page(); }

        user.MustChangePassword = false;
        await users.UpdateAsync(user);
        await signIn.RefreshSignInAsync(user);
        return LocalRedirect("/");
    }
}
