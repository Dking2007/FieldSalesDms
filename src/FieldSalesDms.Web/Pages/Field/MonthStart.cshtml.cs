using FieldSalesDms.Web.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace FieldSalesDms.Web.Pages.Field;

/// <summary>F0 Đầu tháng (BR-175): tồn chuyển sang, tháng trước của chính chuyên viên, hướng xử lý của phòng. Mở là đã xem; không chặn lập phiếu.</summary>
public class MonthStartModel(MonthStartService monthStart, ScopeService scope) : PageModel
{
    public MonthStartView View { get; private set; } = null!;

    public async Task<IActionResult> OnGetAsync()
    {
        var view = await monthStart.GetAndAckAsync(await scope.CurrentAsync());
        if (view is null) return Redirect("/field");
        View = view;
        return Page();
    }
}
