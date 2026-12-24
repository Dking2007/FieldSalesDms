using System.Security.Claims;
using FieldSalesDms.Web.Domain;
using FieldSalesDms.Web.Services.Archive;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.Extensions.Caching.Memory;

namespace FieldSalesDms.Web.Pages.Account;

public class LogoutModel(SignInManager<AppUser> signIn, IMemoryCache cache) : PageModel
{
    public IActionResult OnGet() => Redirect("/");

    public async Task<IActionResult> OnPostAsync()
    {
        // Gói lưu trữ đang mở: bỏ khóa giữ trong bộ nhớ (BR-165)
        if (Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var id)) ArchiveService.Forget(cache, id);
        await signIn.SignOutAsync();
        return RedirectToPage("/Account/Login");
    }
}
