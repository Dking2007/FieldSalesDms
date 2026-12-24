using FieldSalesDms.Web.Domain;
using FieldSalesDms.Web.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;

namespace FieldSalesDms.Web.Pages.Field.DiemBan;

/// <summary>
/// Thêm điểm bán (F8): bước 1 số điện thoại (trùng thì gợi ý điểm đã có, BR-96); bước 2 tên, chủ, xã và loại chọn sẵn (BR-96, 98),
/// GPS lấy một lần, ảnh mặt tiền, chủ điểm đồng ý (BR-207). Lưu qua outlet-form.js → outbox.js → /field/api/outlets.
/// </summary>
public class MoiModel(OutletService outlets, ScopeService scope, IClock clock) : PageModel
{
    public static readonly (OutletType Type, string Label)[] Types =
        [(OutletType.Grocery, "Tạp hóa"), (OutletType.Store, "Cửa hàng"), (OutletType.Wholesaler2, "Đại lý cấp 2")];

    public IReadOnlyList<(int Id, string Name)> Communes { get; private set; } = [];
    public int? CommuneId { get; private set; }
    public OutletType Type { get; private set; } = OutletType.Grocery;
    public string? Lat { get; private set; }
    public string? Lng { get; private set; }

    public async Task OnGetAsync(string? lat, string? lng)
    {
        var s = await scope.CurrentAsync();
        var (c, t) = await outlets.GetNewOutletDefaultsAsync(s, clock.BusinessDate(clock.UtcNow));
        (CommuneId, Type) = (c, t ?? OutletType.Grocery);
        Communes = (await scope.Communes(s).AsNoTracking().OrderBy(x => x.Name).Select(x => new { x.Id, x.Name }).ToListAsync()).Select(x => (x.Id, x.Name)).ToList();
        var (la, ln, error) = GeoPoint.Parse(lat, lng);
        if (error is null && la is not null && ln is not null) (Lat, Lng) = (lat, lng);
    }

    /// <summary>Gợi ý khi số điện thoại đã có (htmx, BR-96). Số của điểm ngoài phạm vi thì không hiện tên (BR-50).</summary>
    public async Task<IActionResult> OnGetPhoneAsync(string? phone)
    {
        var s = await scope.CurrentAsync();
        if (PhoneNumber.Normalize(phone) is null)
            return Content(string.IsNullOrWhiteSpace(phone) || phone.Count(char.IsAsciiDigit) < 10 ? "" : $"<p class=\"f-err\">{OutletService.RepBadPhone}</p>", "text/html");
        var r = await outlets.FindByPhoneAsync(s, phone);
        if (r.OwnOutletId is { } id)
            return Content($"<div class=\"f-alert\">{Esc(OutletService.PhoneTaken(r.OwnOutletName!))}. <a href=\"{FieldLinks.NewVisit(id)}\">Lập phiếu ở điểm này</a></div>", "text/html");
        return Content(r.ExistsOutsideScope ? $"<div class=\"f-alert\">{OutletService.PhoneElsewhere}.</div>" : "<p class=\"f-ok\">Số này chưa có điểm bán nào.</p>", "text/html");
    }

    private static string Esc(string t) => t.Replace("&", "&amp;").Replace("<", "&lt;").Replace(">", "&gt;").Replace("\"", "&quot;");
}
