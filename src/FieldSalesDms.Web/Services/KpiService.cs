using FieldSalesDms.Web.Data;
using FieldSalesDms.Web.Data.Seed;
using FieldSalesDms.Web.Domain;
using Microsoft.EntityFrameworkCore;

namespace FieldSalesDms.Web.Services;

/// <summary>Một KPI đã đo: thực tế, mục tiêu (hoặc mốc), nguồn mục tiêu, lý do chưa chấm được (BR-183).</summary>
public sealed record KpiMeasure(string Code, decimal? Actual, decimal? Target, string? MissingReason, string? TargetSource = null);

/// <summary>
/// KPI tháng của chuyên viên (BR-110..116). Phần đo ở file này, phần lưu, chốt, tính lại ở KpiService.Persist.cs.
/// Kỳ đo = [đầu tháng, min(cuối tháng, asOf, ngày nghỉ việc)]; phiếu = <see cref="SalesQuery.ValidVisits"/>; ngày = ngày nghiệp vụ (giờ Việt Nam).
/// Không có người dùng (job, M7 gọi): đọc thẳng theo repId, không trả dữ liệu ra giao diện; trang đọc qua KpiReadService có ScopeService.
/// </summary>
public partial class KpiService(AppDbContext db, BaselineService baselines, CoverageService coverage, SettingService settings,
    IStockAccuracySource stockAccuracy, IClock clock, ILogger<KpiService> log)
{
    /// <summary>Độ phủ toàn phòng theo (sản phẩm, ngày): tính một lần cho cả lượt chấm nhiều chuyên viên.</summary>
    private readonly Dictionary<(int ProductId, DateOnly AsOf), decimal> _department = [];

    public async Task<IReadOnlyList<KpiMeasure>> MeasureAsync(Guid repId, int year, int month, DateOnly asOf, CancellationToken ct = default)
    {
        var (monthStart, monthEnd) = BaselineService.MonthRange(year, month);
        var rep = await db.Users.AsNoTracking().Where(u => u.Id == repId).Select(u => new { u.StartDate, u.EndDate }).SingleAsync(ct);
        var from = rep.StartDate is { } sd && sd > monthStart ? sd : monthStart;
        var to = new[] { monthEnd, asOf, rep.EndDate ?? monthEnd }.Min();

        var defs = await db.KpiDefinitions.AsNoTracking().ToDictionaryAsync(k => k.Code, ct);
        var overrides = await db.KpiTargets.AsNoTracking().Where(t => t.RepId == repId && t.Year == year && t.Month == month).ToDictionaryAsync(t => t.KpiCode, t => t.Target, ct);
        (decimal? Target, string? Source) TargetOf(string code) =>
            overrides.TryGetValue(code, out var o) ? (o, KpiTargetSource.RepOverride) : (defs.GetValueOrDefault(code)?.DefaultTarget, KpiTargetSource.Default);
        KpiMeasure Fixed(string code, decimal? actual, string? missing = null)
        {
            var (t, src) = TargetOf(code);
            return new(code, actual is { } a ? Math.Round(a, 2, MidpointRounding.AwayFromZero) : null, t, missing, src);
        }

        var visits = SalesQuery.ValidVisits(db.Visits).AsNoTracking().Where(v => v.RepId == repId && v.BusinessDate >= from && v.BusinessDate <= to);
        var stats = (await visits.GroupBy(_ => 1).Select(g => new
        {
            Total = g.Count(),
            Sold = g.Count(v => v.Result == VisitResult.Sold),
            Clean = g.Count(v => v.EntryMode == EntryMode.OnSite && (v.Flags & (VisitFlags.FarFromOutlet | VisitFlags.NoGps)) == 0),
        }).ToListAsync(ct)).SingleOrDefault() ?? new { Total = 0, Sold = 0, Clean = 0 };
        var lines = SalesQuery.ValidLines(db).Where(l => l.Visit.RepId == repId && l.Visit.BusinessDate >= from && l.Visit.BusinessDate <= to);
        var sales = (await lines.GroupBy(_ => 1).Select(g => new { Rev = g.Sum(l => l.Amount), Qty = g.Sum(l => l.Quantity) }).ToListAsync(ct)).SingleOrDefault();
        var wd = await baselines.GetWorkDaysAsync(repId, year, month, asOf);
        var baseline = await baselines.ForRepAsync(repId, year, month, asOf);
        var baseSrc = baseline?.Source == BaselineSource.SameMonthLastYear ? KpiTargetSource.SameMonthLastYear : KpiTargetSource.Last3MonthAverage;

        var result = new List<KpiMeasure>
        {
            // K01, K02: mốc tự tính (BR-114), không có mục tiêu đặt tay
            baseline is null ? new("K01", sales?.Rev ?? 0, null, KpiMissing.NoBaseline) : new("K01", sales?.Rev ?? 0, baseline.Revenue, null, baseSrc),
            baseline is null ? new("K02", sales?.Qty ?? 0, null, KpiMissing.NoBaseline) : new("K02", sales?.Qty ?? 0, baseline.Quantity, null, baseSrc),
            await MeasureK03Async(repId, to, ct),
            wd.WorkingDays == 0 ? Fixed("K04", null, KpiMissing.NoWorkingDays) : Fixed("K04", (decimal)stats.Total / wd.WorkingDays),
            await MeasureK05Async(repId, visits, ct) is { } k05 ? Fixed("K05", k05) : Fixed("K05", null, KpiMissing.NoOutlets),
            Fixed("K06", stats.Total == 0 ? 0 : 100m * stats.Sold / stats.Total),
            Fixed("K07", await MeasureK07Async(repId, monthStart, monthEnd, visits, ct)),
            Fixed("K08", stats.Total == 0 ? 0 : 100m * stats.Clean / stats.Total),
            wd.WorkingDays == 0 ? Fixed("K09", null, KpiMissing.NoWorkingDays) : Fixed("K09", 100m * await MeasureK09Async(repId, wd.Days, ct) / wd.WorkingDays),
            Fixed("K10", await MeasureK10Async(repId, from, to, ct)),
            Fixed("K11", await MeasureK11Async(repId, from, to, ct)),
        };
        var counts = await stockAccuracy.GetApprovedLinesAsync(repId, year, month, ct);
        result.Add(counts is null ? Fixed("K12", null, KpiMissing.AwaitingSettlement) : Fixed("K12", KpiFormulas.StockAccuracy(counts)));
        return result;
    }

    /// <summary>
    /// K03: trung bình độ phủ của chuyên viên trên các sản phẩm đang MỚI, so với trung bình độ phủ toàn phòng của chính các sản phẩm đó (BR-85, BR-111).
    /// Sản phẩm toàn phòng chưa điểm nào mua thì bỏ; không còn sản phẩm nào thì K03 không vào tổng tháng đó.
    /// </summary>
    private async Task<KpiMeasure> MeasureK03Async(Guid repId, DateOnly asOf, CancellationToken ct)
    {
        var days = await settings.GetIntAsync("NewProductDays", 90);
        var from = asOf.AddDays(-days + 1);
        var candidates = await db.Products.AsNoTracking().Where(p => p.LaunchDate != null && p.LaunchDate >= from && p.LaunchDate <= asOf).ToListAsync(ct);
        var fresh = candidates.Where(p => ProductRules.IsNew(p, asOf, days)).ToList();
        if (fresh.Count == 0) return new("K03", null, null, KpiMissing.NoNewProduct, KpiTargetSource.DepartmentAverage);

        var rows = new List<(decimal Rep, decimal Dept)>();
        foreach (var p in fresh)
        {
            if (!_department.TryGetValue((p.Id, asOf), out var dept))
                _department[(p.Id, asOf)] = dept = (await coverage.ForProductAsync(UserScope.System, p.Id, CoverageGroup.Total, asOf))?.Department.Percent ?? 0;
            if (dept <= 0) continue;
            rows.Add(((await coverage.ForRepAsync(UserScope.System, p.Id, repId, asOf)).Percent, dept));
        }
        if (rows.Count == 0) return new("K03", null, null, KpiMissing.NoDepartmentCoverage, KpiTargetSource.DepartmentAverage);
        return new("K03", Math.Round(rows.Average(r => r.Rep), 2, MidpointRounding.AwayFromZero),
            Math.Round(rows.Average(r => r.Dept), 2, MidpointRounding.AwayFromZero), null, KpiTargetSource.DepartmentAverage);
    }

    /// <summary>K05: % điểm đang giao cho chuyên viên (bỏ Đóng cửa, Lưu trữ, đã gộp — BR-138) có ít nhất một phiếu của người đó trong kỳ. Không có điểm nào thì null.</summary>
    private async Task<decimal?> MeasureK05Async(Guid repId, IQueryable<Visit> visits, CancellationToken ct)
    {
        var outlets = db.Outlets.Where(o => o.AssignedRepId == repId && o.MergedIntoId == null
            && o.LifecycleStage != LifecycleStage.Closed && o.LifecycleStage != LifecycleStage.Archived);
        var total = await outlets.CountAsync(ct);
        if (total == 0) return null;
        var visited = await outlets.CountAsync(o => visits.Any(v => v.OutletId == o.Id), ct);
        return 100m * visited / total;
    }

    /// <summary>K07: điểm do chuyên viên tạo trong tháng (ngày giờ Việt Nam) có ít nhất một phiếu bán của người đó trong kỳ.</summary>
    private async Task<decimal> MeasureK07Async(Guid repId, DateOnly monthStart, DateOnly monthEnd, IQueryable<Visit> visits, CancellationToken ct)
    {
        var (fromUtc, toUtc) = (clock.StartOfDayUtc(monthStart), clock.StartOfDayUtc(monthEnd.AddDays(1)));
        return await db.Outlets.CountAsync(o => o.CreatedById == repId && o.CreatedAtUtc >= fromUtc && o.CreatedAtUtc < toUtc
            && visits.Any(v => v.OutletId == o.Id && v.Result == VisitResult.Sold), ct);
    }

    /// <summary>
    /// K11 (BR-111): yêu cầu bổ sung có hạn trong kỳ, % được bổ sung đúng hạn (lần bổ sung gần nhất, theo ngày giờ Việt Nam, không sau hạn).
    /// Không có yêu cầu nào thì 100%.
    /// </summary>
    private async Task<decimal> MeasureK11Async(Guid repId, DateOnly from, DateOnly to, CancellationToken ct)
    {
        var rows = await db.SupplementRequests.AsNoTracking().Where(r => r.RepId == repId && r.DueDate >= from && r.DueDate <= to)
            .Select(r => new { r.DueDate, r.RespondedAtUtc }).ToListAsync(ct);
        if (rows.Count == 0) return 100m;
        return 100m * rows.Count(r => r.RespondedAtUtc is { } at && clock.BusinessDate(at) <= r.DueDate) / rows.Count;
    }

    /// <summary>K09: số ngày làm việc có chốt ngày trước 00:00 hôm sau (giờ Việt Nam).</summary>
    private async Task<int> MeasureK09Async(Guid repId, IReadOnlyList<DateOnly> days, CancellationToken ct)
    {
        if (days.Count == 0) return 0;
        var (first, last) = (days[0], days[^1]);
        var closes = await db.DayCloses.AsNoTracking().Where(c => c.RepId == repId && c.BusinessDate >= first && c.BusinessDate <= last)
            .Select(c => new { c.BusinessDate, c.ClosedAtUtc }).ToListAsync(ct);
        return closes.Count(c => days.Contains(c.BusinessDate) && c.ClosedAtUtc < clock.StartOfDayUtc(c.BusinessDate.AddDays(1)));
    }

    /// <summary>
    /// K10 = (tỷ lệ tuần trình kế hoạch đúng hạn + tỷ lệ thực hiện kế hoạch BR-17) / 2 × 100.
    /// Tuần: các thứ Hai trong kỳ; thiếu kế hoạch tính là không đúng hạn. Thực hiện: ngày Đi bán trong kỳ có phiếu ở ít nhất một xã đã lên kế hoạch;
    /// không có ngày Đi bán nào thì 0. Kỳ không có thứ Hai nào (ví dụ mới qua ngày đầu tháng) thì chỉ lấy phần thực hiện.
    /// </summary>
    private async Task<decimal> MeasureK10Async(Guid repId, DateOnly from, DateOnly to, CancellationToken ct)
    {
        var mondays = new List<DateOnly>();
        for (var d = from; d <= to; d = d.AddDays(1)) if (d.DayOfWeek == DayOfWeek.Monday) mondays.Add(d);
        var onTime = mondays.Count == 0 ? 0 : await db.WeeklyPlans.CountAsync(p => p.RepId == repId && mondays.Contains(p.WeekStart)
            && p.Status == PlanStatus.Submitted && !p.IsLate, ct);

        var fieldDays = db.PlanDays.Where(d => d.WeeklyPlan.RepId == repId && d.DayType == PlanDayType.Field && d.Date >= from && d.Date <= to);
        var field = await fieldDays.CountAsync(ct);
        var valid = SalesQuery.ValidVisits(db.Visits).Where(v => v.RepId == repId);
        var done = field == 0 ? 0 : await fieldDays.CountAsync(d => valid.Any(v => v.BusinessDate == d.Date && d.Communes.Any(c => c.CommuneId == v.Outlet.CommuneId)), ct);
        var execution = field == 0 ? 0 : (decimal)done / field;
        return mondays.Count == 0 ? execution * 100 : ((decimal)onTime / mondays.Count + execution) / 2 * 100;
    }

    /// <summary>Tên KPI hiện trên giao diện (không hiện mã nội bộ).</summary>
    public static string NameOf(string code) => DefaultKpis.NameOf(code);
}
