using FieldSalesDms.Web.Domain;
using FieldSalesDms.Web.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;

namespace FieldSalesDms.Web.Pages.Field.DiemBan;

/// <summary>Điểm bán của tôi: Nên ghé hôm nay (BR-91), Gần tôi (sau khi lấy vị trí một lần), Tất cả; tìm không dấu (BR-92).</summary>
public class IndexModel(SmartEntryService smart, ScopeService scope, IClock clock) : PageModel
{
    public const int MaxRows = 200;
    [BindProperty(SupportsGet = true)] public string? Q { get; set; }
    [BindProperty(SupportsGet = true, Name = "loc")] public string? Filter { get; set; }
    public IReadOnlyList<(int Id, string Name, string Sub, bool Unverified, Guid? PhotoId)> Rows { get; private set; } = [];
    public IReadOnlyList<TodayOutlet> Today { get; private set; } = [];

    public async Task OnGetAsync()
    {
        var s = await scope.CurrentAsync();
        if (!string.IsNullOrWhiteSpace(Q))
            Rows = (await smart.SearchAsync(s, Q, MaxRows)).Select(o => (o.Id, o.Name, Sub(o.Address, o.Commune.Name, o.Phone), !o.IsVerified, o.FrontPhotoId)).ToList();
        else if (Filter == "tat-ca")
            Rows = (await scope.Outlets(s).AsNoTracking().Where(o => o.LifecycleStage != LifecycleStage.Archived).OrderBy(o => o.Name).Take(MaxRows)
                .Select(o => new { o.Id, o.Name, o.Address, Commune = o.Commune.Name, o.Phone, o.IsVerified, o.FrontPhotoId }).ToListAsync())
                .Select(o => (o.Id, o.Name, Sub(o.Address, o.Commune, o.Phone), !o.IsVerified, o.FrontPhotoId)).ToList();
        else if (Filter != "gan")
            Today = await smart.GetTodayOutletsAsync(s, clock.BusinessDate(clock.UtcNow), null, null);
    }

    /// <summary>Điểm gần vị trí hiện tại (htmx, sau khi geo.js lấy vị trí một lần).</summary>
    public async Task<IActionResult> OnGetNearAsync(string? lat, string? lng)
    {
        var s = await scope.CurrentAsync();
        var (la, ln, error) = GeoPoint.Parse(lat, lng);
        if (error is not null || la is null || ln is null) return Content("<p class=\"f-card muted\">Chưa lấy được vị trí. Ra chỗ thoáng rồi mở lại.</p>", "text/html");
        var list = (await smart.GetTodayOutletsAsync(s, clock.BusinessDate(clock.UtcNow), la, ln)).Where(o => o.Source == TodaySource.Nearby).ToList();
        return Partial("/Pages/Field/_TodayList.cshtml", (IReadOnlyList<TodayOutlet>)list);
    }

    private static string Sub(string? address, string commune, string? phone) =>
        (string.IsNullOrWhiteSpace(address) ? commune : address) + (phone is null ? "" : " · " + PhoneNumber.Format(phone));
}
