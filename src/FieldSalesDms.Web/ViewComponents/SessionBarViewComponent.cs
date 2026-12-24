using FieldSalesDms.Web.Domain;
using FieldSalesDms.Web.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Caching.Memory;

namespace FieldSalesDms.Web.ViewComponents;

/// <summary>Thanh phiên trên cùng mọi màn văn phòng (BR-176).</summary>
public sealed record SessionBarModel(string Title, SessionStatus Status, int WorkingDayIndex, int WorkingDayTotal, int SoldQty, int? SoldQtyLastYearSameDay,
    decimal? PctVsLastYear, string Href, string? ClosingNote)
{
    public string StatusText => SessionLabels.Status(Status);
    public decimal ElapsedPct => WorkingDayTotal == 0 ? 0 : Math.Round(100m * WorkingDayIndex / WorkingDayTotal, 0);

    /// <summary>"+4%", "−2,5%"; chưa có số năm trước thì câu báo (BR-183).</summary>
    public string Compare => PctVsLastYear is { } p ? $"{(p >= 0 ? "+" : "−")}{Math.Abs(p).ToString("0.#", Vi)}% so cùng kỳ" : "Chưa đủ 1 năm dữ liệu để so cùng kỳ";

    private static readonly System.Globalization.CultureInfo Vi = new("vi-VN");
}

/// <summary>
/// Gọi EnsureCurrentAsync (bắt kịp lười khi job 00:00 chưa chạy), tính số theo phạm vi người xem (ScopeService). Nhớ 60 giây:
/// trạng thái phiên theo ngày nghiệp vụ, số liệu theo (ngày, danh sách phân hiệu được thấy). Không hiện cho chuyên viên hay khi chưa đăng nhập.
/// </summary>
public sealed class SessionBarViewComponent(MonthSessionService sessions, SessionStockService stock, ScopeService scope, IMemoryCache cache, IClock clock) : ViewComponent
{
    public const string Href = "/admin/phien-thang";
    private static readonly TimeSpan Ttl = TimeSpan.FromSeconds(60);

    private sealed record State(int Year, int Month, SessionStatus Status, SessionStatus? PrevStatus);

    public async Task<IViewComponentResult> InvokeAsync()
    {
        if (User.Identity?.IsAuthenticated != true || User.IsInRole(AppRoles.Rep)) return Content("");
        var s = await scope.CurrentAsync();
        var today = clock.BusinessDate(clock.UtcNow);
        var state = await cache.GetOrCreateAsync($"sessbar:state:{today:yyyyMMdd}", async e =>
        {
            e.AbsoluteExpirationRelativeToNow = Ttl;
            var cur = await sessions.EnsureCurrentAsync();
            var (py, pm) = MonthSessionService.Prev(cur.Year, cur.Month);
            var prev = await sessions.GetAsync(py, pm);
            return new State(cur.Year, cur.Month, cur.Status, prev?.Status);
        });
        var branches = s.BranchIds is null ? "all" : string.Join(",", s.BranchIds.Order());
        var sum = await cache.GetOrCreateAsync($"sessbar:sum:{today:yyyyMMdd}:{branches}", async e =>
        {
            e.AbsoluteExpirationRelativeToNow = Ttl;
            return await stock.SummaryAsync(s, state!.Year, state.Month, today);
        });
        var (py2, pm2) = MonthSessionService.Prev(state!.Year, state.Month);
        var note = state.PrevStatus == SessionStatus.Closing ? $"Phiên {pm2}/{py2}: {SessionLabels.Status(SessionStatus.Closing)}" : null;
        return View(new SessionBarModel(SessionLabels.Title(state.Year, state.Month), state.Status, sum!.WorkingDayIndex, sum.WorkingDayTotal, sum.SoldQty,
            sum.SoldQtyLastYearSameDay, sum.PctVsLastYear, Href, note));
    }
}
