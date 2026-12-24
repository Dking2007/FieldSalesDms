using System.Globalization;
using FieldSalesDms.Web.Data;
using FieldSalesDms.Web.Domain;
using Microsoft.EntityFrameworkCore;

namespace FieldSalesDms.Web.Services;

/// <summary>Một ô số của Tổng quan hoặc Điều hành. PctVsPrevious: % so kỳ trước cắt cùng số ngày; null khi kỳ trước bằng 0.</summary>
public sealed record StatTile(string Label, decimal Value, string Unit, decimal? PctVsPrevious, string? Href);

/// <summary>Nhịp tháng so cùng kỳ: dự kiến = bán tới nay / ngày làm việc đã qua × số ngày làm việc của tháng, chia cho cả tháng cùng kỳ năm trước.</summary>
public sealed record PaceInfo(int Month, decimal SoldToDate, decimal LastYearToSameDay, decimal LastYearFullMonth, decimal ProjectedPct, int WorkDaysPassed = 0, int WorkDaysTotal = 0)
{
    /// <summary>Số bao dự kiến cả tháng nếu giữ nhịp hiện nay (cùng phép tính với ProjectedPct).</summary>
    public decimal ProjectedQuantity => WorkDaysPassed > 0 ? Math.Round(SoldToDate / WorkDaysPassed * WorkDaysTotal, 0) : Math.Round(ProjectedPct * LastYearFullMonth / 100m, 0);
    /// <summary>Muốn bằng cả tháng năm trước thì mỗi ngày làm việc còn lại cần bán bao nhiêu bao; null khi hết ngày hoặc đã vượt.</summary>
    public decimal? NeededPerDay => WorkDaysTotal > WorkDaysPassed && LastYearFullMonth > SoldToDate ? Math.Ceiling((LastYearFullMonth - SoldToDate) / (WorkDaysTotal - WorkDaysPassed)) : null;
}

public sealed record BranchSummary(int BranchId, string Name, decimal Revenue, int Quantity, int Stock, int OutletsWithOrder, decimal? NewProductCoveragePct, decimal ClosedDaysPct, string Href);

public sealed record ProductSeries(int ProductId, string Name, IReadOnlyList<int> Quantities, decimal? ChangePct, bool IsNew);

/// <summary>12 tuần gần nhất (thứ Hai), tính tới hết tuần trước. Series: bán chạy lên, chậm lại (theo % đổi 4 tuần cuối so 4 tuần trước), sản phẩm mới.</summary>
public sealed record ProductTrend(IReadOnlyList<DateOnly> Weeks, IReadOnlyList<ProductSeries> Series);

public enum AlertKind { LowStock, OverStock, BranchDecline, NoVisitToday }

/// <summary>Figure: con số lớn của thẻ "Đáng chú ý hôm nay" ở màn Điều hành, Caption: con số đó là gì.</summary>
public sealed record Alert(AlertKind Kind, string Text, string Href, string Figure = "", string Caption = "");

public sealed record KpiBlock(int Year, int Month, decimal? AvgScore, IReadOnlyList<RankRow> Top5, IReadOnlyList<RankRow> Bottom5, string? LeadingBranch);

public sealed record DashboardView(Period Period, DateOnly To, IReadOnlyList<StatTile> Tiles, PaceInfo? Pace, IReadOnlyList<BranchSummary> Branches, ProductTrend Trend, IReadOnlyList<Alert> Alerts, KpiBlock? Kpi);

