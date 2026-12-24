using FieldSalesDms.Web.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace FieldSalesDms.Web.Pages.Field.LichSu;

/// <summary>Chi tiết phiếu nhận của chính chuyên viên trong Lịch sử: hủy được trước khi chốt ngày nếu hàng chưa bán (BR-28, BR-56).</summary>
public class ReceiptModel(StockService stock, DayCloseService dayClose, ScopeService scope, IClock clock) : PageModel
{
    public ReceiptSummary R { get; private set; } = null!;
    public bool DayClosed { get; private set; }
    public string? Error { get; private set; }

    public async Task<IActionResult> OnGetAsync(int id) => await LoadAsync(id) ? Page() : NotFound();

    public async Task<IActionResult> OnPostCancelAsync(int id, string? reason)
    {
        var s = await scope.CurrentAsync();
        if (!await LoadAsync(id)) return NotFound();
        var r = await stock.CancelReceiptAsync(s, id, reason);
        if (r.Ok) return Redirect("/field/lich-su?xong=huy");
        Error = r.Error;
        return Page();
    }

    private async Task<bool> LoadAsync(int id)
    {
        var s = await scope.CurrentAsync();
        if (await stock.ReceiptAsync(s, id) is not { } r || r.RepId != s.UserId) return false;
        R = r;
        DayClosed = await dayClose.IsClosedAsync(s.UserId, clock.BusinessDate(r.ReceivedAtUtc));
        return true;
    }
}
