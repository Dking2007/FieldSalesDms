using FieldSalesDms.Web.Services;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace FieldSalesDms.Web.Pages.Field.LichSu;

/// <summary>Lịch sử (F9): phiếu đơn và phiếu nhận 7 ngày gần nhất, nhóm theo ngày; phiếu còn trong máy chưa gửi do outbox.js chèn vào.</summary>
public class IndexModel(VisitService visits, StockService stock, ScopeService scope, IClock clock) : PageModel
{
    public const int Days = 7;
    public sealed record Entry(DateTime AtUtc, DateOnly Date, RepVisitItem? Visit, ReceiptSummary? Receipt);

    public DateOnly Today { get; private set; }
    public IReadOnlyList<IGrouping<DateOnly, Entry>> Groups { get; private set; } = [];
    public string? Done { get; private set; }

    public async Task OnGetAsync(string? xong)
    {
        var s = await scope.CurrentAsync();
        Today = clock.BusinessDate(clock.UtcNow);
        Done = xong switch { "huy" => "Đã hủy phiếu.", "sua" => "Đã sửa phiếu.", _ => null };
        var list = (await visits.RecentForRepAsync(s, Days)).Select(v => new Entry(v.VisitedAtUtc, v.BusinessDate, v, null))
            .Concat((await stock.RecentReceiptsForRepAsync(s, s.UserId, Days)).Select(r => new Entry(r.ReceivedAtUtc, clock.BusinessDate(r.ReceivedAtUtc), null, r)));
        Groups = list.OrderByDescending(e => e.AtUtc).GroupBy(e => e.Date).OrderByDescending(g => g.Key).ToList();
    }
}
