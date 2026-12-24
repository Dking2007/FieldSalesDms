using FieldSalesDms.Web.Domain;
using FieldSalesDms.Web.Services;
using FieldSalesDms.Web.Services.Lifecycle;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;

namespace FieldSalesDms.Web.Pages.Field.DiemBan;

/// <summary>
/// Thẻ điểm bán (F8): liên hệ, lần ghé gần nhất, ước hàng còn ở điểm và nên mang gì (BR-36, BR-212), các lần mua gần đây, giấy phép bán lẻ, nút Lập phiếu.
/// Số bao các lần mua cộng từ phiếu đơn đã vào sổ qua <see cref="ChainFacts.Sales"/>, cùng nguồn với văn phòng (BR-222).
/// </summary>
public class DetailModel(OutletService outlets, SmartEntryService smart, ChainFacts chain, ScopeService scope, IClock clock) : PageModel
{
    public const int PurchaseBars = 4;

    public Outlet O { get; private set; } = null!;
    public ShopStockEstimate? Estimate { get; private set; }
    public string? Usual { get; private set; }
    public int? DaysSinceVisit { get; private set; }
    public DateOnly Today { get; private set; }
    /// <summary>Tối đa 4 ngày mua gần nhất, cũ trước: ngày và tổng số bao.</summary>
    public IReadOnlyList<(DateOnly Date, int Qty)> Purchases { get; private set; } = [];
    /// <summary>Đã quá chu kỳ lấy hàng quen mà chưa lấy lại.</summary>
    public bool OverdueBuy => O.OrderCycleDays is { } c && Purchases.Count > 0 && Today.DayNumber - Purchases[^1].Date.DayNumber > c;

    public async Task<IActionResult> OnGetAsync(int id)
    {
        var s = await scope.CurrentAsync();
        if (await outlets.FindAsync(s, id) is not { } o) return NotFound();
        O = o;
        Estimate = await smart.EstimateShopStockAsync(s, id);
        var usual = await smart.GetUsualQuantitiesAsync(s, id);
        if (usual.Count > 0)
        {
            var names = (await smart.GetProductChoicesAsync(s, id)).ToDictionary(p => p.ProductId, p => p.Name);
            Usual = string.Join(", ", usual.Where(u => names.ContainsKey(u.Key)).Select(u => $"{names[u.Key]} {u.Value:N0}"));
        }
        Today = clock.BusinessDate(clock.UtcNow);
        if (o.LastVisitAtUtc is { } last) DaysSinceVisit = Today.DayNumber - clock.BusinessDate(last).DayNumber;
        Purchases = (await chain.Sales(s).Where(f => f.OutletId == id).GroupBy(f => f.Date).Select(g => new { Date = g.Key, Qty = g.Sum(f => f.Qty) })
            .OrderByDescending(x => x.Date).Take(PurchaseBars).ToListAsync()).OrderBy(x => x.Date).Select(x => (x.Date, x.Qty)).ToList();
        return Page();
    }

    /// <summary>Câu ước hàng còn ở điểm (BR-212).</summary>
    public static string EstimateText(ShopStockEstimate e) =>
        e.AskWhy ? "Quá lâu chưa lấy hàng, có thể đang lấy hàng nơi khác: hỏi lý do."
        : e.LeftApprox is { } left ? $"Ước còn khoảng {left:N0} bao từ lần lấy trước."
        : "Chắc đã hết hàng, nên chào ngay.";

    /// <summary>Giấy phép bán lẻ: chữ hiện và có cần lưu ý không (hết hạn hoặc còn ≤ 30 ngày như nhãn "Giấy phép" của văn phòng).</summary>
    public static (string Text, bool Warn) LicenseText(string? number, DateOnly? expiry, DateOnly today) =>
        string.IsNullOrWhiteSpace(number) ? ("Chưa có", true)
        : expiry is not { } e ? ("Có, chưa ghi hạn", false)
        : e < today ? ($"Hết hạn từ {e:dd/MM/yyyy}", true)
        : e.DayNumber - today.DayNumber <= OutletLabelRules.LicenseWarnDays ? ($"Sắp hết hạn, {e:dd/MM/yyyy}", true)
        : ($"Còn đến {e:MM/yyyy}", false);
}
