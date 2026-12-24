using FieldSalesDms.Web.Domain;
using FieldSalesDms.Web.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace FieldSalesDms.Web.Pages.Field.PhieuDon;

/// <summary>Chọn điểm bán để lập phiếu đơn: danh sách nên ghé hôm nay (BR-91) và tìm không dấu theo tên, chủ, số điện thoại (BR-92).</summary>
public class IndexModel(SmartEntryService smart, ScopeService scope, IClock clock) : PageModel
{
    [BindProperty(SupportsGet = true)] public string? Q { get; set; }
    public IReadOnlyList<TodayOutlet> Today { get; private set; } = [];
    public IReadOnlyList<Outlet> Found { get; private set; } = [];

    public async Task<IActionResult> OnGetAsync(int? diem)
    {
        if (diem is { } id) return Redirect(FieldLinks.NewVisit(id));
        var s = await scope.CurrentAsync();
        if (!string.IsNullOrWhiteSpace(Q)) Found = await smart.SearchAsync(s, Q, 30);
        else Today = await smart.GetTodayOutletsAsync(s, clock.BusinessDate(clock.UtcNow), null, null);
        return Page();
    }
}
