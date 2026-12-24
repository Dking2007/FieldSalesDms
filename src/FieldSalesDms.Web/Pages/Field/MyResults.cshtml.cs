using FieldSalesDms.Web.Services;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace FieldSalesDms.Web.Pages.Field;

/// <summary>
/// F15 Kết quả của tôi (BR-118): doanh thu, sản lượng tháng này so với tháng trước và cùng kỳ năm trước tới cùng ngày, số phiếu hôm nay và tuần này.
/// Lấy theo người đăng nhập, không nhận mã chuyên viên khác. Không có điểm KPI, xếp loại, xếp hạng. Không tải thư viện biểu đồ hay bản đồ.
/// </summary>
public class MyResultsModel(ReportService reports, ScopeService scope, IClock clock) : PageModel
{
    public MyResult R { get; private set; } = null!;

    public async Task OnGetAsync()
    {
        var s = await scope.CurrentAsync();
        R = await reports.RepResultAsync(s, clock.BusinessDate(clock.UtcNow));
    }

    /// <summary>"+20%", "−4%", "0%"; tháng so sánh bằng 0 thì null.</summary>
    public static string? Change(decimal now, decimal? before)
    {
        if (before is not { } b || b == 0) return null;
        var p = Math.Round((now - b) * 100m / b, 0, MidpointRounding.AwayFromZero);
        return p > 0 ? $"+{p:0}%" : p < 0 ? $"−{-p:0}%" : "0%";
    }

    public static string Css(decimal now, decimal? before) => before is not { } b || b == 0 || now == b ? "" : now > b ? "up" : "down";
}
