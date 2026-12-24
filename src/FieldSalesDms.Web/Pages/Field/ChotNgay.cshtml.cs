using FieldSalesDms.Web.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace FieldSalesDms.Web.Pages.Field;

/// <summary>Chốt ngày (F5, BR-40): tóm tắt ngày, ký tay, Xác nhận. Máy còn phiếu chờ gửi thì khóa nút và máy chủ chặn lần nữa (BR-185).</summary>
public class ChotNgayModel(DayCloseService dayClose, ScopeService scope, IClock clock) : PageModel
{
    [BindProperty(SupportsGet = true, Name = "ngay")] public DateOnly? Day { get; set; }
    [BindProperty] public string? Signature { get; set; }
    [BindProperty] public int Pending { get; set; }
    /// <summary>Tọa độ dạng chữ: form đọc số theo kiểu Việt Nam nên "21.85" sẽ thành 2185.</summary>
    [BindProperty] public string? Lat { get; set; }
    [BindProperty] public string? Lng { get; set; }
    [BindProperty] public string? Acc { get; set; }

    public DayCloseSummary S { get; private set; } = null!;
    public DateOnly Today { get; private set; }
    public string? Error { get; private set; }

    public async Task OnGetAsync() => await LoadAsync();

    public async Task<IActionResult> OnPostAsync()
    {
        var s = await scope.CurrentAsync();
        var date = Day ?? clock.BusinessDate(clock.UtcNow);
        var (lat, lng, err) = GeoPoint.Parse(Lat, Lng);
        double? acc = double.TryParse(Acc, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var a) ? a : null;
        Error = await dayClose.CloseAsync(s, new DayCloseInput(date, Signature, Pending, err is null ? lat : null, err is null ? lng : null, acc));
        if (Error is null) return Redirect($"/field/chot-ngay?ngay={date:yyyy-MM-dd}");
        await LoadAsync();
        return Page();
    }

    private async Task LoadAsync()
    {
        var s = await scope.CurrentAsync();
        Today = clock.BusinessDate(clock.UtcNow);
        Day ??= Today;
        S = await dayClose.GetSummaryAsync(s.UserId, Day.Value);
    }
}
