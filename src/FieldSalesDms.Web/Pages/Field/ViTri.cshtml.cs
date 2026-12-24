using System.Security.Claims;
using FieldSalesDms.Web.Data;
using FieldSalesDms.Web.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;

namespace FieldSalesDms.Web.Pages.Field;

/// <summary>Màn giải thích vị trí (BR-208): lấy vị trí khi nào, ai xem, lưu bao lâu; bấm "Tôi đã hiểu" mới vào được khu điện thoại.</summary>
public class ViTriModel(AppDbContext db, SettingService settings, IClock clock) : PageModel
{
    public int RetentionMonths { get; private set; }
    public int PingMinutes { get; private set; }
    public (TimeOnly From, TimeOnly To) Hours { get; private set; }
    public string Return { get; private set; } = "/field";

    public async Task OnGetAsync(string? @return)
    {
        Return = Safe(@return);
        RetentionMonths = await settings.GetIntAsync("LocationRetentionMonths", 24);
        PingMinutes = await settings.GetIntAsync("LocationPingMinutes", 15);
        Hours = await settings.GetWorkHoursAsync();
    }

    public async Task<IActionResult> OnPostAsync(string? @return)
    {
        var id = Guid.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);
        var version = await settings.GetAsync("LocationNoticeVersion") ?? "1";
        await db.Users.Where(u => u.Id == id).ExecuteUpdateAsync(x => x
            .SetProperty(u => u.LocationNoticeAckVersion, version).SetProperty(u => u.LocationNoticeAckAtUtc, clock.UtcNow));
        return LocalRedirect(Safe(@return));
    }

    /// <summary>Chỉ quay về trang trong khu /field, tránh chuyển hướng ra ngoài.</summary>
    private static string Safe(string? url) =>
        !string.IsNullOrEmpty(url) && url.StartsWith("/field", StringComparison.Ordinal) && !url.StartsWith("//") && !url.Contains('\\') ? url : "/field";
}
