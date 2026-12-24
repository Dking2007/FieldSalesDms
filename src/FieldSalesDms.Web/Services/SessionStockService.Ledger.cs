using FieldSalesDms.Web.Domain;
using Microsoft.EntityFrameworkCore;

namespace FieldSalesDms.Web.Services;

public sealed record ProductLedger(int ProductId, string Name, int Opening, int Received, int Sold, int Adjusted, int OnHand, decimal? DaysOfCover);

/// <summary>Một dòng "Hàng theo chuyên viên trong phiên" (BR-174): tồn đầu phiên + đã nhận − đã bán ± điều chỉnh = trên tay.</summary>
public sealed record SessionLedgerRow(Guid RepId, string RepName, string Branch, int Opening, bool OpeningProvisional, int Received, int Sold, int Adjusted, int OnHand,
    decimal? DaysOfCover, decimal? PctVsLastYear, DateTime? SeenAtUtc, IReadOnlyList<ProductLedger> Products);

/// <summary>Chỉ số phiên: thời gian đã qua (ngày làm việc), sản lượng so cùng kỳ, hàng đã nhận (BR-176).</summary>
public sealed record SessionSummary(decimal ElapsedPct, int WorkingDayIndex, int WorkingDayTotal, int SoldQty, int? SoldQtyLastYearSameDay, int? SoldQtyLastYearFullMonth,
    int ReceivedQty, int ReceiptCount, int DistributorCount)
{
    /// <summary>% so cùng kỳ tại cùng thời điểm; chưa có số năm trước thì null (BR-183).</summary>
    public decimal? PctVsLastYear => SoldQtyLastYearSameDay is > 0 and var ly ? Math.Round(100m * (SoldQty - ly) / ly, 1, MidpointRounding.AwayFromZero) : null;
}

/// <summary>Một phiếu nhận trong bảng "Vừa nhận hàng".</summary>
public sealed record SessionReceipt(int Id, Guid RepId, string RepName, string Distributor, int Qty, DateTime ReceivedAtUtc, DateTime CreatedAtUtc);

public sealed record SessionReceiptBatch(IReadOnlyList<SessionReceipt> Items, long NextTicks);

public partial class SessionStockService
{
    /// <summary>Ngày làm việc đã qua / tổng trong tháng (Chủ nhật nghỉ, WorkCalendar).</summary>
    public static (int Index, int Total) WorkingDays(int year, int month, DateOnly asOf)
    {
        var (first, last) = (new DateOnly(year, month, 1), MonthClose.LastDay(year, month));
        var to = asOf > last ? last : asOf;
        return (WorkCalendar.Count(first, to), WorkCalendar.Count(first, last));
    }

    /// <summary>Tháng trước của phiên đã chốt sổ chưa: chưa thì tồn đầu phiên là "tạm" (BR-173).</summary>
    public async Task<bool> OpeningIsProvisionalAsync(int year, int month, CancellationToken ct = default)
    {
        var (py, pm) = MonthSessionService.Prev(year, month);
        return !await db.MonthCloses.AnyAsync(c => c.Year == py && c.Month == pm && c.Status == MonthCloseStatus.Closed, ct);
    }

    /// <summary>
    /// Sổ hàng từng chuyên viên trong phiên tới asOf, theo phạm vi người xem (BR-53). Số cộng từ chứng từ theo ngày nghiệp vụ (cùng nguồn với Luồng hàng),
    /// nên tồn đầu luôn khớp sổ sách; khi tháng trước đã chốt sổ thì đúng bằng số kiểm kê đã duyệt. Đủ bán = trên tay / bán bình quân 28 ngày (BR-27).
    /// </summary>
    public async Task<IReadOnlyList<SessionLedgerRow>> LedgerAsync(UserScope s, int sessionId, DateOnly asOf, CancellationToken ct = default)
    {
        var session = await db.MonthSessions.AsNoTracking().FirstAsync(x => x.Id == sessionId, ct);
        var (first, last) = (session.FirstDay, session.LastDay);
        var to = asOf > last ? last : asOf;
        var provisional = await OpeningIsProvisionalAsync(session.Year, session.Month, ct);
        var flows = await stock.GetFlowAsync(s, first, to);
        if (flows.Count == 0) return [];

        var repIds = flows.Select(f => f.RepId).Distinct().ToList();
        var seen = await db.SessionAcks.AsNoTracking().Where(a => a.SessionId == sessionId && repIds.Contains(a.RepId)).ToDictionaryAsync(a => a.RepId, a => a.SeenAtUtc, ct);
        // So cùng kỳ trên tập điểm bán chuyên viên đang phụ trách: năm nay và cùng ngày năm trước
        var (lyFrom, lyTo) = (first.AddYears(-1), to.AddYears(-1));
        var thisYear = await SoldByAssignedRepAsync(repIds, first, to, ct);
        var lastYear = await SoldByAssignedRepAsync(repIds, lyFrom, lyTo, ct);

        return flows.GroupBy(f => f.RepId).Select(g =>
        {
            var x = g.First();
            var products = g.Select(f => new ProductLedger(f.ProductId, f.ProductName, f.Opening, f.Received, f.Sold, f.Adjusted, f.Current, Cover(f.Current, f.AvgDaily28))).ToList();
            var onHand = products.Sum(p => p.OnHand);
            var ly = lastYear.GetValueOrDefault(g.Key);
            decimal? pct = ly > 0 ? Math.Round(100m * (thisYear.GetValueOrDefault(g.Key) - ly) / ly, 1, MidpointRounding.AwayFromZero) : null;
            return new SessionLedgerRow(g.Key, x.RepName, x.BranchName, products.Sum(p => p.Opening), provisional, products.Sum(p => p.Received), products.Sum(p => p.Sold),
                products.Sum(p => p.Adjusted), onHand, Cover(onHand, g.Sum(f => f.AvgDaily28)), pct, seen.TryGetValue(g.Key, out var at) ? at : null, products);
        }).OrderBy(r => r.Branch).ThenBy(r => r.RepName).ToList();
    }

