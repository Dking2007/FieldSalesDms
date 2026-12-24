using FieldSalesDms.Web.Domain;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace FieldSalesDms.Web.Pages;

/// <summary>Chuyên viên vào khu điện thoại, các vai trò khác vào khu văn phòng.</summary>
public class IndexModel : PageModel
{
    public IActionResult OnGet() => Redirect(User.IsInRole(AppRoles.Rep) ? "/field" : "/admin");
}