/// <summary>
/// A1 Tổng quan: dải ô số, nhịp tháng so cùng kỳ (BR-183: cần ≥ 52 tuần dữ liệu), bảng phân hiệu, xu hướng 12 tuần, cảnh báo, khối KPI (chỉ khi được xem điểm, BR-118).
/// Mọi số bán lấy từ ReportService (BR-222); tồn và cảnh báo tồn lấy từ StockService (BR-27). Phạm vi theo người xem (BR-53).
/// </summary>
public class DashboardService(AppDbContext db, ScopeService scope, ReportService reports, StockService stock, CoverageService coverage,
    KpiReadService kpi, KpiAccess access, IClock clock, ReadCache cache)
{
    public const int DeclinePct = 10;
    public static readonly TimeOnly NoVisitAfter = new(10, 0);
    private static readonly CultureInfo Vi = CultureInfo.GetCultureInfo("vi-VN");

    public Task<DashboardView> GetAsync(UserScope s, Period p, DateOnly today) => cache.GetAsync(s, $"dash|{p.Query}|{today:yyyyMMdd}|{IsLate}", () => LoadAsync(s, p, today));

    // Cảnh báo chưa có phiếu bật lúc 10 giờ: nằm trong khóa nhớ tạm để hiện đúng giờ
    private bool IsLate => TimeOnly.FromDateTime(clock.ToLocal(clock.UtcNow)) >= NoVisitAfter;

    private async Task<DashboardView> LoadAsync(UserScope s, Period p, DateOnly today)
    {
        var to = p.ToDate(today).To;
        var prev = p.Previous();
        var prevTo = prev.From.AddDays(to.DayNumber - p.From.DayNumber);
        if (prevTo > prev.To) prevTo = prev.To;

        var now = await reports.TotalsAsync(s, p.From, to);
        var before = await reports.TotalsAsync(s, prev.From, prevTo);
        var flow = await stock.GetFlowAsync(s, today, today);
        var activeToday = await scope.ByRep(s, SalesQuery.ValidVisits(db.Visits)).Where(v => v.BusinessDate == today).Select(v => v.RepId).Distinct().CountAsync();
        var a9 = "/admin/bao-cao?" + p.Query;
        var tiles = new List<StatTile>
        {
            // Cùng thứ tự với Điều hành: sản lượng trước, hàng trên tay sau cùng
            new("Sản lượng", now.Quantity, "bao", Pct(now.Quantity, before.Quantity), "/admin/bao-cao/theo-san-pham?" + p.Query),
            new("Doanh thu", now.Revenue, "đ", Pct(now.Revenue, before.Revenue), a9),
            new("Điểm có đơn", now.OutletsWithOrder, "điểm", Pct(now.OutletsWithOrder, before.OutletsWithOrder), "/admin/bao-cao/theo-phan-hieu?" + p.Query),
            // Đội ngũ chỉ Trưởng phòng mở được; vai trò khác xem ai đã làm gì ở Số liệu ngày
            new("Đang hoạt động", activeToday, "chuyên viên", null, s.Role == AppRoles.Admin ? "/admin/doi-ngu" : "/admin/so-lieu-ngay"),
            new("Hàng trên tay", flow.Sum(f => f.Current), "bao", null, "/admin/hang-hoa?tab=tren-tay"),
        };

        return new(p, to, tiles, await PaceAsync(s, today), await BranchesAsync(s, p, to, today, flow), await TrendAsync(s, today),
            await AlertsAsync(s, today, flow), await KpiAsync(s, to));
    }

    public static decimal? Pct(decimal now, decimal before) => before == 0 ? null : Math.Round((now - before) * 100m / before, 1, MidpointRounding.AwayFromZero);

    /// <summary>Nhịp tháng chứa today, theo sản lượng (bao). Dữ liệu phiếu đơn chưa đủ 52 tuần thì null (BR-183).</summary>
    public async Task<PaceInfo?> PaceAsync(UserScope s, DateOnly today)
    {
        var first = await scope.ByRep(s, SalesQuery.ValidVisits(db.Visits)).MinAsync(v => (DateOnly?)v.BusinessDate);
        if (first is null || first.Value > today.AddDays(-7 * 52)) return null;
        var month = Period.Of(PeriodKind.Month, today);
        var sold = (await reports.TotalsAsync(s, month.From, today)).Quantity;
        var ly = month.SameLastYear();
        var lyFull = (await reports.TotalsAsync(s, ly.From, ly.To)).Quantity;
        var lyToDay = (await reports.TotalsAsync(s, ly.From, ly.From.AddDays(today.Day - 1) > ly.To ? ly.To : ly.From.AddDays(today.Day - 1))).Quantity;
        var passed = WorkCalendar.Count(month.From, today);
        var total = WorkCalendar.Count(month.From, month.To);
        if (passed == 0 || lyFull == 0) return null;
        var projected = Math.Round((decimal)sold / passed * total * 100m / lyFull, 0, MidpointRounding.AwayFromZero);
        return new(today.Month, sold, lyToDay, lyFull, projected, passed, total);
    }

    private async Task<IReadOnlyList<BranchSummary>> BranchesAsync(UserScope s, Period p, DateOnly to, DateOnly today, IReadOnlyList<FlowRow> flow)
    {
        var branches = await scope.Branches(s).AsNoTracking().Where(b => b.IsActive).OrderBy(b => b.Name).Select(b => new { b.Id, b.Name }).ToListAsync();
        var sales = (await reports.SalesSummaryAsync(s, p.From, to, SalesGroupBy.Branch)).ToDictionary(r => r.Key);
        var newest = (await coverage.NewProductsAsync(today)).FirstOrDefault();
        var cov = newest is null ? null : (await coverage.ForProductAsync(s, newest.Id, CoverageGroup.Branch, today))?.Rows.ToDictionary(r => r.Key, r => r.Percent);

        var reps = await scope.Reps(s).AsNoTracking().Where(u => u.BranchId != null).Select(u => new { u.Id, u.BranchId }).ToListAsync();
        var repIds = reps.Select(r => r.Id).ToList();
        var closes = (await db.DayCloses.AsNoTracking().Where(c => repIds.Contains(c.RepId) && c.BusinessDate >= p.From && c.BusinessDate <= to)
            .Select(c => new { c.RepId, c.BusinessDate }).ToListAsync())
            .Where(c => WorkCalendar.IsWorkingDay(c.BusinessDate)).GroupBy(c => c.RepId).ToDictionary(g => g.Key, g => g.Count());
        var lastDay = to < today ? to : today;
        var days = WorkCalendar.Count(p.From, lastDay);

        return branches.Select(b =>
        {
            var row = sales.GetValueOrDefault(b.Id.ToString());
            var mine = reps.Where(r => r.BranchId == b.Id).ToList();
            var expected = mine.Count * days;
            var closed = mine.Sum(r => closes.GetValueOrDefault(r.Id));
            return new BranchSummary(b.Id, b.Name, row?.Revenue ?? 0, row?.Quantity ?? 0, flow.Where(f => f.BranchId == b.Id).Sum(f => f.Current), row?.OutletsWithOrder ?? 0,
                cov?.GetValueOrDefault(b.Id.ToString()), expected == 0 ? 0 : Math.Round(100m * Math.Min(closed, expected) / expected, 1, MidpointRounding.AwayFromZero),
                $"/admin/dieu-hanh/phan-hieu/{b.Id}?{p.Query}");
        }).OrderByDescending(b => b.Quantity).ThenBy(b => b.Name).ToList();
    }

    /// <summary>Thứ Hai của 12 tuần đã hết gần nhất (tuần cuối là tuần trước của today).</summary>
    public static IReadOnlyList<DateOnly> Last12Weeks(DateOnly today)
    {
        var last = WeekMath.WeekStartOf(today).AddDays(-7);
        return Enumerable.Range(0, 12).Select(i => last.AddDays(-7 * (11 - i))).ToList();
    }

    private async Task<ProductTrend> TrendAsync(UserScope s, DateOnly today)
    {
        var weeks = Last12Weeks(today);
        var (from, to) = (weeks[0], weeks[^1].AddDays(6));
        var rows = await reports.SalesSummaryAsync(s, from, to, SalesGroupBy.Product);
        var newIds = (await coverage.NewProductsAsync(today)).Select(n => n.Id).ToHashSet();
        var weekly = await WeeklyByProductAsync(s, from, to);
        var series = rows.Select(r =>
        {
            var id = int.Parse(r.Key, CultureInfo.InvariantCulture);
            var q = weeks.Select(w => weekly.GetValueOrDefault((id, w))).ToList();
            var (last4, prev4) = (q.Skip(8).Sum(), q.Skip(4).Take(4).Sum());
            return new ProductSeries(id, r.Name, q, prev4 == 0 ? null : Math.Round((last4 - prev4) * 100m / prev4, 1, MidpointRounding.AwayFromZero), newIds.Contains(id));
        }).ToList();
        var withChange = series.Where(x => x.ChangePct is not null).ToList();
        var pick = withChange.OrderByDescending(x => x.ChangePct).Take(3)
            .Concat(withChange.OrderBy(x => x.ChangePct).Take(3))
            .Concat(series.Where(x => x.IsNew))
            .DistinctBy(x => x.ProductId).ToList();
        if (pick.Count == 0) pick = series.Take(6).ToList();
        return new(weeks, pick);
    }

    private async Task<Dictionary<(int ProductId, DateOnly Week), int>> WeeklyByProductAsync(UserScope s, DateOnly from, DateOnly to)
    {
        var days = await reports.DailyByProductAsync(s, from, to);
        return days.GroupBy(d => (d.ProductId, WeekMath.WeekStartOf(d.Date))).ToDictionary(g => g.Key, g => g.Sum(x => x.Qty));
    }

    /// <summary>Vài việc đáng chú ý nhất hôm nay: lấy lần lượt mỗi loại một việc, phân hiệu giảm và hàng sắp hết trước.</summary>
    public async Task<IReadOnlyList<Alert>> TopAlertsAsync(UserScope s, DateOnly today, int take) =>
        (await cache.GetAsync(s, $"alerts|{today:yyyyMMdd}|{IsLate}", async () => await AlertsAsync(s, today, await stock.GetFlowAsync(s, today, today)))).GroupBy(a => a.Kind).SelectMany(g => g.Select((a, i) => (a, i)))
            .OrderBy(x => x.i).ThenBy(x => x.a.Kind switch { AlertKind.BranchDecline => 0, AlertKind.LowStock => 1, AlertKind.NoVisitToday => 2, _ => 3 }).Take(take).Select(x => x.a).ToList();

    private async Task<IReadOnlyList<Alert>> AlertsAsync(UserScope s, DateOnly today, IReadOnlyList<FlowRow> flow)
    {
        var alerts = new List<Alert>();
        foreach (var f in flow.Where(f => f.Level == StockLevel.Low).OrderBy(f => f.DaysCover).Take(8))
            alerts.Add(new(AlertKind.LowStock, $"{f.RepName} sắp hết {f.ProductName}: còn {f.Current.ToString("N0", Vi)} bao, đủ bán khoảng {f.DaysCover ?? 0} ngày", $"/admin/hang-hoa?phanHieu={f.BranchId}", $"{f.DaysCover ?? 0} ngày", $"{f.ProductName} còn trên tay {f.RepName}"));
        foreach (var f in flow.Where(f => f.Level == StockLevel.High).OrderByDescending(f => f.DaysCover).Take(5))
            alerts.Add(new(AlertKind.OverStock, $"{f.RepName} tồn nhiều {f.ProductName}: {f.Current.ToString("N0", Vi)} bao, đủ bán hơn {f.DaysCover ?? 0} ngày", $"/admin/hang-hoa?phanHieu={f.BranchId}", $"{f.DaysCover ?? 0} ngày", $"{f.ProductName} còn trên tay {f.RepName}"));

        // Phân hiệu giảm: 4 tuần đã hết gần nhất thấp hơn 4 tuần trước đó quá 10%
        var weeks = Last12Weeks(today);
        var (r4, p4) = (weeks[8], weeks[4]);
        var recent = (await reports.SalesSummaryAsync(s, r4, weeks[^1].AddDays(6), SalesGroupBy.Branch)).ToDictionary(r => r.Key);
        foreach (var old in await reports.SalesSummaryAsync(s, p4, r4.AddDays(-1), SalesGroupBy.Branch))
        {
            var cur = recent.GetValueOrDefault(old.Key)?.Quantity ?? 0;
            if (old.Quantity > 0 && cur * 100m < old.Quantity * (100m - DeclinePct) && old.Key != "0")
                alerts.Add(new(AlertKind.BranchDecline, $"Phân hiệu {old.Name} giảm {Math.Round((old.Quantity - cur) * 100m / old.Quantity, 0)}% trong 4 tuần gần nhất so 4 tuần trước",
                    $"/admin/dieu-hanh/phan-hieu/{old.Key}", $"−{Math.Round((old.Quantity - cur) * 100m / old.Quantity, 0)}%", $"Sản lượng 4 tuần của {old.Name}"));
        }

        // Có kế hoạch Đi bán hôm nay, đã qua 10:00 giờ Việt Nam, chưa có phiếu đơn nào
        var local = clock.ToLocal(clock.UtcNow);
        if (DateOnly.FromDateTime(local) == today && TimeOnly.FromDateTime(local) >= NoVisitAfter)
        {
            var reps = scope.Reps(s).Select(u => u.Id);
            var visited = SalesQuery.ValidVisits(db.Visits).Where(v => v.BusinessDate == today).Select(v => v.RepId);
            var idle = await db.PlanDays.AsNoTracking().Where(d => d.Date == today && d.DayType == PlanDayType.Field && reps.Contains(d.WeeklyPlan.RepId) && !visited.Contains(d.WeeklyPlan.RepId))
                .Select(d => new { d.WeeklyPlan.RepId, d.WeeklyPlan.Rep.FullName }).Distinct().OrderBy(x => x.FullName).ToListAsync();
            alerts.AddRange(idle.Select(x => new Alert(AlertKind.NoVisitToday, $"{x.FullName} có kế hoạch đi bán hôm nay, đã qua 10 giờ chưa có phiếu đơn", $"/admin/doi-ngu/{x.RepId}", "0 phiếu", $"{x.FullName}, hôm nay")));
        }
        return alerts;
    }

    /// <summary>Khối KPI tháng chứa ngày to (chỉ khi được xem điểm). Tháng đó chưa có điểm thì lấy tháng trước.</summary>
    private async Task<KpiBlock?> KpiAsync(UserScope s, DateOnly to)
    {
        if (!access.CanViewScores(s)) return null;
        foreach (var d in new[] { to, to.AddMonths(-1) })
        {
            var board = await kpi.MonthBoardAsync(s, d.Year, d.Month, null, null);
            var scored = board.Rows.Where(r => r.Total is not null).ToList();
            if (scored.Count == 0) continue;
            var ranked = board.Rows.Where(r => r.Rank is not null).OrderBy(r => r.Rank).ToList();
            return new(d.Year, d.Month, Math.Round(scored.Average(r => r.Total!.Value), 1, MidpointRounding.AwayFromZero), ranked.Take(5).ToList(),
                ranked.Skip(5).TakeLast(5).Reverse().ToList(),
                board.Branches.Where(b => b.Rank == 1).Select(b => b.Name).FirstOrDefault());
        }
        return new(to.Year, to.Month, null, [], [], null);
    }
}
