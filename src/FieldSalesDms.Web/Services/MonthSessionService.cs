using FieldSalesDms.Web.Data;
using FieldSalesDms.Web.Domain;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace FieldSalesDms.Web.Services;

/// <summary>Chữ hiện trên giao diện cho trạng thái phiên (không hiện tên enum).</summary>
public static class SessionLabels
{
    public static string Status(SessionStatus s) => s switch
    {
        SessionStatus.Preparing => "Chuẩn bị",
        SessionStatus.Open => "Đang chạy",
        SessionStatus.Closing => "Đối chiếu tháng",
        _ => "Đã chốt",
    };

    public static string Css(SessionStatus s) => s switch
    {
        SessionStatus.Preparing => "",
        SessionStatus.Open => "info",
        SessionStatus.Closing => "warn",
        _ => "ok",
    };

    public static string Title(int year, int month) => $"Phiên tháng {month}/{year}";
}

/// <summary>
/// Vòng đời phiên tháng (BR-171, 172, 177, 178). Phiên suy ra từ ngày nghiệp vụ, chứng từ không lưu mã phiên.
/// Chuyển trạng thái ở MonthSessionJob (00:00 giờ Việt Nam) và lười ở EnsureCurrentAsync (thanh phiên, trang Hôm nay gọi),
/// nên máy chủ tắt lúc nửa đêm thì lần mở trang đầu tiên vẫn chuyển đúng.
/// </summary>
public partial class MonthSessionService(AppDbContext db, IClock clock, DirectiveMetrics metrics, SessionStockService openings, ReportService reports, ILogger<MonthSessionService> log)
{
    public const string CannotManage = "Chỉ Trưởng phòng chuẩn bị và phát hành được phiên.";
    public const string SessionClosed = "Phiên đã chốt, không sửa được.";
    public const string NotFound = "Không tìm thấy phiên này.";

    /// <summary>Phiên của một ngày nghiệp vụ (BR-171).</summary>
    public static (int Year, int Month) SessionOf(DateOnly businessDate) => (businessDate.Year, businessDate.Month);

    public static (int Year, int Month) Next(int year, int month) => month == 12 ? (year + 1, 1) : (year, month + 1);
    public static (int Year, int Month) Prev(int year, int month) => month == 1 ? (year - 1, 12) : (year, month - 1);

    public DateOnly Today => clock.BusinessDate(clock.UtcNow);

    public Task<MonthSession?> GetAsync(int year, int month, CancellationToken ct = default) =>
        db.MonthSessions.Include(s => s.Directives).FirstOrDefaultAsync(s => s.Year == year && s.Month == month, ct);

    public Task<MonthSession?> FindAsync(int id, CancellationToken ct = default) =>
        db.MonthSessions.Include(s => s.Directives).FirstOrDefaultAsync(s => s.Id == id, ct);

    public async Task<IReadOnlyList<MonthSession>> ListAsync(int year, CancellationToken ct = default) =>
        await db.MonthSessions.AsNoTracking().Where(s => s.Year == year).OrderBy(s => s.Month).ToListAsync(ct);

