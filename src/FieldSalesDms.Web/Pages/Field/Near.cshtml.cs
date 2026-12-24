using FieldSalesDms.Web.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace FieldSalesDms.Web.Pages.Field;

/// <summary>Thẻ "Bạn đang ở gần …" (BR-191), htmx tải vào màn Hôm nay sau khi lấy vị trí một lần. Không có tọa độ thì mời thử lại.</summary>
public class NearModel(FamiliarPlaceService places, ScopeService scope) : PageModel
{
    public sealed record Card(NearbyResult? Result, double Lat, double Lng);

    public async Task<IActionResult> OnGetAsync(string? lat, string? lng)
    {
        var (la, ln, error) = GeoPoint.Parse(lat, lng);
        if (error is not null || la is null || ln is null) return Partial("_NearCard", new Card(null, 0, 0));
        var s = await scope.CurrentAsync();
        return Partial("_NearCard", new Card(await places.FindAsync(s, la.Value, ln.Value), la.Value, ln.Value));
    }
}