    private static decimal? Cover(int onHand, decimal avg) => avg > 0 ? Math.Round(Math.Max(0, onHand) / avg, 1, MidpointRounding.AwayFromZero) : null;

    private async Task<Dictionary<Guid, int>> SoldByAssignedRepAsync(List<Guid> repIds, DateOnly from, DateOnly to, CancellationToken ct) =>
        await SalesQuery.ValidLines(db).Where(l => l.Visit.BusinessDate >= from && l.Visit.BusinessDate <= to
                && l.Visit.Outlet.AssignedRepId != null && repIds.Contains(l.Visit.Outlet.AssignedRepId.Value))
            .GroupBy(l => l.Visit.Outlet.AssignedRepId!.Value).Select(g => new { g.Key, Qty = g.Sum(l => l.Quantity) })
            .ToDictionaryAsync(x => x.Key, x => x.Qty, ct);

    /// <summary>Chỉ số phiên theo phạm vi người xem: số bán cùng nguồn với báo cáo (ReportService), cùng kỳ là cùng ngày năm trước.</summary>
    public async Task<SessionSummary> SummaryAsync(UserScope s, int year, int month, DateOnly asOf, CancellationToken ct = default)
    {
        var (first, last) = (new DateOnly(year, month, 1), MonthClose.LastDay(year, month));
        var to = asOf > last ? last : asOf;
        var (index, total) = WorkingDays(year, month, asOf);
        var sold = asOf < first ? 0 : (await reports.TotalsAsync(s, first, to)).Quantity;
        var lySame = (await reports.TotalsAsync(s, first.AddYears(-1), to.AddYears(-1))).Quantity;
        var lyFull = (await reports.TotalsAsync(s, first.AddYears(-1), last.AddYears(-1))).Quantity;
        var receipts = scope.ByRep(s, db.StockReceipts).Where(r => !r.IsDeleted && r.BusinessDate >= first && r.BusinessDate <= to);
        var r = (await receipts.GroupBy(x => 1).Select(g => new
        {
            N = g.Count(), Distributors = g.Select(x => x.DistributorId).Distinct().Count(), Qty = g.SelectMany(x => x.Lines).Sum(l => (int?)l.Quantity) ?? 0,
        }).ToListAsync(ct)).SingleOrDefault();
        return new(total == 0 ? 0 : Math.Round(100m * index / total, 1, MidpointRounding.AwayFromZero), index, total, sold,
            lySame > 0 ? lySame : null, lyFull > 0 ? lyFull : null, r?.Qty ?? 0, r?.N ?? 0, r?.Distributors ?? 0);
    }

    /// <summary>
    /// "Vừa nhận hàng" (BR-174): phiếu nhận có ngày nghiệp vụ trong tháng của phiên, trong phạm vi người xem, máy chủ nhận sau con trỏ afterTicks.
    /// afterTicks ≤ 0: lần mở đầu, lấy max phiếu gần nhất. NextTicks không lùi.
    /// </summary>
    public async Task<SessionReceiptBatch> ReceiptsAsync(UserScope s, int year, int month, long afterTicks, int max = 10, CancellationToken ct = default)
    {
        var (first, last) = (new DateOnly(year, month, 1), MonthClose.LastDay(year, month));
        var q = scope.ByRep(s, db.StockReceipts).AsNoTracking().Where(r => !r.IsDeleted && r.BusinessDate >= first && r.BusinessDate <= last);
        if (afterTicks > 0)
        {
            var since = new DateTime(afterTicks, DateTimeKind.Utc);
            q = q.Where(r => r.CreatedAtUtc > since);
        }
        var rows = await q.OrderByDescending(r => r.CreatedAtUtc).Take(max)
            .Select(r => new SessionReceipt(r.Id, r.RepId, r.Rep.FullName, r.Distributor.Name, r.Lines.Sum(l => (int?)l.Quantity) ?? 0, r.ReceivedAtUtc, r.CreatedAtUtc))
            .ToListAsync(ct);
        return new(rows, rows.Count == 0 ? afterTicks : Math.Max(afterTicks, rows.Max(x => x.CreatedAtUtc.Ticks)));
    }
}
