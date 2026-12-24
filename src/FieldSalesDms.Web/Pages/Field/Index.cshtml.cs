using FieldSalesDms.Web.Domain;
using FieldSalesDms.Web.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;

namespace FieldSalesDms.Web.Pages.Field;

/// <summary>
/// Hôm nay (F2): 3 số trong ngày, dải số bao tháng này, hai nút lớn Phiếu đơn và Nhận hàng, danh sách nên ghé (BR-91), nút Chốt ngày hoặc giờ đã chốt.
/// Mở trang thì geo.js lấy vị trí một lần (BR-120) rồi htmx tải lại danh sách kèm khoảng cách.
/// </summary>
public class IndexModel(SmartEntryService smart, VisitService visits, DayCloseService dayClose, AnnouncementService notices, ScopeService scope, IClock clock, ComplianceService compliance, SettlementService settlement, MonthStartService monthStart, ReportService reports) : PageModel
{
    public DateOnly Today { get; private set; }
    public IReadOnlyList<TodayOutlet> Outlets { get; private set; } = [];
    public int VisitedCount { get; private set; }
    public int SoldQty { get; private set; }
    public int HeldQty { get; private set; }
    public DateTime? ClosedAtUtc { get; private set; }
    public int NeedsFixCount { get; private set; }
    public int UnviewedNotices { get; private set; }
    /// <summary>Yêu cầu bổ sung còn phải làm (BR-71), hiện "Cần bổ sung (n)".</summary>
    public int SupplementCount { get; private set; }
    /// <summary>Đối chiếu tháng đang chờ chuyên viên ký (BR-73).</summary>
    public (int Year, int Month)? SettlementToSign { get; private set; }
    /// <summary>Dải tháng: số bao tháng này, tháng trước cùng ngày (cùng nguồn với Kết quả của tôi).</summary>
    public MonthSoFar Month { get; private set; } = null!;

    public async Task<IActionResult> OnGetAsync()
    {
        var s = await scope.CurrentAsync();
        // Lần mở đầu tiên của tháng: thẻ Đầu tháng một lần (BR-175); thông báo bắt buộc (BR-81) đã được MustAckPageFilter đưa lên trước
        if (await monthStart.ShouldShowAsync(s)) return Redirect("/field/dau-thang");
        Today = clock.BusinessDate(clock.UtcNow);
        Outlets = await smart.GetTodayOutletsAsync(s, Today, null, null);
        (VisitedCount, SoldQty, HeldQty) = await smart.DaySummaryAsync(s, Today);
        NeedsFixCount = await visits.Query(s).CountAsync(v => v.RepId == s.UserId && !v.IsCancelled && v.Status == VisitStatus.NeedsFix && v.NeedsFixReason == NeedsFixReason.InsufficientStock);
        ClosedAtUtc = (await dayClose.FindAsync(s.UserId, Today))?.ClosedAtUtc;
        UnviewedNotices = await notices.UnviewedCountAsync(s);
        SupplementCount = await compliance.OpenCountForRepAsync(s);
        SettlementToSign = await settlement.WaitingForRepAsync(s.UserId);
        Month = await reports.RepMonthSoFarAsync(s, Today);
        return Page();
    }

    /// <summary>Danh sách nên ghé cho htmx, sau khi máy lấy được vị trí (lat, lng dạng chữ để không bị đọc theo kiểu số Việt Nam).</summary>
    public async Task<IActionResult> OnGetListAsync(string? lat, string? lng)
    {
        var s = await scope.CurrentAsync();
        var (la, ln, error) = GeoPoint.Parse(lat, lng);
        if (error is not null) (la, ln) = (null, null);
        return Partial("_TodayList", await smart.GetTodayOutletsAsync(s, clock.BusinessDate(clock.UtcNow), la, ln));
    }
}
