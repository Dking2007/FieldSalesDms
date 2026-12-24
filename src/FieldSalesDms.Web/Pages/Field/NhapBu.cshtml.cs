using System.Globalization;
using FieldSalesDms.Web.Domain;
using FieldSalesDms.Web.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace FieldSalesDms.Web.Pages.Field;

/// <summary>
/// Nhập bù (F4, BR-34): chọn ngày (hôm nay và BackfillMaxDays ngày trước, ngày đã chốt thì không chọn được), giờ ghé, điểm bán,
/// rồi mở phiếu đơn ở chế độ nhập bù (không lấy GPS).
/// </summary>
public class NhapBuModel(SmartEntryService smart, DayCloseService dayClose, SettingService settings, ScopeService scope, IClock clock) : PageModel
{
    public sealed record DayChoice(DateOnly Date, string Label, bool Closed);

    [BindProperty(SupportsGet = true, Name = "ngay")] public DateOnly? Day { get; set; }
    [BindProperty(SupportsGet = true, Name = "gio")] public string? Time { get; set; }
    [BindProperty(SupportsGet = true, Name = "q")] public string? Q { get; set; }
    public IReadOnlyList<DayChoice> Days { get; private set; } = [];
    public IReadOnlyList<(int Id, string Name, string Sub)> Outlets { get; private set; } = [];
    public string? Error { get; private set; }

    public string Link(int outletId) => $"/field/phieu-don/{outletId}?bu={Day:yyyy-MM-dd}T{Time}";

    public async Task OnGetAsync()
    {
        var s = await scope.CurrentAsync();
        var now = clock.UtcNow;
        var today = clock.BusinessDate(now);
        var maxDays = await settings.GetIntAsync("BackfillMaxDays", 2);
        var days = new List<DayChoice>();
        for (var i = 0; i <= maxDays; i++)
        {
            var d = today.AddDays(-i);
            days.Add(new DayChoice(d, VisitService.DayLabel(d, today), await dayClose.IsClosedAsync(s.UserId, d)));
        }
        Days = days;
        Day ??= Days.FirstOrDefault(d => !d.Closed)?.Date;
        if (Day is null) { Error = "Các ngày nhập bù được đều đã chốt."; return; }
        if (!Days.Any(d => d.Date == Day && !d.Closed)) { Error = VisitService.BackfillWindowError(maxDays); Day = null; return; }
        if (!TimeOnly.TryParseExact(Time ?? "", "HH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out var t)) t = TimeOnly.FromDateTime(clock.ToLocal(now)).Add(TimeSpan.FromMinutes(-30));
        if (Day == today && clock.FromLocal(Day.Value.ToDateTime(t)) > now) t = TimeOnly.FromDateTime(clock.ToLocal(now));
        Time = t.ToString("HH:mm", CultureInfo.InvariantCulture);

        Outlets = string.IsNullOrWhiteSpace(Q)
            ? (await smart.GetTodayOutletsAsync(s, Day.Value, null, null)).Select(o => (o.OutletId, o.Name, o.ShortAddress)).ToList()
            : (await smart.SearchAsync(s, Q, 30)).Select(o => (o.Id, o.Name, string.IsNullOrWhiteSpace(o.Address) ? o.Commune.Name : o.Address!)).ToList();
    }
}
