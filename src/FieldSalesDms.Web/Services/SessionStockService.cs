using FieldSalesDms.Web.Data;
using FieldSalesDms.Web.Domain;
using Microsoft.EntityFrameworkCore;

namespace FieldSalesDms.Web.Services;

/// <summary>
/// Tồn đầu phiên (BR-173) và sổ hàng từng chuyên viên trong phiên (BR-174). Mọi số cộng từ chứng từ theo ngày nghiệp vụ (BR-21, BR-222):
/// tồn đầu phiên tháng T = tồn sổ sách trước ngày 1 tháng T, gồm cả phiếu điều chỉnh của đối chiếu tháng T−1 (ghi ngày cuối tháng T−1 dù lập ở tháng T).
/// Khi tháng trước đã chốt sổ thì số này bằng số kiểm kê đã duyệt (đối chiếu chỉ duyệt khi đã điều chỉnh hết chênh lệch) và hết "tạm".
/// </summary>
public partial class SessionStockService(AppDbContext db, StockService stock, ScopeService scope, ReportService reports, IClock clock,
    ILogger<SessionStockService> log)
{
    /// <summary>
    /// Tính lại tồn đầu phiên cho mọi chuyên viên còn hàng, upsert theo (phiên, chuyên viên, sản phẩm); dòng về 0 thì bỏ.
    /// Job 00:00, chốt sổ và mở sổ có thể cùng tính một phiên: khóa advisory theo phiên trong giao dịch (giao dịch chốt sổ nếu đang có),
    /// lượt sau chờ lượt trước xong rồi đọc lại, nên không vấp trùng khóa duy nhất.
    /// </summary>
    public async Task RefreshOpeningAsync(int sessionId, CancellationToken ct = default)
    {
        var ownTx = db.Database.CurrentTransaction is null ? await db.Database.BeginTransactionAsync(ct) : null;
        try
        {
            var key = $"SessionOpening:{sessionId}";
            await db.Database.ExecuteSqlAsync($"SELECT pg_advisory_xact_lock(hashtextextended({key}, 0))", ct);
            await RefreshOpeningLockedAsync(sessionId, ct);
            if (ownTx is not null) await ownTx.CommitAsync(ct);
        }
        finally
        {
            if (ownTx is not null) await ownTx.DisposeAsync();
        }
    }

    private async Task RefreshOpeningLockedAsync(int sessionId, CancellationToken ct)
    {
        var session = await db.MonthSessions.AsNoTracking().FirstAsync(s => s.Id == sessionId, ct);
        var first = session.FirstDay;
        var (py, pm) = MonthSessionService.Prev(session.Year, session.Month);
        var provisional = !await db.MonthCloses.AnyAsync(c => c.Year == py && c.Month == pm && c.Status == MonthCloseStatus.Closed, ct);

        var book = await stock.Movements().Where(m => m.BusinessDate < first)
            .GroupBy(m => new { m.RepId, m.ProductId }).Select(g => new { g.Key.RepId, g.Key.ProductId, Qty = g.Sum(m => m.Quantity) })
            .Where(x => x.Qty != 0).ToListAsync(ct);
        var wanted = book.ToDictionary(x => (x.RepId, x.ProductId), x => x.Qty);

        if (!provisional) await CheckAgainstCountsAsync(py, pm, wanted, ct);

        var now = clock.UtcNow;
        var rows = await db.SessionOpeningStocks.Where(o => o.SessionId == sessionId).ToListAsync(ct);
        foreach (var r in rows)
        {
            if (wanted.Remove((r.RepId, r.ProductId), out var qty))
            {
                if (r.Qty != qty || r.IsProvisional != provisional) (r.Qty, r.IsProvisional, r.ComputedAtUtc) = (qty, provisional, now);
            }
            else db.SessionOpeningStocks.Remove(r); // số dẫn xuất, không phải chứng từ
        }
        db.SessionOpeningStocks.AddRange(wanted.Select(w => new SessionOpeningStock
        {
            SessionId = sessionId, RepId = w.Key.RepId, ProductId = w.Key.ProductId, Qty = w.Value, IsProvisional = provisional, ComputedAtUtc = now,
        }));
        await db.SaveChangesAsync(ct);
    }

    /// <summary>Đối chiếu tháng đã duyệt mà số kiểm kê khác tồn sổ sách thì ghi lỗi; vẫn lấy số chứng từ vì chứng từ là nguồn sự thật (BR-21).</summary>
    private async Task CheckAgainstCountsAsync(int year, int month, Dictionary<(Guid RepId, int ProductId), int> book, CancellationToken ct)
    {
        var counted = await db.MonthlySettlementLines.AsNoTracking()
            .Where(l => l.MonthlySettlement.Year == year && l.MonthlySettlement.Month == month && l.MonthlySettlement.Status == SettlementStatus.Approved)
            .Select(l => new { l.MonthlySettlement.RepId, l.ProductId, l.Counted }).ToListAsync(ct);
        foreach (var c in counted.Where(c => book.GetValueOrDefault((c.RepId, c.ProductId)) != c.Counted))
            log.LogError("Tồn đầu phiên lệch kiểm kê đã duyệt: chuyên viên {Rep}, sản phẩm {Product}, kiểm kê {Counted}, sổ sách {Book} (tháng {Month}/{Year})",
                c.RepId, c.ProductId, c.Counted, book.GetValueOrDefault((c.RepId, c.ProductId)), month, year);
    }

    /// <summary>Tồn đầu phiên đã lưu của một chuyên viên: (sản phẩm, số, tạm).</summary>
    public async Task<IReadOnlyList<SessionOpeningStock>> OpeningOfAsync(int sessionId, Guid repId, CancellationToken ct = default) =>
        await db.SessionOpeningStocks.AsNoTracking().Where(o => o.SessionId == sessionId && o.RepId == repId).ToListAsync(ct);
}

public partial class SessionStockService
{
    /// <summary>Tổng số bao còn trên tay của mọi chuyên viên trước ngày beforeDate (tồn sẽ chuyển sang phiên bắt đầu ngày đó).</summary>
    public async Task<int> CarriedOverAsync(DateOnly beforeDate, CancellationToken ct = default) =>
        (await stock.Movements().Where(m => m.BusinessDate < beforeDate).GroupBy(m => new { m.RepId, m.ProductId })
            .Select(g => g.Sum(m => m.Quantity)).ToListAsync(ct)).Where(q => q > 0).Sum();
}
