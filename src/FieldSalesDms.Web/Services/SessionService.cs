using System.Text.Json;
using FieldSalesDms.Web.Data;
using FieldSalesDms.Web.Domain;
using Microsoft.EntityFrameworkCore;

namespace FieldSalesDms.Web.Services;

public record SessionRow(Guid Id, string Device, DateTime CreatedAtUtc, DateTime LastSeenAtUtc, bool Current);

/// <summary>
/// Máy đang đăng nhập (BR-203): ai cũng xem và đăng xuất được máy của mình; người quản lý tài khoản (Giám sát với người trong phân hiệu,
/// Trưởng phòng với mọi người) xem và đăng xuất máy của người khác. Mỗi lần đăng xuất từ xa ghi nhật ký.
/// </summary>
public class SessionService(AppDbContext db, UserAdminService accounts, IClock clock, TimeProvider time)
{
    /// <summary>Mã phiên của máy đang gửi yêu cầu, do <see cref="DbTicketStore"/> ghi vào HttpContext.Items khi đọc phiên.</summary>
    public const string CurrentItem = "bs.session";

    public static string? CurrentKey(HttpContext ctx) => ctx.Items[CurrentItem] as string;

    private async Task<bool> CanSeeAsync(UserScope s, Guid userId) =>
        userId == s.UserId || (s.Can(Perm.UsersManage) && await accounts.FindAsync(s, userId) is not null);

    /// <summary>Phiên còn hiệu lực của một người; null khi không được xem.</summary>
    public async Task<List<SessionRow>?> ListAsync(UserScope s, Guid userId, string? currentKey = null)
    {
        if (!await CanSeeAsync(s, userId)) return null;
        var now = time.GetUtcNow().UtcDateTime;
        var rows = await db.UserSessions.AsNoTracking()
            .Where(x => x.UserId == userId && x.RevokedAtUtc == null && x.ExpiresAtUtc > now)
            .OrderByDescending(x => x.LastSeenAtUtc)
            .Select(x => new { x.Id, x.DeviceLabel, x.CreatedAtUtc, x.LastSeenAtUtc }).ToListAsync();
        var current = Guid.TryParseExact(currentKey, "N", out var c) ? c : Guid.Empty;
        return rows.Select(x => new SessionRow(x.Id, x.DeviceLabel, x.CreatedAtUtc, x.LastSeenAtUtc, x.Id == current)).ToList();
    }

    /// <summary>Đăng xuất một máy. false khi không thấy phiên hoặc không có quyền (trang trả 404).</summary>
    public async Task<bool> RevokeAsync(UserScope s, Guid sessionId)
    {
        var session = await db.UserSessions.SingleOrDefaultAsync(x => x.Id == sessionId && x.RevokedAtUtc == null);
        if (session is null || !await CanSeeAsync(s, session.UserId)) return false;
        (session.RevokedAtUtc, session.RevokedById) = (clock.UtcNow, s.UserId);
        Log(s, session.UserId, sessionId.ToString(), $"Đăng xuất máy {session.DeviceLabel}", session.DeviceLabel);
        await db.SaveChangesAsync();
        return true;
    }

    /// <summary>Thu hồi mọi phiên còn mở của một người (gọi khi khóa tài khoản, cấp mật khẩu tạm, đổi vai trò).</summary>
    public static Task RevokeAllQuietlyAsync(AppDbContext db, Guid userId, Guid byId, DateTime now) =>
        db.UserSessions.Where(x => x.UserId == userId && x.RevokedAtUtc == null)
            .ExecuteUpdateAsync(x => x.SetProperty(u => u.RevokedAtUtc, now).SetProperty(u => u.RevokedById, byId));

    /// <summary>Phiên đã đóng hoặc hết hạn quá bấy nhiêu ngày thì xóa khỏi bảng (lần đăng xuất từ xa vẫn còn trong nhật ký).</summary>
    public const int KeepClosedDays = 30;
    /// <summary>Phiên không dùng quá bấy nhiêu ngày thì chắc chắn đã hết hiệu lực (ReauthIdleDays nhỏ hơn nhiều), xóa luôn.</summary>
    public const int KeepIdleDays = 60;

    /// <summary>Dọn bảng UserSessions (gọi trong job đêm KpiJob). Giờ theo đồng hồ hệ thống như hạn cookie. Trả số dòng đã xóa.</summary>
    public static Task<int> PurgeOldAsync(AppDbContext db, DateTime nowUtc, CancellationToken ct = default)
    {
        var closed = nowUtc.AddDays(-KeepClosedDays);
        var idle = nowUtc.AddDays(-KeepIdleDays);
        return db.UserSessions
            .Where(x => (x.RevokedAtUtc != null && x.RevokedAtUtc < closed) || x.ExpiresAtUtc < closed || x.LastSeenAtUtc < idle)
            .ExecuteDeleteAsync(ct);
    }

    private void Log(UserScope s, Guid ownerId, string key, string reason, string? device) =>
        db.AuditLogs.Add(new AuditLog
        {
            AtUtc = clock.UtcNow, UserId = s.UserId, Entity = "UserSession", Key = key, Action = AuditAction.Update, Reason = reason,
            NewValues = JsonSerializer.Serialize(new { UserId = ownerId, DeviceLabel = device ?? "Mọi máy" }), // giờ đăng xuất là giờ của dòng nhật ký
        });
}
