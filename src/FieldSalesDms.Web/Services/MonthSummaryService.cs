using System.Globalization;
using FieldSalesDms.Web.Data;
using FieldSalesDms.Web.Domain;
using Microsoft.EntityFrameworkCore;

namespace FieldSalesDms.Web.Services;

/// <summary>Bốn số chuỗi hàng của tháng (BR-186).</summary>
public sealed record MonthChainFigures(long CompanyShipped, long DistributorSold, long RepReceived, long RepSold);

public sealed record ProductSummaryRow(int ProductId, string Name, int Quantity, decimal Revenue);

/// <summary>Nhập – xuất – tồn (số bao) của một chuyên viên hoặc một phân hiệu, lấy từ đối chiếu tháng; chưa có đối chiếu thì tính thẳng từ chứng từ (FromSettlement = false).</summary>
public sealed record StockSummaryRow(string Key, string Name, string BranchName, int Opening, int Received, int Sold, int Adjusted, int BookClosing, int Counted, int Difference,
    bool FromSettlement);

/// <summary>Hoạt động của một phân hiệu (hoặc toàn phòng) trong tháng (BR-74).</summary>
public sealed record BranchActivityRow(int? BranchId, string Name, int Reps, int Visits, int OutletsWithOrders, int SpreadPoints, int Quantity, decimal Revenue, int NewProductOutlets,
    int OnSiteVisits, int FieldDays, int FieldDaysDone)
{
    public decimal? OnSitePct => Visits == 0 ? null : Math.Round(100m * OnSiteVisits / Visits, 1);
    public decimal? PlanExecutionPct => FieldDays == 0 ? null : Math.Round(100m * FieldDaysDone / FieldDays, 1);
}

/// <summary>Báo cáo tổng hợp tháng (BR-74): chuỗi hàng, theo sản phẩm, nhập – xuất – tồn theo chuyên viên và phân hiệu, hoạt động theo phân hiệu và dòng toàn phòng.</summary>
public sealed record MonthSummary(int Year, int Month, MonthChainFigures Chain, IReadOnlyList<ProductSummaryRow> Products, IReadOnlyList<StockSummaryRow> RepStock,
    IReadOnlyList<StockSummaryRow> BranchStock, IReadOnlyList<BranchActivityRow> Activity, BranchActivityRow Totals);

/// <summary>Cờ dồn cuối tháng (BR-156): bình quân 5 ngày làm việc cuối so với bình quân ngày của cả tháng.</summary>
public sealed record MonthEndSpike(Guid RepId, string RepName, double Last5DailyAvg, double MonthDailyAvg, double Ratio);

public sealed record RepMonthRow(Guid RepId, string RepName, int? BranchId, string BranchName, int DaysWorked, int Visits, int OutletsWithOrdersSum, int Quantity, decimal Revenue,
    int NewOutlets, int ReturningOutlets, int AreasVisited, int MissingDocs, string? Grade, int? SettlementId);

public sealed record RepDayRow(Guid RepId, DateOnly Date, int Visits, int OutletsWithOrders, int Quantity, decimal Revenue, int NewOutlets);

/// <summary>Ảnh chụp số liệu lúc chốt sổ (BR-75), lưu jsonb ở MonthClose.Snapshot. Lưu trữ (A29) đọc tháng đã chốt chỉ từ đây.</summary>
public sealed record MonthSnapshot(int SchemaVersion, MonthSummary Summary, IReadOnlyList<RepMonthRow> Reps, IReadOnlyList<RepDayRow> Days, IReadOnlyList<MonthEndSpike> Spikes)
{
    public const int CurrentVersion = 1;
}

