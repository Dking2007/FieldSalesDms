using FieldSalesDms.Web.Data;
using FieldSalesDms.Web.Domain;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;

namespace FieldSalesDms.Web.Services;

/// <summary>
/// Kho phiên đăng nhập trong CSDL (BR-203): cookie chỉ còn mã phiên. Vé trả null (phải đăng nhập lại) khi phiên đã bị thu hồi,
/// quá hạn tuyệt đối, hoặc không dùng quá <c>ReauthIdleDays</c> ngày. Lần dùng cuối ghi tối đa 5 phút một lần.
/// Giờ lấy từ TimeProvider (cùng đồng hồ với hạn cookie), không theo ngày nghiệp vụ.
/// </summary>
public sealed class DbTicketStore(IServiceScopeFactory scopes, IDataProtectionProvider dp, TimeProvider time, IHttpContextAccessor http, IMemoryCache cache) : ITicketStore
{
    private static readonly TimeSpan SeenEvery = TimeSpan.FromMinutes(5);
    private readonly IDataProtector _protector = dp.CreateProtector("FieldSalesDms.UserSession.Ticket");

    public async Task<string> StoreAsync(AuthenticationTicket ticket)
    {
        using var scope = scopes.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var now = time.GetUtcNow().UtcDateTime;
        var s = new UserSession
        {
            Id = Guid.NewGuid(),
            UserId = Guid.Parse(ticket.Principal.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)!.Value),
            CreatedAtUtc = now, LastSeenAtUtc = now,
            ExpiresAtUtc = ticket.Properties.ExpiresUtc?.UtcDateTime ?? now.AddDays(30),
            DeviceLabel = DeviceLabels.From(http.HttpContext?.Request.Headers.UserAgent.ToString()),
            Ticket = Protect(ticket),
        };
        db.UserSessions.Add(s);
        await db.SaveChangesAsync();
        // Dọn phiên cũ của chính người này (đã đóng hoặc hết hạn quá 30 ngày) để bảng không phình
        var old = now.AddDays(-30);
        await db.UserSessions.Where(x => x.UserId == s.UserId && (x.ExpiresAtUtc < old || x.RevokedAtUtc < old)).ExecuteDeleteAsync();
        return s.Id.ToString("N");
    }

    public async Task RenewAsync(string key, AuthenticationTicket ticket)
    {
        if (!Guid.TryParseExact(key, "N", out var id)) return;
        using var scope = scopes.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var bytes = Protect(ticket);
        var expires = ticket.Properties.ExpiresUtc?.UtcDateTime ?? time.GetUtcNow().UtcDateTime.AddDays(30);
        await db.UserSessions.Where(s => s.Id == id && s.RevokedAtUtc == null)
            .ExecuteUpdateAsync(x => x.SetProperty(s => s.Ticket, bytes).SetProperty(s => s.ExpiresAtUtc, expires));
    }

    public async Task<AuthenticationTicket?> RetrieveAsync(string key)
    {
        if (!Guid.TryParseExact(key, "N", out var id)) return null;
        using var scope = scopes.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var s = await db.UserSessions.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id);
        var now = time.GetUtcNow().UtcDateTime;
        if (s is null || s.RevokedAtUtc is not null || now >= s.ExpiresAtUtc) return null;
        if (now - s.LastSeenAtUtc > TimeSpan.FromDays(await IdleDaysAsync(scope.ServiceProvider))) return null; // BR-203: hỏi lại mật khẩu
        if (now - s.LastSeenAtUtc >= SeenEvery)
            await db.UserSessions.Where(x => x.Id == id).ExecuteUpdateAsync(x => x.SetProperty(u => u.LastSeenAtUtc, now));
        try
        {
            var ticket = TicketSerializer.Default.Deserialize(_protector.Unprotect(s.Ticket));
            if (ticket is not null && http.HttpContext is { } ctx) ctx.Items[SessionService.CurrentItem] = key; // để trang biết "máy này"
            return ticket;
        }
        catch (System.Security.Cryptography.CryptographicException) { return null; } // khóa Data Protection đã đổi
    }

    /// <summary>Đăng xuất trên chính máy này.</summary>
    public async Task RemoveAsync(string key)
    {
        if (!Guid.TryParseExact(key, "N", out var id)) return;
        using var scope = scopes.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var now = time.GetUtcNow().UtcDateTime;
        await db.UserSessions.Where(s => s.Id == id && s.RevokedAtUtc == null)
            .ExecuteUpdateAsync(x => x.SetProperty(s => s.RevokedAtUtc, now).SetProperty(s => s.RevokedById, s => s.UserId));
    }

    private byte[] Protect(AuthenticationTicket t) => _protector.Protect(TicketSerializer.Default.Serialize(t));

    private Task<int> IdleDaysAsync(IServiceProvider sp) =>
        cache.GetOrCreateAsync("setting:ReauthIdleDays", e =>
        {
            e.AbsoluteExpirationRelativeToNow = TimeSpan.FromMinutes(1);
            return sp.GetRequiredService<SettingService>().GetIntAsync("ReauthIdleDays", 7);
        })!;
}

/// <summary>Tên máy ngắn gọn từ User-Agent để người dùng nhận ra máy của mình.</summary>
public static class DeviceLabels
{
    public static string From(string? ua)
    {
        if (string.IsNullOrWhiteSpace(ua)) return "Máy không rõ";
        var os = ua.Contains("Android", StringComparison.OrdinalIgnoreCase) ? "Android"
            : ua.Contains("iPhone", StringComparison.OrdinalIgnoreCase) ? "iPhone"
            : ua.Contains("iPad", StringComparison.OrdinalIgnoreCase) ? "iPad"
            : ua.Contains("Windows", StringComparison.OrdinalIgnoreCase) ? "Windows"
            : ua.Contains("Mac OS", StringComparison.OrdinalIgnoreCase) ? "Mac"
            : ua.Contains("Linux", StringComparison.OrdinalIgnoreCase) ? "Linux" : "Máy khác";
        var browser = ua.Contains("Edg/", StringComparison.Ordinal) ? "Edge"
            : ua.Contains("Zalo", StringComparison.OrdinalIgnoreCase) ? "Zalo"
            : ua.Contains("CocCoc", StringComparison.OrdinalIgnoreCase) || ua.Contains("coc_coc", StringComparison.OrdinalIgnoreCase) ? "Cốc Cốc"
            : ua.Contains("Firefox/", StringComparison.Ordinal) ? "Firefox"
            : ua.Contains("SamsungBrowser", StringComparison.Ordinal) ? "Samsung Internet"
            : ua.Contains("Chrome/", StringComparison.Ordinal) ? "Chrome"
            : ua.Contains("Safari/", StringComparison.Ordinal) ? "Safari" : "Trình duyệt khác";
        return $"{os} · {browser}";
    }
}
