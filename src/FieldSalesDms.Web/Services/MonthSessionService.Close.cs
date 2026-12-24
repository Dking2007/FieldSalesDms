using FieldSalesDms.Web.Domain;
using Microsoft.EntityFrameworkCore;

namespace FieldSalesDms.Web.Services;

/// <summary>Đóng phiên khi chốt sổ (BR-177), về Đối chiếu tháng khi mở sổ (BR-76). Chạy trong giao dịch chốt sổ của MonthCloseService.</summary>
public partial class MonthSessionService
{
    /// <summary>
    /// Chốt sổ tháng (year, month): đo lần cuối các hướng xử lý, phiên → Đã chốt, tạo Tổng kết phiên, chuyển tồn đầu sang phiên tháng sau (chính thức).
    /// Niêm phong Lưu trữ (BR-164) để M7b nối vào đây.
    /// </summary>
    public async Task OnMonthClosedAsync(int year, int month, CancellationToken ct = default)
    {
        var session = await OrCreateAsync(year, month, ct);
        await RefreshDirectiveActualsAsync(session.Id, MonthClose.LastDay(year, month), ct);
        session = await db.MonthSessions.Include(s => s.Directives).FirstAsync(s => s.Id == session.Id, ct);
        (session.Status, session.ClosedAtUtc) = (SessionStatus.Closed, clock.UtcNow);
        await db.SaveChangesAsync(ct);

        var (ny, nm) = Next(year, month);
        await openings.RefreshOpeningAsync((await OrCreateAsync(ny, nm, ct)).Id, ct);
        session.ReviewJson = await BuildReviewJsonAsync(session, ct); // chốt lại thì tạo bản mới
        await db.SaveChangesAsync(ct);
    }

    /// <summary>Mở sổ: phiên về Đối chiếu tháng (giữ Tổng kết cũ, giao diện ghi "Đang mở sổ lại"), tồn đầu phiên sau về tạm.</summary>
    public async Task OnMonthReopenedAsync(int year, int month, CancellationToken ct = default)
    {
        var session = await OrCreateAsync(year, month, ct);
        (session.Status, session.ClosedAtUtc) = (SessionStatus.Closing, null);
        await db.SaveChangesAsync(ct);
        var (ny, nm) = Next(year, month);
        await openings.RefreshOpeningAsync((await OrCreateAsync(ny, nm, ct)).Id, ct);
    }

    /// <summary>Phiên của tháng; chưa có (tháng trước khi có phiên tháng) thì tạo với trạng thái đúng theo hôm nay.</summary>
    private async Task<MonthSession> OrCreateAsync(int year, int month, CancellationToken ct)
    {
        var s = await db.MonthSessions.FirstOrDefaultAsync(x => x.Year == year && x.Month == month, ct);
        return s ?? await InMonthLockAsync(year, month, ct, () => CreateAsync(year, month, ct));
    }

    /// <summary>Gọi khi đang giữ khóa tháng: đọc lại (lượt khác có thể vừa tạo xong) rồi mới tạo.</summary>
    private async Task<MonthSession> CreateAsync(int year, int month, CancellationToken ct)
    {
        var s = await db.MonthSessions.FirstOrDefaultAsync(x => x.Year == year && x.Month == month, ct);
        if (s is not null) return s;
        var now = clock.UtcNow;
        var today = clock.BusinessDate(now);
        var first = new DateOnly(year, month, 1);
        var status = today < first ? SessionStatus.Preparing : today <= MonthClose.LastDay(year, month) ? SessionStatus.Open : SessionStatus.Closing;
        db.MonthSessions.Add(s = new MonthSession
        {
            Year = year, Month = month, Status = status, CreatedAtUtc = now,
            OpenedAtUtc = status == SessionStatus.Preparing ? null : now, PublishedAtUtc = status == SessionStatus.Preparing ? null : now,
        });
        await db.SaveChangesAsync(ct);
        return s;
    }
}

/// <summary>Nối phiên tháng vào chốt sổ / mở sổ (M7). Order 20: trước KPI (100).</summary>
public sealed class MonthSessionClosedHandler(MonthSessionService sessions) : IMonthClosedHandler
{
    public int Order => 20;
    public Task OnClosedAsync(int year, int month, CancellationToken ct) => sessions.OnMonthClosedAsync(year, month, ct);
    public Task OnReopenedAsync(int year, int month, CancellationToken ct) => sessions.OnMonthReopenedAsync(year, month, ct);
}
