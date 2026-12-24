using FieldSalesDms.Web.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace FieldSalesDms.Web.Pages.Field.Stock;

/// <summary>Hàng trên tay của chính chuyên viên (BR-21): một con số tổng, từng sản phẩm kèm cảnh báo (BR-27) và số nên nhập thêm (BR-211), phiếu nhận 7 ngày.</summary>
public class IndexModel(StockService stock, ScopeService scope, IClock clock) : PageModel
{
    public IReadOnlyList<StockStatusRow> Rows { get; private set; } = [];
    public RestockPlan Plan { get; private set; } = null!;
    public List<ReceiptSummary> Recent { get; private set; } = [];
    public ReceiptSummary? JustSaved { get; private set; }
    public int Total => Rows.Sum(r => r.OnHand);
    public int SuggestTotal => Rows.Sum(r => r.SuggestQty);

    public async Task OnGetAsync([FromQuery(Name = "vua-nhan")] int? justSaved)
    {
        var s = await scope.CurrentAsync();
        Rows = await stock.GetStockStatusAsync(s.UserId);
        Plan = await stock.SuggestRestockAsync(s.UserId);
        Recent = await stock.RecentReceiptsForRepAsync(s, s.UserId);
        if (justSaved is { } id)
        {
            JustSaved = Recent.FirstOrDefault(r => r.Id == id) ?? await stock.ReceiptAsync(s, id);
            if (JustSaved?.RepId != s.UserId) JustSaved = null;
        }
    }

    /// <summary>"Hôm nay 11:30", "Hôm qua 07:05" hoặc "13/12 07:05".</summary>
    public string When(DateTime utc)
    {
        var (local, day, today) = (clock.ToLocal(utc), clock.BusinessDate(utc), clock.BusinessDate(clock.UtcNow));
        var prefix = day == today ? "Hôm nay" : day == today.AddDays(-1) ? "Hôm qua" : local.ToString("dd/MM");
        return $"{prefix} {local:HH:mm}";
    }
}