    /// <summary>
    /// Đưa các phiên về đúng trạng thái theo ngày nghiệp vụ hôm nay. Chạy nhiều lần không đổi gì thêm; hai lượt cùng lúc chỉ tạo một phiên.
    /// (1) phiên của tháng trước còn Đang chạy → Đối chiếu tháng (BR-177); (2) phiên tháng này: chưa có → tạo Đang chạy không hướng xử lý,
    /// Chuẩn bị → Đang chạy (chưa phát hành thì coi như phát hành lúc mở); Đối chiếu tháng khi tháng chưa hết → Đang chạy; (3) không đụng phiên Đã chốt.
    /// </summary>
    public async Task<MonthSession> EnsureCurrentAsync(CancellationToken ct = default)
    {
        for (var attempt = 0; ; attempt++)
        {
            try { return await EnsureOnceAsync(ct); }
            catch (DbUpdateException e) when (attempt < 2 && e.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
            {
                db.ChangeTracker.Clear(); // lượt khác vừa tạo phiên tháng này: đọc lại
            }
        }
    }

    private async Task<MonthSession> EnsureOnceAsync(CancellationToken ct)
    {
        var now = clock.UtcNow;
        var (y, m) = SessionOf(clock.BusinessDate(now));
        // Đường nhanh: phiên tháng này đã chạy và không còn phiên cũ nào chưa chuyển thì không cần khóa
        var known = await db.MonthSessions.FirstOrDefaultAsync(s => s.Year == y && s.Month == m, ct);
        if (known?.Status == SessionStatus.Open && !await db.MonthSessions.AnyAsync(s => s.Status == SessionStatus.Open && (s.Year < y || (s.Year == y && s.Month < m)), ct))
            return known;
        return await InMonthLockAsync(y, m, ct, async () =>
        {
            var stale = await db.MonthSessions.Where(s => s.Status == SessionStatus.Open && (s.Year < y || (s.Year == y && s.Month < m))).ToListAsync(ct);
            foreach (var s in stale) s.Status = SessionStatus.Closing;

            var cur = await db.MonthSessions.FirstOrDefaultAsync(s => s.Year == y && s.Month == m, ct);
            if (cur is null)
            {
                db.MonthSessions.Add(cur = new MonthSession { Year = y, Month = m, Status = SessionStatus.Open, OpenedAtUtc = now, PublishedAtUtc = now, CreatedAtUtc = now });
                log.LogInformation("Tự mở phiên tháng {Month}/{Year} (chưa có ai chuẩn bị)", m, y);
            }
            else if (cur.Status == SessionStatus.Preparing)
            {
                (cur.Status, cur.OpenedAtUtc) = (SessionStatus.Open, now);
                cur.PublishedAtUtc ??= now;
            }
            else if (cur.Status == SessionStatus.Closing)
            {
                cur.Status = SessionStatus.Open; // tháng chưa hết thì chưa vào Đối chiếu tháng
            }
            if (db.ChangeTracker.HasChanges()) await db.SaveChangesAsync(ct);
            return cur;
        });
    }

    /// <summary>
    /// Khóa tạo phiên của một tháng (BR-171): thanh phiên và chốt sổ (đang trong giao dịch của MonthCloseService) có thể cùng tạo một phiên.
    /// Giữ <c>pg_advisory_xact_lock</c> theo tháng tới hết giao dịch rồi mới đọc lại, nên lượt sau thấy phiên lượt trước vừa tạo thay vì lỗi trùng khóa.
    /// Chưa có giao dịch thì mở giao dịch riêng.
    /// </summary>
    private async Task<T> InMonthLockAsync<T>(int year, int month, CancellationToken ct, Func<Task<T>> body)
    {
        var own = db.Database.CurrentTransaction is null;
        await using var tx = own ? await db.Database.BeginTransactionAsync(ct) : null;
        await db.Database.ExecuteSqlRawAsync("SELECT pg_advisory_xact_lock({0})", [MonthLockKey(year, month)], ct);
        var result = await body();
        if (tx is not null) await tx.CommitAsync(ct);
        return result;
    }

    public static long MonthLockKey(int year, int month) => Jobs.JobSchedule.LockKey($"MonthSession:{year:D4}-{month:D2}");

    /// <summary>Tạo phiên tháng kế tiếp ở Chuẩn bị (BR-178: được cả khi phiên hiện tại đang Đối chiếu tháng). Đã có thì trả phiên đó.</summary>
    public async Task<MonthSession> CreateNextAsync(UserScope s, CancellationToken ct = default)
    {
        s.Require(Perm.SessionManage, CannotManage);
        var cur = await EnsureCurrentAsync(ct);
        var (y, m) = Next(cur.Year, cur.Month);
        var next = await GetAsync(y, m, ct);
        if (next is not null) return next;
        db.MonthSessions.Add(next = new MonthSession { Year = y, Month = m, Status = SessionStatus.Preparing, CreatedAtUtc = clock.UtcNow });
        await db.SaveChangesAsync(ct);
        return next;
    }

    /// <summary>Phát hành (BR-172): đặt giờ phát hành; đã qua 00:00 ngày 1 của tháng đó thì chuyển Đang chạy ngay.</summary>
    public async Task<string?> PublishAsync(UserScope s, int sessionId, CancellationToken ct = default)
    {
        if (!s.Can(Perm.SessionManage)) return CannotManage;
        var session = await db.MonthSessions.FirstOrDefaultAsync(x => x.Id == sessionId, ct);
        if (session is null) return NotFound;
        if (session.Status == SessionStatus.Closed) return SessionClosed;
        var now = clock.UtcNow;
        session.PublishedAtUtc ??= now;
        session.OpenedById ??= s.UserId;
        if (session.Status == SessionStatus.Preparing && clock.BusinessDate(now) >= session.FirstDay)
            (session.Status, session.OpenedAtUtc) = (SessionStatus.Open, now);
        await db.SaveChangesAsync(ct);
        return null;
    }
}
