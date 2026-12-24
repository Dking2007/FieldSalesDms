using FieldSalesDms.Web.Data;
using FieldSalesDms.Web.Domain;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace FieldSalesDms.Web.Services;

/// <summary>Thẻ Đầu tháng (F0) của một chuyên viên: chỉ số của chính người đó (BR-50) và hướng xử lý của phòng (chữ, không người lo, không số).</summary>
public sealed record MonthStartView(string Title, int Year, int Month, int WorkingDays, IReadOnlyList<(string Product, int Qty)> CarriedOver, bool CarriedOverProvisional,
    DateOnly? CountDate, int PrevMonth, int LastMonthQty, decimal? LastMonthPctVsPrior, int LastMonthOutletsWithOrder, IReadOnlyList<string> Directives)
{
    public int CarriedOverTotal => CarriedOver.Sum(c => c.Qty);
}

/// <summary>
/// Đầu tháng (BR-175): lần mở Hôm nay đầu tiên của tháng chuyển sang thẻ Đầu tháng một lần. Thẻ không chặn gì: không middleware, VisitService,
/// StockService và API gửi phiếu không đọc SessionAck. Không hiện cho người vào làm từ tháng này, hoặc khi không có gì để xem
/// (không tồn chuyển sang, tháng trước không bán, phòng không đặt hướng xử lý).
/// </summary>
public class MonthStartService(AppDbContext db, MonthSessionService sessions, StockService stock, ReportService reports, IClock clock)
{
    public async Task<bool> ShouldShowAsync(UserScope rep, CancellationToken ct = default)
    {
        if (!rep.IsRep) return false;
        var session = await sessions.EnsureCurrentAsync(ct);
        if (session.Status != SessionStatus.Open) return false;
        if (await db.SessionAcks.AnyAsync(a => a.SessionId == session.Id && a.RepId == rep.UserId, ct)) return false;
        var user = await db.Users.AsNoTracking().Where(u => u.Id == rep.UserId).Select(u => new { u.StartDate, u.CreatedAtUtc }).FirstOrDefaultAsync(ct);
        if (user is null) return false;
        var started = user.StartDate ?? clock.BusinessDate(user.CreatedAtUtc);
        if (started >= session.FirstDay) return false;
        if (await db.SessionDirectives.AnyAsync(d => d.SessionId == session.Id, ct)) return true;
        if ((await stock.GetBookBalanceAsync(rep.UserId, session.FirstDay, ct)).Values.Any(q => q > 0)) return true;
        var prevFirst = session.FirstDay.AddMonths(-1);
        return await SalesQuery.ValidLines(db).AnyAsync(l => l.Visit.RepId == rep.UserId && l.Visit.BusinessDate >= prevFirst && l.Visit.BusinessDate < session.FirstDay, ct);
    }

    /// <summary>Số cho thẻ Đầu tháng; ghi lần đầu thấy (SessionAck) nếu chưa có. Không có phiên đang chạy thì null.</summary>
    public async Task<MonthStartView?> GetAndAckAsync(UserScope rep, CancellationToken ct = default)
    {
        var session = await sessions.EnsureCurrentAsync(ct);
        if (session.Status != SessionStatus.Open || !rep.IsRep) return null;
        if (!await db.SessionAcks.AnyAsync(a => a.SessionId == session.Id && a.RepId == rep.UserId, ct))
        {
            db.SessionAcks.Add(new SessionAck { SessionId = session.Id, RepId = rep.UserId, SeenAtUtc = clock.UtcNow });
            try { await db.SaveChangesAsync(ct); }
            catch (DbUpdateException e) when (e.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation }) { db.ChangeTracker.Clear(); }
        }

        var (first, last) = (session.FirstDay, session.LastDay);
        var (py, pm) = MonthSessionService.Prev(session.Year, session.Month);
        var book = await stock.GetBookBalanceAsync(rep.UserId, first, ct);
        var names = await db.Products.AsNoTracking().Where(p => book.Keys.Contains(p.Id)).Select(p => new { p.Id, p.Name, p.SortOrder }).ToListAsync(ct);
        var carried = names.OrderBy(p => p.SortOrder).ThenBy(p => p.Name).Select(p => (p.Name, book[p.Id])).Where(x => x.Item2 > 0).ToList();
        var closed = await db.MonthCloses.AnyAsync(c => c.Year == py && c.Month == pm && c.Status == MonthCloseStatus.Closed, ct);
        DateOnly? countDate = null;
        if (closed)
        {
            var count = await db.StockCounts.AsNoTracking().Where(c => c.RepId == rep.UserId && c.Year == py && c.Month == pm).Select(c => (DateTime?)c.SubmittedAtUtc).FirstOrDefaultAsync(ct);
            countDate = count is { } at ? clock.BusinessDate(at) : MonthClose.LastDay(py, pm);
        }
        var prevFirst = first.AddMonths(-1);
        var lastMonth = await reports.TotalsAsync(rep, prevFirst, first.AddDays(-1), repId: rep.UserId);
        var prior = (await reports.TotalsAsync(rep, prevFirst.AddMonths(-1), prevFirst.AddDays(-1), repId: rep.UserId)).Quantity;
        decimal? pct = prior > 0 ? Math.Round(100m * (lastMonth.Quantity - prior) / prior, 0, MidpointRounding.AwayFromZero) : null;
        return new MonthStartView($"Đầu tháng {session.Month}", session.Year, session.Month, WorkCalendar.Count(first, last), carried, !closed, countDate, pm,
            lastMonth.Quantity, pct, lastMonth.OutletsWithOrder,
            await db.SessionDirectives.AsNoTracking().Where(d => d.SessionId == session.Id).OrderBy(d => d.Order).Select(d => d.Text).ToListAsync(ct));
    }
}