/// <summary>
/// Báo cáo tổng hợp tháng (BR-74), cờ dồn cuối tháng (BR-156) và ảnh chụp số liệu lúc chốt sổ. Tách khỏi ReportService vì cần chuỗi hàng, đối chiếu tháng, hồ sơ, KPI.
/// Mọi số theo ngày nghiệp vụ, phiếu đơn đã vào sổ, chưa hủy.
/// </summary>
public class MonthSummaryService(AppDbContext db, ScopeService scope, SupplyChainService chain, ReportService reports, StockService stock, ComplianceService compliance,
    SettingService settings, IClock clock)
{
    private static readonly CultureInfo Vi = CultureInfo.GetCultureInfo("vi-VN");
    private static (DateOnly From, DateOnly To) Range(int y, int m) => (new DateOnly(y, m, 1), MonthClose.LastDay(y, m));

    private sealed record RepInfo(Guid Id, string Name, int? BranchId, string Branch);

    private async Task<List<RepInfo>> RepsAsync(UserScope s, int y, int m, int? branchId, CancellationToken ct)
    {
        var (from, to) = Range(y, m);
        var q = scope.Users(s).Where(u => db.UserRoles.Any(ur => ur.UserId == u.Id && db.Roles.Any(r => r.Id == ur.RoleId && r.Name == AppRoles.Rep)))
            .Where(u => (u.StartDate == null || u.StartDate <= to) && (u.EndDate == null || u.EndDate >= from));
        if (branchId is { } b) q = q.Where(u => u.BranchId == b);
        return await q.AsNoTracking().Select(u => new RepInfo(u.Id, u.FullName, u.BranchId, u.Branch != null ? u.Branch.Name : "")).ToListAsync(ct);
    }

    /// <summary>Báo cáo tổng hợp tháng trong phạm vi người xem (BR-74). branchId: chỉ một phân hiệu.</summary>
    public async Task<MonthSummary> GetMonthSummaryAsync(UserScope s, int year, int month, int? branchId = null, CancellationToken ct = default)
    {
        var (from, to) = Range(year, month);
        var reps = await RepsAsync(s, year, month, branchId, ct);
        var ids = reps.Select(r => r.Id).ToList();
        var byId = reps.ToDictionary(r => r.Id);

        var c = await chain.GetAsync(s, new ChainFilter(from, to));
        var lines = await SalesQuery.ValidLines(db).AsNoTracking().Where(l => ids.Contains(l.Visit.RepId) && l.Visit.BusinessDate >= from && l.Visit.BusinessDate <= to)
            .Select(l => new { l.Visit.RepId, l.Visit.OutletId, l.Visit.BusinessDate, l.ProductId, l.Quantity, l.Amount }).ToListAsync(ct);
        var visits = await SalesQuery.ValidVisits(db.Visits).AsNoTracking().Where(v => ids.Contains(v.RepId) && v.BusinessDate >= from && v.BusinessDate <= to)
            .Select(v => new { v.RepId, v.EntryMode, v.Flags }).ToListAsync(ct);
        var names = await db.Products.AsNoTracking().Where(p => lines.Select(l => l.ProductId).Distinct().Contains(p.Id))
            .Select(p => new { p.Id, p.Name, p.SortOrder, IsNew = p.Status == ProductStatus.New }).ToListAsync(ct);
        var newDays = await settings.GetIntAsync("NewProductDays", 90);
        var launched = await db.Products.AsNoTracking().Where(p => p.Status == ProductStatus.New || (p.LaunchDate != null && p.LaunchDate >= to.AddDays(-newDays) && p.LaunchDate <= to))
            .Select(p => p.Id).ToListAsync(ct);
        var products = names.OrderBy(p => p.SortOrder).ThenBy(p => p.Name)
            .Select(p => new ProductSummaryRow(p.Id, p.Name, lines.Where(l => l.ProductId == p.Id).Sum(l => l.Quantity), lines.Where(l => l.ProductId == p.Id).Sum(l => l.Amount))).ToList();

        var plan = (await reports.PlanExecutionAsync(s, from, to, branchId)).ToDictionary(p => p.RepId);
        BranchActivityRow Activity(int? bid, string name, IReadOnlyCollection<Guid> members)
        {
            var l = lines.Where(x => members.Contains(x.RepId)).ToList();
            var v = visits.Where(x => members.Contains(x.RepId)).ToList();
            var onSite = v.Count(x => x.EntryMode == EntryMode.OnSite && (x.Flags & (VisitFlags.FarFromOutlet | VisitFlags.NoGps)) == 0);
            return new BranchActivityRow(bid, name, members.Count, v.Count, l.Select(x => x.OutletId).Distinct().Count(), l.Select(x => (x.OutletId, x.BusinessDate)).Distinct().Count(),
                l.Sum(x => x.Quantity), l.Sum(x => x.Amount), l.Where(x => launched.Contains(x.ProductId)).Select(x => x.OutletId).Distinct().Count(), onSite,
                members.Sum(r => plan.GetValueOrDefault(r)?.FieldDays ?? 0), members.Sum(r => plan.GetValueOrDefault(r)?.FieldDaysDone ?? 0));
        }
        var vi = StringComparer.Create(Vi, false);
        var activity = reps.GroupBy(r => (r.BranchId, r.Branch)).OrderBy(g => g.Key.Branch, vi)
            .Select(g => Activity(g.Key.BranchId, g.Key.Branch.Length > 0 ? g.Key.Branch : "Chưa có phân hiệu", g.Select(r => r.Id).ToList())).ToList();
        var totals = Activity(null, "Toàn phòng", ids);

        var repStock = new List<StockSummaryRow>();
        var settled = await db.MonthlySettlements.AsNoTracking().Where(x => ids.Contains(x.RepId) && x.Year == year && x.Month == month)
            .Select(x => new { x.RepId, Lines = x.Lines.Select(l => new { l.Opening, l.Received, l.Sold, l.Adjusted, l.BookClosing, l.Counted, l.Difference }).ToList() })
            .ToDictionaryAsync(x => x.RepId, ct);
        var fallback = await FallbackStockAsync(ids.Where(id => !settled.ContainsKey(id)).ToList(), year, month, ct);
        foreach (var r in reps.OrderBy(r => r.Branch, vi).ThenBy(r => r.Name, vi))
        {
            if (settled.TryGetValue(r.Id, out var st))
                repStock.Add(new StockSummaryRow(r.Id.ToString(), r.Name, r.Branch, st.Lines.Sum(l => l.Opening), st.Lines.Sum(l => l.Received), st.Lines.Sum(l => l.Sold),
                    st.Lines.Sum(l => l.Adjusted), st.Lines.Sum(l => l.BookClosing), st.Lines.Sum(l => l.Counted), st.Lines.Sum(l => l.Difference), true));
            else if (fallback.TryGetValue(r.Id, out var f))
                repStock.Add(f with { Name = r.Name, BranchName = r.Branch });
        }
        var branchStock = repStock.GroupBy(r => r.BranchName).OrderBy(g => g.Key, vi)
            .Select(g => new StockSummaryRow(g.Key, g.Key.Length > 0 ? g.Key : "Chưa có phân hiệu", g.Key, g.Sum(x => x.Opening), g.Sum(x => x.Received), g.Sum(x => x.Sold),
                g.Sum(x => x.Adjusted), g.Sum(x => x.BookClosing), g.Sum(x => x.Counted), g.Sum(x => x.Difference), g.All(x => x.FromSettlement))).ToList();

        return new MonthSummary(year, month, new MonthChainFigures(c.CompanyShipped, c.DistributorSold, c.RepReceived, c.RepSold), products, repStock, branchStock, activity, totals);
    }

    /// <summary>
    /// Nhập – xuất – tồn tính thẳng từ chứng từ cho người chưa có đối chiếu tháng (một lượt truy vấn cho mọi người, cùng công thức với SettlementService.ComputeAsync
    /// khi chưa có phiếu điều chỉnh theo kiểm kê). Người không có chuyển động nào và tồn bằng 0 thì bỏ.
    /// </summary>
    private async Task<Dictionary<Guid, StockSummaryRow>> FallbackStockAsync(List<Guid> ids, int year, int month, CancellationToken ct)
    {
        if (ids.Count == 0) return [];
        var (start, end) = (new DateOnly(year, month, 1), new DateOnly(year, month, 1).AddMonths(1));
        var moves = await stock.Movements().Where(m => ids.Contains(m.RepId) && m.BusinessDate < end)
            .GroupBy(m => new { m.RepId, m.Kind, Before = m.BusinessDate < start }).Select(g => new { g.Key.RepId, g.Key.Kind, g.Key.Before, Qty = g.Sum(m => m.Quantity) }).ToListAsync(ct);
        var diffs = await db.StockCountLines.AsNoTracking().Where(l => ids.Contains(l.StockCount.RepId) && l.StockCount.Year == year && l.StockCount.Month == month)
            .GroupBy(l => l.StockCount.RepId).Select(g => new { RepId = g.Key, D = g.Sum(l => l.CountedQuantity - l.BookQuantity) }).ToDictionaryAsync(x => x.RepId, x => x.D, ct);
        var result = new Dictionary<Guid, StockSummaryRow>();
        foreach (var g in moves.GroupBy(m => m.RepId))
        {
            int In(StockMovementKind k) => g.Where(m => !m.Before && m.Kind == k).Sum(m => m.Qty);
            var opening = g.Where(m => m.Before).Sum(m => m.Qty);
            var (received, sold, adjusted) = (In(StockMovementKind.Receipt), -In(StockMovementKind.Sale), In(StockMovementKind.Adjustment));
            var book = opening + received - sold + adjusted;
            var d = diffs.GetValueOrDefault(g.Key);
            if (opening == 0 && received == 0 && sold == 0 && adjusted == 0 && d == 0) continue;
            result[g.Key] = new StockSummaryRow(g.Key.ToString(), "", "", opening, received, sold, adjusted, book, book + d, d, false);
        }
        return result;
    }

    /// <summary>
    /// Cờ dồn cuối tháng (BR-156): bình quân 5 ngày làm việc cuối tháng > MonthEndSpikeRatio × bình quân ngày của tháng (gồm cả 5 ngày cuối).
    /// Ngày làm việc theo WorkingWeekdays, bỏ ngày Nghỉ trong kế hoạch. Chỉ tính khi tháng đã qua (BR-183). Chỉ gắn cờ, không trừ KPI.
    /// </summary>
    public async Task<IReadOnlyList<MonthEndSpike>> GetMonthEndSpikesAsync(UserScope s, int year, int month, CancellationToken ct = default)
    {
        var (from, to) = Range(year, month);
        if (clock.BusinessDate(clock.UtcNow) <= to) return [];
        var ratio = (double)await settings.GetDecimalAsync("MonthEndSpikeRatio", 1.5m);
        var weekdays = await settings.GetWeekdaysAsync();
        var reps = await RepsAsync(s, year, month, null, ct);
        var ids = reps.Select(r => r.Id).ToList();
        var daily = (await SalesQuery.ValidLines(db).AsNoTracking().Where(l => ids.Contains(l.Visit.RepId) && l.Visit.BusinessDate >= from && l.Visit.BusinessDate <= to)
            .GroupBy(l => new { l.Visit.RepId, l.Visit.BusinessDate }).Select(g => new { g.Key.RepId, g.Key.BusinessDate, Qty = g.Sum(l => l.Quantity) }).ToListAsync(ct))
            .ToLookup(x => x.RepId);
        var offs = (await db.PlanDays.AsNoTracking().Where(d => ids.Contains(d.WeeklyPlan.RepId) && d.DayType == PlanDayType.Off && d.Date >= from && d.Date <= to)
            .Select(d => new { d.WeeklyPlan.RepId, d.Date }).ToListAsync(ct)).ToLookup(x => x.RepId, x => x.Date);
        var list = new List<MonthEndSpike>();
        foreach (var r in reps)
        {
            var days = daily[r.Id].ToDictionary(x => x.BusinessDate, x => x.Qty);
            var total = days.Values.Sum();
            if (total <= 0) continue;
            var off = offs[r.Id].ToHashSet();
            var working = new List<DateOnly>();
            for (var d = from; d <= to; d = d.AddDays(1)) if (weekdays.Contains(d.DayOfWeek) && !off.Contains(d)) working.Add(d);
            if (working.Count < 5) continue;
            var last5 = working.TakeLast(5).Sum(d => days.GetValueOrDefault(d)) / 5.0;
            var avg = (double)total / working.Count;
            if (last5 > ratio * avg) list.Add(new MonthEndSpike(r.Id, r.Name, last5, avg, Math.Round(last5 / avg, 2)));
        }
        return list.OrderByDescending(x => x.Ratio).ToList();
    }

    /// <summary>Ảnh chụp số liệu toàn phòng lúc chốt sổ (BR-75): báo cáo tổng hợp, từng chuyên viên, từng ngày, cờ dồn cuối tháng.</summary>
    public async Task<MonthSnapshot> BuildSnapshotAsync(int year, int month, CancellationToken ct = default)
    {
        var s = UserScope.System;
        var (from, to) = Range(year, month);
        var summary = await GetMonthSummaryAsync(s, year, month, null, ct);
        var reps = await RepsAsync(s, year, month, null, ct);
        var ids = reps.Select(r => r.Id).ToList();
        var visits = await SalesQuery.ValidVisits(db.Visits).AsNoTracking().Where(v => ids.Contains(v.RepId) && v.BusinessDate >= from && v.BusinessDate <= to)
            .Select(v => new { v.RepId, v.BusinessDate, v.OutletId, v.Outlet.CommuneId, Qty = v.Lines.Sum(l => l.Quantity), Amount = v.Lines.Sum(l => l.Amount), Sold = v.Result == VisitResult.Sold })
            .ToListAsync(ct);
        var (startUtc, endUtc) = (clock.StartOfDayUtc(from), clock.StartOfDayUtc(to.AddDays(1)));
        var created = await db.Outlets.AsNoTracking().Where(o => o.CreatedById != null && ids.Contains(o.CreatedById.Value) && o.CreatedAtUtc >= startUtc && o.CreatedAtUtc < endUtc)
            .Select(o => new { RepId = o.CreatedById!.Value, o.CreatedAtUtc }).ToListAsync(ct);
        var soldOutlets = visits.Where(v => v.Sold && v.Qty > 0).Select(v => v.OutletId).Distinct().ToList();
        var returning = (await db.Outlets.AsNoTracking().Where(o => soldOutlets.Contains(o.Id) && o.FirstSaleAtUtc != null && o.FirstSaleAtUtc < startUtc).Select(o => o.Id).ToListAsync(ct)).ToHashSet();
        var grades = await db.KpiMonthlyScores.AsNoTracking().Where(k => ids.Contains(k.RepId) && k.Year == year && k.Month == month).ToDictionaryAsync(k => k.RepId, k => k.Grade, ct);
        var settlementIds = await db.MonthlySettlements.AsNoTracking().Where(x => ids.Contains(x.RepId) && x.Year == year && x.Month == month).ToDictionaryAsync(x => x.RepId, x => x.Id, ct);
        var missing = (await compliance.ScanAsync(s, new ComplianceQuery(from, to), ct)).GroupBy(i => i.RepId).ToDictionary(g => g.Key, g => g.Count(i => i.Severity == ComplianceSeverity.Missing));

        var vi = StringComparer.Create(Vi, false);
        var repRows = reps.OrderBy(r => r.Branch, vi).ThenBy(r => r.Name, vi).Select(r =>
        {
            var v = visits.Where(x => x.RepId == r.Id).ToList();
            var sold = v.Where(x => x.Sold && x.Qty > 0).ToList();
            return new RepMonthRow(r.Id, r.Name, r.BranchId, r.Branch, v.Select(x => x.BusinessDate).Distinct().Count(), v.Count, sold.Select(x => (x.OutletId, x.BusinessDate)).Distinct().Count(),
                v.Sum(x => x.Qty), v.Sum(x => x.Amount), created.Count(x => x.RepId == r.Id), sold.Select(x => x.OutletId).Distinct().Count(returning.Contains),
                v.Select(x => x.CommuneId).Distinct().Count(), missing.GetValueOrDefault(r.Id), grades.GetValueOrDefault(r.Id),
                settlementIds.TryGetValue(r.Id, out var sid) ? sid : null);
        }).ToList();
        var dayRows = visits.GroupBy(v => (v.RepId, v.BusinessDate)).OrderBy(g => g.Key.BusinessDate)
            .Select(g => new RepDayRow(g.Key.RepId, g.Key.BusinessDate, g.Count(), g.Where(x => x.Sold && x.Qty > 0).Select(x => x.OutletId).Distinct().Count(), g.Sum(x => x.Qty), g.Sum(x => x.Amount),
                created.Count(c => c.RepId == g.Key.RepId && clock.BusinessDate(c.CreatedAtUtc) == g.Key.BusinessDate))).ToList();
        return new MonthSnapshot(MonthSnapshot.CurrentVersion, summary, repRows, dayRows, await GetMonthEndSpikesAsync(s, year, month, ct));
    }
}
