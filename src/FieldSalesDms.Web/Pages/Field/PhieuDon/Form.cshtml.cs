using System.Globalization;
using FieldSalesDms.Web.Domain;
using FieldSalesDms.Web.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;

namespace FieldSalesDms.Web.Pages.Field.PhieuDon;

/// <summary>
/// Phiếu đơn F3 tại một điểm bán (BR-29..38, 90–98, 161, 193, 207, 212). Ba kiểu mở: tại chỗ (mặc định, GPS một lần),
/// nhập bù (?bu=yyyy-MM-ddTHH:mm giờ Việt Nam, không GPS, BR-34) và sửa trước khi chốt (?sua=mã phiếu, BR-56, BR-185).
/// Trang chỉ vẽ form; lưu đi qua visit-form.js → outbox.js → /field/api/visits (BR-185, BR-199).
/// </summary>
public class FormModel(SmartEntryService smart, VisitService visits, DayCloseService dayClose, SettingService settings, ScopeService scope, IClock clock) : PageModel
{
    public static readonly (ProductFeedback Value, string Label)[] FeedbackChoices =
    [
        (ProductFeedback.Interested, "Quan tâm, chưa lấy"),
        (ProductFeedback.TooExpensive, "Chê giá"),
        (ProductFeedback.NotAware, "Chưa biết sản phẩm"),
        (ProductFeedback.NoDemand, "Không có nhu cầu"),
    ];

    public sealed record EditView(int VisitId, VisitResult Result, IReadOnlyDictionary<int, int> Lines, int? ReasonId, string? Note, Guid? PhotoId,
        IReadOnlyDictionary<int, ProductFeedback> Feedback, string? Message);

    public VisitFormModel F { get; private set; } = null!;
    public EntryMode Mode { get; private set; } = EntryMode.OnSite;
    public DateTime? BackfillLocal { get; private set; }
    public EditView? Edit { get; private set; }
    public string? Blocked { get; private set; }
    public int CheckInRadius { get; private set; }
    public int FamiliarRadius { get; private set; }
    public bool RequirePhoto { get; private set; }

    public VisitResult Result => Edit?.Result ?? VisitResult.Sold;
    public bool FeedbackIs(int productId, ProductFeedback value) => Edit is not null && Edit.Feedback.TryGetValue(productId, out var fb) && fb == value;
    public int QuantityOf(int productId) => Edit?.Lines.GetValueOrDefault(productId) ?? 0;

    /// <summary>Tồn còn cho phiếu đang sửa: cộng trả số của chính phiếu (đã trừ trong tồn) để kiểm phía máy đúng như máy chủ.</summary>
    public int HeldFor(ProductChoice p) => p.OnHand + (Edit is { Message: null } ? QuantityOf(p.ProductId) : 0);

    /// <summary>Phần dưới màn "Đã lưu" (htmx/fetch sau khi lưu): số trong ngày, sơ đồ đường đi hôm nay, điểm tiếp theo.</summary>
    public sealed record SavedView(int OutletId, FieldDay Day, IReadOnlyList<DayStop> Route, TodayOutlet? Next, (double Lat, double Lng)? NextAt);

    public async Task<IActionResult> OnGetSavedAsync(int outletId)
    {
        var s = await scope.CurrentAsync();
        var today = clock.BusinessDate(clock.UtcNow);
        var next = await smart.NextPlannedAsync(s, today, outletId);
        (double, double)? at = null;
        if (next is not null && await scope.Outlets(s).AsNoTracking().Where(o => o.Id == next.OutletId && o.Latitude != null && o.Longitude != null)
                .Select(o => new { Lat = o.Latitude!.Value, Lng = o.Longitude!.Value }).FirstOrDefaultAsync() is { } p)
            at = (p.Lat, p.Lng);
        return Partial("_Saved", new SavedView(outletId, await smart.DaySummaryAsync(s, today), await smart.TodayRouteAsync(s, today), next, at));
    }

    public string BackfillUtcIso => BackfillLocal is { } b ? clock.FromLocal(b).ToString("O", CultureInfo.InvariantCulture) : "";

    public async Task<IActionResult> OnGetAsync(int outletId, int? sua, string? bu)
    {
        var s = await scope.CurrentAsync();
        var form = await smart.BuildFormAsync(s, outletId, null, null);
        if (form is null) return NotFound();
        F = form;
        CheckInRadius = await settings.GetIntAsync("CheckInRadiusMeters", 200);
        FamiliarRadius = await settings.GetIntAsync("FamiliarPlaceRadiusMeters", 150);
        RequirePhoto = await settings.GetBoolAsync("RequireVisitPhoto", true);
        var today = clock.BusinessDate(clock.UtcNow);

        if (sua is { } visitId)
        {
            var v = await visits.Query(s).AsNoTracking().Include(x => x.Lines).Include(x => x.Feedback)
                .FirstOrDefaultAsync(x => x.Id == visitId && x.RepId == s.UserId && x.OutletId == outletId && !x.IsCancelled);
            if (v is null) return NotFound();
            Mode = v.EntryMode;
            if (v.NeedsFixReason == NeedsFixReason.DayClosed) Blocked = VisitService.WaitingOffice;
            else if (await dayClose.EnsureRepCanEditAsync(s.UserId, v.BusinessDate) is { } closed) Blocked = closed;
            Edit = new EditView(v.Id, v.Result, v.Lines.ToDictionary(l => l.ProductId, l => l.Quantity), v.NoSaleReasonId, v.Note, v.PhotoId,
                v.Feedback.ToDictionary(f => f.ProductId, f => f.Feedback), v.Status == VisitStatus.NeedsFix ? "Phiếu này cần sửa số bao cho khớp hàng trên tay." : null);
            return Page();
        }

        if (bu is not null)
        {
            if (!DateTime.TryParseExact(bu, "yyyy-MM-dd'T'HH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out var local)) return BadRequest();
            Mode = EntryMode.Backfilled;
            BackfillLocal = local;
            var date = DateOnly.FromDateTime(local);
            var maxDays = await settings.GetIntAsync("BackfillMaxDays", 2);
            if (date < today.AddDays(-maxDays) || date > today) Blocked = VisitService.BackfillWindowError(maxDays);
            else if (await dayClose.IsClosedAsync(s.UserId, date)) Blocked = VisitService.BackfillClosedError(date);
            else if (clock.FromLocal(local) > clock.UtcNow) Blocked = VisitService.FutureVisit;
            return Page();
        }

        if (await dayClose.IsClosedAsync(s.UserId, today)) Blocked = VisitService.ClosedDayError(today);
        return Page();
    }
}
