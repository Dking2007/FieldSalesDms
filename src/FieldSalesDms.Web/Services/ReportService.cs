using System.Globalization;
using FieldSalesDms.Web.Data;
using FieldSalesDms.Web.Domain;
using Microsoft.EntityFrameworkCore;

namespace FieldSalesDms.Web.Services;

/// <summary>Cách nhóm của báo cáo tổng hợp (A9), tổng quan (A1), điều hành.</summary>
public enum SalesGroupBy { Rep, Branch, Province, Area, Product, Day, Week, Month }

/// <summary>Mẫu báo cáo tổng hợp (A9). Slug là đường dẫn: theo-chuyen-vien, theo-phan-hieu, theo-san-pham, theo-ky, nhap-tai-cho, thuc-hien-ke-hoach.</summary>
public enum ReportKind { ByRep, ByBranch, ByProduct, ByPeriod, OnSiteRate, PlanExecution }

/// <summary>
/// Một dòng số bán. Visits đếm cả phiếu không bán; OutletsWithOrder: số điểm khác nhau có đơn trong kỳ; SpreadPoints ("điểm rải", BR-154):
/// cộng theo từng ngày số điểm có đơn ngày đó (một điểm mua 2 ngày tính 2).
/// </summary>
public sealed record SalesRow(string Key, string Name, decimal Revenue, int Quantity, int Visits, int SoldVisits, int OutletsWithOrder, int SpreadPoints);

/// <summary>
/// Một người, kỳ đang xem so với cùng kỳ năm trước (Báo cáo của Giám sát). Chỉ để thấy xu hướng, không phải mức phải đạt (BR-114).
/// LastYearToDate: năm trước tới cùng ngày; LastYearFull: cả kỳ năm trước; Elapsed: phần ngày làm việc của kỳ đã qua.
/// </summary>
public sealed record RepYearOnYear(Guid RepId, string Name, int Sold, int LastYearToDate, int LastYearFull, decimal Elapsed)
{
    public int? Pct => LastYearToDate > 0 ? (int)Math.Round(Sold * 100m / LastYearToDate, 0, MidpointRounding.AwayFromZero) : null;
}

public sealed record SalesTotals(decimal Revenue, int Quantity, int Visits, int SoldVisits, int OutletsWithOrder, int SpreadPoints)
{
    public static readonly SalesTotals Zero = new(0, 0, 0, 0, 0, 0);
}

/// <summary>
/// Kết quả của tôi (F15, BR-118): doanh thu, sản lượng tháng này tới asOf so với tháng trước và cùng kỳ năm trước tới cùng ngày, của chính chuyên viên.
/// Cùng kỳ null khi năm trước chuyên viên chưa có phiếu đơn nào trong khoảng đó. Không có điểm KPI, xếp loại, xếp hạng.
/// </summary>
public sealed record MyResult(decimal Revenue, int Quantity, decimal PrevMonthRevenue, int PrevMonthQuantity, decimal? LastYearRevenue, int? LastYearQuantity,
    int VisitsToday, int VisitsThisWeek, IReadOnlyList<(DateOnly Date, int Quantity)> LastDays)
{
    public DateOnly AsOf { get; init; }
}

/// <summary>Tỷ lệ nhập tại chỗ theo chuyên viên: tại chỗ đúng vị trí, tại chỗ sai vị trí hoặc không có GPS, nhập bù.</summary>
public sealed record OnSiteRow(Guid RepId, string Name, string Branch, int Visits, int OnSite, int WrongPlace, int Backfilled)
{
    public decimal? OnSitePct => Visits == 0 ? null : Math.Round(100m * OnSite / Visits, 1);
}

/// <summary>Thực hiện kế hoạch theo chuyên viên (BR-17): ngày Đi bán có phiếu ở xã đã lên kế hoạch / số ngày Đi bán; tuần trình đúng hạn / số tuần.</summary>
public sealed record PlanExecRow(Guid RepId, string Name, string Branch, int Weeks, int WeeksOnTime, int FieldDays, int FieldDaysDone)
{
    public decimal? ExecutionPct => FieldDays == 0 ? null : Math.Round(100m * FieldDaysDone / FieldDays, 1);
}

/// <summary>
/// Nguồn số bán hàng chung (BR-222) cho Báo cáo tổng hợp (A9), Tổng quan (A1), Điều hành, KPI và màn Kết quả của tôi: số bao, doanh thu cộng từ
/// <see cref="ChainFacts.Sales"/> (phiếu đã vào sổ, chưa hủy, trong phạm vi); lượt ghé đếm phiếu hợp lệ (<see cref="SalesQuery.ValidVisits"/>) trong phạm vi.
/// Vì vậy A1, A5 (cột Bán), A9 và chuỗi hàng luôn cùng một số. Kỳ do nơi gọi quyết định (đã cắt tới hôm nay hay hôm qua).
/// </summary>
public partial class ReportService(AppDbContext db, ScopeService scope, ChainFacts chain, SettingService settings, UploadService uploads, IClock clock)
{
    private static readonly CultureInfo Vi = CultureInfo.GetCultureInfo("vi-VN");

    public static string Slug(ReportKind k) => k switch
    {
        ReportKind.ByRep => "theo-chuyen-vien", ReportKind.ByBranch => "theo-phan-hieu", ReportKind.ByProduct => "theo-san-pham",
        ReportKind.ByPeriod => "theo-ky", ReportKind.OnSiteRate => "nhap-tai-cho", _ => "thuc-hien-ke-hoach",
    };

    public static ReportKind? FromSlug(string? slug) => Enum.GetValues<ReportKind>().Cast<ReportKind?>().FirstOrDefault(k => Slug(k!.Value) == slug);

    public static string Title(ReportKind k) => k switch
    {
        ReportKind.ByRep => "Doanh số theo chuyên viên", ReportKind.ByBranch => "Theo phân hiệu", ReportKind.ByProduct => "Theo sản phẩm",
        ReportKind.ByPeriod => "Theo kỳ", ReportKind.OnSiteRate => "Tỷ lệ nhập tại chỗ", _ => "Thực hiện kế hoạch",
    };

    public static string Intro(ReportKind k) => k switch
    {
        ReportKind.ByRep => "Sản lượng, doanh thu, lượt ghé, điểm rải từng người",
        ReportKind.ByBranch => "Số bán và điểm có đơn từng phân hiệu",
        ReportKind.ByProduct => "Sản lượng, doanh thu, số điểm mua từng sản phẩm",
        ReportKind.ByPeriod => "Từng ngày, tuần hoặc tháng trong kỳ",
        ReportKind.OnSiteRate => "Phiếu tại chỗ đúng vị trí, sai vị trí, nhập bù",
        _ => "Ngày đi đúng xã đã định, kế hoạch trình đúng hạn",
    };

    private sealed record LineAgg(Guid RepId, int OutletId, int CommuneId, int ProvinceId, int ProductId, DateOnly Date, int Qty, decimal Amount);
    private sealed record VisitAgg(Guid RepId, int OutletId, int CommuneId, int ProvinceId, DateOnly Date, int Visits, int Sold);

    private IQueryable<Guid> RepsOf(UserScope s, int? branchId, Guid? repId) =>
        scope.Users(s).Where(u => (branchId == null || u.BranchId == branchId) && (repId == null || u.Id == repId)).Select(u => u.Id);

    private async Task<(List<LineAgg> Lines, List<VisitAgg> Visits)> LoadAsync(UserScope s, DateOnly from, DateOnly to, int? branchId, Guid? repId)
    {
        var filtered = branchId is not null || repId is not null;
        var reps = RepsOf(s, branchId, repId);
        var sales = chain.Sales(s).Where(f => f.Date >= from && f.Date <= to);
        if (filtered) sales = sales.Where(f => reps.Contains(f.RepId));
        var lines = (await sales.GroupBy(f => new { f.RepId, f.OutletId, f.CommuneId, f.ProvinceId, f.ProductId, f.Date })
            .Select(g => new { g.Key.RepId, g.Key.OutletId, g.Key.CommuneId, g.Key.ProvinceId, g.Key.ProductId, g.Key.Date, Qty = g.Sum(x => x.Qty), Amount = g.Sum(x => x.Amount) })
            .ToListAsync()).Select(x => new LineAgg(x.RepId, x.OutletId, x.CommuneId, x.ProvinceId, x.ProductId, x.Date, x.Qty, x.Amount)).ToList();

        var visits = scope.ByRep(s, SalesQuery.ValidVisits(db.Visits)).Where(v => v.BusinessDate >= from && v.BusinessDate <= to);
        if (filtered) visits = visits.Where(v => reps.Contains(v.RepId));
        var vs = (await visits.GroupBy(v => new { v.RepId, v.OutletId, v.Outlet.CommuneId, v.Outlet.Commune.ProvinceId, v.BusinessDate })
            .Select(g => new { g.Key.RepId, g.Key.OutletId, g.Key.CommuneId, g.Key.ProvinceId, g.Key.BusinessDate, N = g.Count(), Sold = g.Count(v => v.Result == VisitResult.Sold) })
            .ToListAsync()).Select(x => new VisitAgg(x.RepId, x.OutletId, x.CommuneId, x.ProvinceId, x.BusinessDate, x.N, x.Sold)).ToList();
        return (lines, vs);
    }

    /// <summary>Số bán trong [from, to] nhóm theo by, trong phạm vi người xem (BR-53). Lọc thêm phân hiệu hoặc chuyên viên nếu có.</summary>
    /// <summary>
    /// Từng chuyên viên: bán trong kỳ (tới ngày to) so với cùng kỳ năm trước. Cùng một nguồn với bảng "Doanh số theo chuyên viên" (BR-222).
    /// Người có số năm nay hoặc năm trước đều hiện; người mới chưa có năm trước thì không có phần trăm.
    /// </summary>
    public async Task<IReadOnlyList<RepYearOnYear>> RepsVsLastYearAsync(UserScope s, Period period, DateOnly to, int? branchId = null)
    {
        to = to < period.From ? period.From : to > period.To ? period.To : to;
        var ly = period.SameLastYear();
        var lyTo = ly.From.AddDays(to.DayNumber - period.From.DayNumber);
        if (lyTo > ly.To) lyTo = ly.To;
        var now = await SalesSummaryAsync(s, period.From, to, SalesGroupBy.Rep, branchId);
        var full = (await SalesSummaryAsync(s, ly.From, ly.To, SalesGroupBy.Rep, branchId)).ToDictionary(r => r.Key);
        var toDate = (await SalesSummaryAsync(s, ly.From, lyTo, SalesGroupBy.Rep, branchId)).ToDictionary(r => r.Key, r => r.Quantity);
        var total = WorkCalendar.Count(period.From, period.To);
        var elapsed = total == 0 ? 1m : Math.Min(1m, (decimal)WorkCalendar.Count(period.From, to) / total);
        return now.Select(r => r.Key).Concat(full.Keys).Distinct().Where(k => Guid.TryParse(k, out _)).Select(k =>
            {
                var cur = now.FirstOrDefault(r => r.Key == k);
                return new RepYearOnYear(Guid.Parse(k), cur?.Name ?? full[k].Name, cur?.Quantity ?? 0, toDate.GetValueOrDefault(k), full.GetValueOrDefault(k)?.Quantity ?? 0, elapsed);
            })
            .Where(r => r.Sold > 0 || r.LastYearToDate > 0)
            .OrderByDescending(r => r.Pct ?? int.MinValue).ThenByDescending(r => r.Sold).ToList();
    }

    public async Task<IReadOnlyList<SalesRow>> SalesSummaryAsync(UserScope s, DateOnly from, DateOnly to, SalesGroupBy by, int? branchId = null, Guid? repId = null)
    {
        if (by is not (SalesGroupBy.Day or SalesGroupBy.Week or SalesGroupBy.Month)) return await SummaryByKeyAsync(s, from, to, by, branchId, repId);
        var (lines, visits) = await LoadAsync(s, from, to, branchId, repId);
        var repIds = lines.Select(l => l.RepId).Concat(visits.Select(v => v.RepId)).Distinct().ToList();
        var reps = by is SalesGroupBy.Rep or SalesGroupBy.Branch
            ? await db.Users.AsNoTracking().Where(u => repIds.Contains(u.Id)).Select(u => new { u.Id, u.FullName, u.BranchId, Branch = u.Branch != null ? u.Branch.Name : null }).ToDictionaryAsync(u => u.Id)
            : null;
        Dictionary<int, (int Id, string Name)>? areaOf = null;
        if (by == SalesGroupBy.Area)
        {
            var communes = lines.Select(l => l.CommuneId).Concat(visits.Select(v => v.CommuneId)).Distinct().ToList();
            areaOf = (await db.SalesAreaCommunes.AsNoTracking().Where(x => communes.Contains(x.CommuneId) && x.SalesArea.IsActive)
                .Select(x => new { x.CommuneId, x.SalesAreaId, x.SalesArea.Name }).ToListAsync())
                .GroupBy(x => x.CommuneId).ToDictionary(g => g.Key, g => (g.First().SalesAreaId, g.First().Name));
        }
        var names = by switch
        {
            SalesGroupBy.Province => await db.Provinces.AsNoTracking().ToDictionaryAsync(p => p.Id.ToString(), p => p.Name),
            SalesGroupBy.Product => await db.Products.AsNoTracking().ToDictionaryAsync(p => p.Id.ToString(), p => p.Name),
            _ => null,
        };

        (string Key, string Name) KeyOf(Guid rep, int commune, int province, int? product, DateOnly date) => by switch
        {
            SalesGroupBy.Rep => (rep.ToString(), reps![rep].FullName),
            SalesGroupBy.Branch => (reps![rep].BranchId?.ToString() ?? "0", reps[rep].Branch ?? "Chưa có phân hiệu"),
            SalesGroupBy.Province => (province.ToString(), names!.GetValueOrDefault(province.ToString(), "")),
            SalesGroupBy.Area => areaOf!.TryGetValue(commune, out var a) ? (a.Id.ToString(), a.Name) : ("0", "Chưa vào khu vực"),
            SalesGroupBy.Product => (product?.ToString() ?? "", product is { } p ? names!.GetValueOrDefault(p.ToString(), "") : ""),
            SalesGroupBy.Day => (date.ToString("yyyy-MM-dd"), date.ToString("dd/MM/yyyy")),
            SalesGroupBy.Week => (WeekMath.WeekStartOf(date).ToString("yyyy-MM-dd"), $"Tuần {ISOWeek.GetWeekOfYear(date.ToDateTime(TimeOnly.MinValue))}, từ {WeekMath.WeekStartOf(date):dd/MM}"),
            _ => ($"{date:yyyy-MM}", $"Tháng {date.Month}/{date.Year}"),
        };

        var lineGroups = lines.GroupBy(l => KeyOf(l.RepId, l.CommuneId, l.ProvinceId, l.ProductId, l.Date)).ToDictionary(g => g.Key, g => g.ToList());
        // Theo sản phẩm: lượt ghé là số phiếu có bán sản phẩm đó (một phiếu một điểm một ngày, nên đếm theo dòng đã gộp)
        var visitGroups = by == SalesGroupBy.Product ? null : visits.GroupBy(v => KeyOf(v.RepId, v.CommuneId, v.ProvinceId, null, v.Date)).ToDictionary(g => g.Key, g => g.ToList());
        var keys = lineGroups.Keys.Union(visitGroups?.Keys ?? Enumerable.Empty<(string Key, string Name)>()).ToList();
        var rows = keys.Select(k =>
        {
            var ls = lineGroups.GetValueOrDefault(k) ?? [];
            var vs = visitGroups?.GetValueOrDefault(k);
            var spread = ls.Select(l => (l.Date, l.OutletId)).Distinct().Count();
            return new SalesRow(k.Key, k.Name, ls.Sum(l => l.Amount), ls.Sum(l => l.Qty), vs?.Sum(v => v.Visits) ?? spread, vs?.Sum(v => v.Sold) ?? spread,
                ls.Select(l => l.OutletId).Distinct().Count(), spread);
        });
        return by is SalesGroupBy.Day or SalesGroupBy.Week or SalesGroupBy.Month
            ? rows.OrderBy(r => r.Key).ToList()
            : rows.OrderByDescending(r => r.Quantity).ThenByDescending(r => r.Visits).ThenBy(r => r.Name).ToList();
    }

    /// <summary>Số bao theo sản phẩm × ngày trong [from, to], trong phạm vi (cho xu hướng tuần).</summary>
    public async Task<IReadOnlyList<(int ProductId, DateOnly Date, int Qty)>> DailyByProductAsync(UserScope s, DateOnly from, DateOnly to) =>
        (await chain.Sales(s).Where(f => f.Date >= from && f.Date <= to).GroupBy(f => new { f.ProductId, f.Date })
            .Select(g => new { g.Key.ProductId, g.Key.Date, Qty = g.Sum(x => x.Qty) }).ToListAsync())
        .Select(x => (x.ProductId, x.Date, x.Qty)).ToList();

    /// <summary>Số bao theo xã × ngày trong [from, to], trong phạm vi (đường 8 tuần ở màn Điều hành).</summary>
    public async Task<IReadOnlyList<(int CommuneId, DateOnly Date, int Qty)>> DailyByCommuneAsync(UserScope s, DateOnly from, DateOnly to) =>
        (await chain.Sales(s).Where(f => f.Date >= from && f.Date <= to).GroupBy(f => new { f.CommuneId, f.Date })
            .Select(g => new { g.Key.CommuneId, g.Key.Date, Qty = g.Sum(x => x.Qty) }).ToListAsync())
        .Select(x => (x.CommuneId, x.Date, x.Qty)).ToList();

    /// <summary>Số bao theo chuyên viên × ngày trong [from, to], trong phạm vi (cột 7 ngày ở màn Đội ngũ).</summary>
    public async Task<IReadOnlyList<(Guid RepId, DateOnly Date, int Qty)>> DailyByRepAsync(UserScope s, DateOnly from, DateOnly to) =>
        (await chain.Sales(s).Where(f => f.Date >= from && f.Date <= to).GroupBy(f => new { f.RepId, f.Date })
            .Select(g => new { g.Key.RepId, g.Key.Date, Qty = g.Sum(x => x.Qty) }).ToListAsync())
        .Select(x => (x.RepId, x.Date, x.Qty)).ToList();

    /// <summary>Số bao theo điểm bán trong [from, to], chỉ các xã cho trước (bản đồ điều hành cấp Khu vực).</summary>
    public async Task<Dictionary<int, int>> QuantityByOutletAsync(UserScope s, DateOnly from, DateOnly to, IReadOnlyCollection<int> communes) =>
        await chain.Sales(s).Where(f => f.Date >= from && f.Date <= to && communes.Contains(f.CommuneId)).GroupBy(f => f.OutletId)
            .Select(g => new { g.Key, Qty = g.Sum(x => x.Qty) }).ToDictionaryAsync(x => x.Key, x => x.Qty);

    /// <summary>Tổng của cả phạm vi (hoặc một phân hiệu, một chuyên viên) trong [from, to], cùng cách đếm với SalesSummaryAsync.</summary>
    public async Task<SalesTotals> TotalsAsync(UserScope s, DateOnly from, DateOnly to, int? branchId = null, Guid? repId = null)
    {
        // Cộng ngay trong CSDL (M6 Task 18): một năm dữ liệu là hàng trăm nghìn dòng, không kéo về máy chủ ứng dụng.
        var (sales, visits) = Facts(s, from, to, branchId, repId);
        // Điểm rải = số cặp (ngày, điểm bán) khác nhau; ghép cặp thành một số để đếm trong cùng một lần quét.
        var line = (await sales.GroupBy(f => 1).Select(g => new
        {
            Qty = g.Sum(x => x.Qty), Amount = g.Sum(x => x.Amount), Outlets = g.Select(x => x.OutletId).Distinct().Count(),
            Spread = g.Select(x => ((long)x.Date.Year * 400 + x.Date.DayOfYear) * 100_000_000L + x.OutletId).Distinct().Count(),
        }).ToListAsync()).SingleOrDefault();
        var spread = line?.Spread ?? 0;
        var v = (await visits.GroupBy(x => 1).Select(g => new { N = g.Count(), Sold = g.Count(x => x.Result == VisitResult.Sold) }).ToListAsync()).SingleOrDefault();
        return new(line?.Amount ?? 0, line?.Qty ?? 0, v?.N ?? 0, v?.Sold ?? 0, line?.Outlets ?? 0, spread);
    }

    /// <summary>Dòng bán và phiếu đơn hợp lệ trong [from, to], phạm vi người xem, lọc thêm phân hiệu hoặc chuyên viên.</summary>
    private (IQueryable<SaleFact> Sales, IQueryable<Visit> Visits) Facts(UserScope s, DateOnly from, DateOnly to, int? branchId, Guid? repId)
    {
        var reps = RepsOf(s, branchId, repId);
        var sales = chain.Sales(s).Where(f => f.Date >= from && f.Date <= to);
        var visits = scope.ByRep(s, SalesQuery.ValidVisits(db.Visits)).Where(v => v.BusinessDate >= from && v.BusinessDate <= to);
        if (branchId is not null || repId is not null) (sales, visits) = (sales.Where(f => reps.Contains(f.RepId)), visits.Where(v => reps.Contains(v.RepId)));
        return (sales, visits);
    }

    private sealed record KeyOutlet(string Key, int OutletId, int Qty, decimal Amount, int Days);
    private sealed record KeyVisits(string Key, int N, int Sold);

    /// <summary>
    /// Số bán theo chuyên viên, phân hiệu, tỉnh, khu vực, sản phẩm, gộp trong CSDL theo (khóa, điểm bán): điểm có đơn = số điểm khác nhau của khóa,
    /// điểm rải = tổng số ngày có đơn của từng điểm (một điểm một ngày thuộc đúng một khóa nên cộng được). Khu vực gộp theo xã rồi đổi sang khu vực.
    /// </summary>
    private async Task<IReadOnlyList<SalesRow>> SummaryByKeyAsync(UserScope s, DateOnly from, DateOnly to, SalesGroupBy by, int? branchId, Guid? repId)
    {
        var (sales, visits) = Facts(s, from, to, branchId, repId);
        List<KeyOutlet> lines;
        List<KeyVisits>? vs = null;
        switch (by)
        {
            case SalesGroupBy.Rep:
                lines = (await sales.GroupBy(f => new { f.RepId, f.OutletId }).Select(g => new { g.Key.RepId, g.Key.OutletId, Qty = g.Sum(x => x.Qty), Amount = g.Sum(x => x.Amount), Days = g.Select(x => x.Date).Distinct().Count() }).ToListAsync())
                    .Select(x => new KeyOutlet(x.RepId.ToString(), x.OutletId, x.Qty, x.Amount, x.Days)).ToList();
                vs = (await visits.GroupBy(v => v.RepId).Select(g => new { g.Key, N = g.Count(), Sold = g.Count(x => x.Result == VisitResult.Sold) }).ToListAsync())
                    .Select(x => new KeyVisits(x.Key.ToString(), x.N, x.Sold)).ToList();
                break;
            case SalesGroupBy.Branch:
                lines = (await (from f in sales join u in db.Users on f.RepId equals u.Id group f by new { u.BranchId, f.OutletId } into g
                                select new { g.Key.BranchId, g.Key.OutletId, Qty = g.Sum(x => x.Qty), Amount = g.Sum(x => x.Amount), Days = g.Select(x => x.Date).Distinct().Count() }).ToListAsync())
                    .Select(x => new KeyOutlet(x.BranchId?.ToString() ?? "0", x.OutletId, x.Qty, x.Amount, x.Days)).ToList();
                vs = (await visits.GroupBy(v => v.Rep.BranchId).Select(g => new { g.Key, N = g.Count(), Sold = g.Count(x => x.Result == VisitResult.Sold) }).ToListAsync())
                    .Select(x => new KeyVisits(x.Key?.ToString() ?? "0", x.N, x.Sold)).ToList();
                break;
            case SalesGroupBy.Province:
                lines = (await sales.GroupBy(f => new { f.ProvinceId, f.OutletId }).Select(g => new { g.Key.ProvinceId, g.Key.OutletId, Qty = g.Sum(x => x.Qty), Amount = g.Sum(x => x.Amount), Days = g.Select(x => x.Date).Distinct().Count() }).ToListAsync())
                    .Select(x => new KeyOutlet(x.ProvinceId.ToString(), x.OutletId, x.Qty, x.Amount, x.Days)).ToList();
                vs = (await visits.GroupBy(v => v.Outlet.Commune.ProvinceId).Select(g => new { g.Key, N = g.Count(), Sold = g.Count(x => x.Result == VisitResult.Sold) }).ToListAsync())
                    .Select(x => new KeyVisits(x.Key.ToString(), x.N, x.Sold)).ToList();
                break;
            case SalesGroupBy.Area:
                var byCommune = await sales.GroupBy(f => new { f.CommuneId, f.OutletId }).Select(g => new { g.Key.CommuneId, g.Key.OutletId, Qty = g.Sum(x => x.Qty), Amount = g.Sum(x => x.Amount), Days = g.Select(x => x.Date).Distinct().Count() }).ToListAsync();
                var visitsByCommune = await visits.GroupBy(v => v.Outlet.CommuneId).Select(g => new { g.Key, N = g.Count(), Sold = g.Count(x => x.Result == VisitResult.Sold) }).ToListAsync();
                var communes = byCommune.Select(x => x.CommuneId).Concat(visitsByCommune.Select(x => x.Key)).Distinct().ToList();
                var areaOf = (await db.SalesAreaCommunes.AsNoTracking().Where(x => communes.Contains(x.CommuneId) && x.SalesArea.IsActive)
                    .Select(x => new { x.CommuneId, x.SalesAreaId }).ToListAsync()).GroupBy(x => x.CommuneId).ToDictionary(g => g.Key, g => g.Min(x => x.SalesAreaId).ToString());
                lines = byCommune.Select(x => new KeyOutlet(areaOf.GetValueOrDefault(x.CommuneId, "0"), x.OutletId, x.Qty, x.Amount, x.Days)).ToList();
                vs = visitsByCommune.Select(x => new KeyVisits(areaOf.GetValueOrDefault(x.Key, "0"), x.N, x.Sold)).ToList();
                break;
            default: // Product: lượt ghé là số phiếu có bán sản phẩm đó (= điểm rải của sản phẩm)
                lines = (await sales.GroupBy(f => new { f.ProductId, f.OutletId }).Select(g => new { g.Key.ProductId, g.Key.OutletId, Qty = g.Sum(x => x.Qty), Amount = g.Sum(x => x.Amount), Days = g.Select(x => x.Date).Distinct().Count() }).ToListAsync())
                    .Select(x => new KeyOutlet(x.ProductId.ToString(), x.OutletId, x.Qty, x.Amount, x.Days)).ToList();
                break;
        }

        var keys = lines.Select(l => l.Key).Concat(vs?.Select(v => v.Key) ?? []).Distinct().ToList();
        var names = await NamesAsync(by, keys);
        var lineGroups = lines.GroupBy(l => l.Key).ToDictionary(g => g.Key, g => g.ToList());
        var visitGroups = vs?.GroupBy(v => v.Key).ToDictionary(g => g.Key, g => (N: g.Sum(x => x.N), Sold: g.Sum(x => x.Sold)));
        return keys.Select(k =>
        {
            var ls = lineGroups.GetValueOrDefault(k) ?? [];
            var spread = ls.Sum(l => l.Days);
            (int N, int Sold)? v = visitGroups is not null && visitGroups.TryGetValue(k, out var x) ? x : null;
            return new SalesRow(k, names.GetValueOrDefault(k, ""), ls.Sum(l => l.Amount), ls.Sum(l => l.Qty), v?.N ?? spread, v?.Sold ?? spread, ls.Select(l => l.OutletId).Distinct().Count(), spread);
        }).OrderByDescending(r => r.Quantity).ThenByDescending(r => r.Visits).ThenBy(r => r.Name).ToList();
    }

    /// <summary>Tên hiển thị của từng khóa (chuyên viên, phân hiệu, tỉnh, khu vực, sản phẩm).</summary>
    private async Task<Dictionary<string, string>> NamesAsync(SalesGroupBy by, IReadOnlyList<string> keys)
    {
        var ints = keys.Select(k => int.TryParse(k, out var i) ? i : (int?)null).Where(i => i is not null).Select(i => i!.Value).ToList();
        switch (by)
        {
            case SalesGroupBy.Rep:
                var ids = keys.Select(k => Guid.TryParse(k, out var g) ? g : Guid.Empty).ToList();
                return await db.Users.AsNoTracking().Where(u => ids.Contains(u.Id)).ToDictionaryAsync(u => u.Id.ToString(), u => u.FullName);
            case SalesGroupBy.Branch:
                var b = await db.Branches.AsNoTracking().Where(x => ints.Contains(x.Id)).ToDictionaryAsync(x => x.Id.ToString(), x => x.Name);
                b["0"] = "Chưa có phân hiệu";
                return b;
            case SalesGroupBy.Province:
                return await db.Provinces.AsNoTracking().Where(x => ints.Contains(x.Id)).ToDictionaryAsync(x => x.Id.ToString(), x => x.Name);
            case SalesGroupBy.Area:
                var a = await db.SalesAreas.AsNoTracking().Where(x => ints.Contains(x.Id)).ToDictionaryAsync(x => x.Id.ToString(), x => x.Name);
                a["0"] = "Chưa vào khu vực";
                return a;
            default:
                return await db.Products.AsNoTracking().Where(x => ints.Contains(x.Id)).ToDictionaryAsync(x => x.Id.ToString(), x => x.Name);
        }
    }

    /// <summary>Ngày cắt cùng kỳ: cùng số ngày trong tháng, không quá số ngày của tháng đó (31/3 so với 28/2).</summary>
    public static DateOnly SameDayIn(DateOnly monthStart, int day) => new(monthStart.Year, monthStart.Month, Math.Min(day, DateTime.DaysInMonth(monthStart.Year, monthStart.Month)));

    /// <summary>Kết quả của chính người đang xem (chuyên viên, BR-118): không nhận mã chuyên viên khác, lấy theo phạm vi của chính mình.</summary>
    public async Task<MyResult> RepResultAsync(UserScope s, DateOnly asOf)
    {
        if (!s.IsRep) throw new ForbiddenException("Màn này chỉ dành cho chuyên viên bán hàng.");
        var me = s.UserId;
        var month = new DateOnly(asOf.Year, asOf.Month, 1);
        var cur = await TotalsAsync(s, month, asOf, null, me);
        var pm = month.AddMonths(-1);
        var prev = await TotalsAsync(s, pm, SameDayIn(pm, asOf.Day), null, me);
        var ly = month.AddYears(-1);
        var last = await TotalsAsync(s, ly, SameDayIn(ly, asOf.Day), null, me);
        var today = await TotalsAsync(s, asOf, asOf, null, me);
        var week = await TotalsAsync(s, WeekMath.WeekStartOf(asOf), asOf, null, me);
        var from = asOf.AddDays(-11);
        var daily = (await SalesSummaryAsync(s, from, asOf, SalesGroupBy.Day, null, me)).ToDictionary(r => r.Key, r => r.Quantity);
        var days = Enumerable.Range(0, 12).Select(i => from.AddDays(i)).Select(d => (d, daily.GetValueOrDefault(d.ToString("yyyy-MM-dd")))).ToList();
        var hasLastYear = last.Visits > 0;
        return new(cur.Revenue, cur.Quantity, prev.Revenue, prev.Quantity, hasLastYear ? last.Revenue : null, hasLastYear ? last.Quantity : null, today.Visits, week.Visits, days)
        {
            AsOf = asOf,
        };
    }

    /// <summary>Tỷ lệ nhập tại chỗ theo chuyên viên (A9): tại chỗ không có cờ xa điểm bán, không có GPS; tại chỗ có cờ đó; nhập bù.</summary>
    public async Task<IReadOnlyList<OnSiteRow>> OnSiteRateAsync(UserScope s, DateOnly from, DateOnly to, int? branchId = null)
    {
        var reps = RepsOf(s, branchId, null);
        var rows = await scope.ByRep(s, SalesQuery.ValidVisits(db.Visits)).Where(v => v.BusinessDate >= from && v.BusinessDate <= to && reps.Contains(v.RepId))
            .GroupBy(v => new { v.RepId, v.Rep.FullName, Branch = v.Rep.Branch != null ? v.Rep.Branch.Name : "" })
            .Select(g => new
            {
                g.Key.RepId, g.Key.FullName, g.Key.Branch, N = g.Count(),
                Wrong = g.Count(v => v.EntryMode == EntryMode.OnSite && ((v.Flags & VisitFlags.FarFromOutlet) != 0 || (v.Flags & VisitFlags.NoGps) != 0)),
                Back = g.Count(v => v.EntryMode == EntryMode.Backfilled),
            }).ToListAsync();
        return rows.Select(r => new OnSiteRow(r.RepId, r.FullName, r.Branch, r.N, r.N - r.Wrong - r.Back, r.Wrong, r.Back)).OrderBy(r => r.OnSitePct).ThenBy(r => r.Name).ToList();
    }

    /// <summary>Thực hiện kế hoạch (BR-17) theo chuyên viên trong [from, to].</summary>
    public async Task<IReadOnlyList<PlanExecRow>> PlanExecutionAsync(UserScope s, DateOnly from, DateOnly to, int? branchId = null)
    {
        var reps = await scope.Reps(s).AsNoTracking().Where(u => branchId == null || u.BranchId == branchId)
            .Select(u => new { u.Id, u.FullName, Branch = u.Branch != null ? u.Branch.Name : "" }).ToListAsync();
        var ids = reps.Select(r => r.Id).ToList();
        var mondays = new List<DateOnly>();
        for (var d = from; d <= to; d = d.AddDays(1)) if (d.DayOfWeek == DayOfWeek.Monday) mondays.Add(d);
        var onTime = (await db.WeeklyPlans.AsNoTracking().Where(p => ids.Contains(p.RepId) && mondays.Contains(p.WeekStart) && p.Status == PlanStatus.Submitted && !p.IsLate)
            .GroupBy(p => p.RepId).Select(g => new { g.Key, N = g.Count() }).ToListAsync()).ToDictionary(x => x.Key, x => x.N);
        var days = await db.PlanDays.AsNoTracking().Where(d => ids.Contains(d.WeeklyPlan.RepId) && d.DayType == PlanDayType.Field && d.Date >= from && d.Date <= to)
            .Select(d => new { d.WeeklyPlan.RepId, d.Date, Communes = d.Communes.Select(c => c.CommuneId).ToList() }).ToListAsync();
        var visited = (await SalesQuery.ValidVisits(db.Visits).AsNoTracking().Where(v => ids.Contains(v.RepId) && v.BusinessDate >= from && v.BusinessDate <= to)
            .Select(v => new { v.RepId, v.BusinessDate, v.Outlet.CommuneId }).Distinct().ToListAsync()).Select(v => (v.RepId, v.BusinessDate, v.CommuneId)).ToHashSet();
        var field = days.GroupBy(d => d.RepId).ToDictionary(g => g.Key, g => (N: g.Count(), Done: g.Count(d => d.Communes.Any(c => visited.Contains((d.RepId, d.Date, c))))));
        return reps.Select(r => new PlanExecRow(r.Id, r.FullName, r.Branch, mondays.Count, onTime.GetValueOrDefault(r.Id), field.GetValueOrDefault(r.Id).N, field.GetValueOrDefault(r.Id).Done))
            .OrderBy(r => r.ExecutionPct ?? -1).ThenBy(r => r.Name).ToList();
    }

    /// <summary>Bảng của một mẫu báo cáo, dùng chung cho xem trước và Excel (cùng số).</summary>
    public async Task<ReportTable> BuildAsync(UserScope s, ReportKind kind, DateOnly from, DateOnly to, int? branchId = null)
    {
        ReportColumn[] money = [new("Sản lượng (bao)", ColumnKind.Integer, true), new("Doanh thu (đ)", ColumnKind.Money, true)];
        switch (kind)
        {
            case ReportKind.OnSiteRate:
            {
                var rows = await OnSiteRateAsync(s, from, to, branchId);
                return new([new("Chuyên viên", ColumnKind.Text), new("Phân hiệu", ColumnKind.Text), new("Phiếu đơn", ColumnKind.Integer, true), new("Tại chỗ đúng vị trí", ColumnKind.Integer, true),
                        new("Tại chỗ sai vị trí hoặc không có GPS", ColumnKind.Integer, true), new("Nhập bù", ColumnKind.Integer, true), new("Tỷ lệ tại chỗ (%)", ColumnKind.Percent)],
                    rows.Select(r => new object?[] { r.Name, r.Branch, r.Visits, r.OnSite, r.WrongPlace, r.Backfilled, r.OnSitePct }).ToList());
            }
            case ReportKind.PlanExecution:
            {
                var rows = await PlanExecutionAsync(s, from, to, branchId);
                return new([new("Chuyên viên", ColumnKind.Text), new("Phân hiệu", ColumnKind.Text), new("Số tuần", ColumnKind.Integer), new("Trình đúng hạn", ColumnKind.Integer, true),
                        new("Ngày đi bán", ColumnKind.Integer, true), new("Ngày đi đúng xã", ColumnKind.Integer, true), new("Thực hiện (%)", ColumnKind.Percent)],
                    rows.Select(r => new object?[] { r.Name, r.Branch, r.Weeks, r.WeeksOnTime, r.FieldDays, r.FieldDaysDone, r.ExecutionPct }).ToList());
            }
            case ReportKind.ByProduct:
            {
                var rows = await SalesSummaryAsync(s, from, to, SalesGroupBy.Product, branchId);
                return new([new("Sản phẩm", ColumnKind.Text), .. money, new("Số điểm mua", ColumnKind.Integer), new("Điểm rải", ColumnKind.Integer, true)],
                    rows.Select(r => new object?[] { r.Name, r.Quantity, r.Revenue, r.OutletsWithOrder, r.SpreadPoints }).ToList());
            }
            default:
            {
                var by = kind switch { ReportKind.ByRep => SalesGroupBy.Rep, ReportKind.ByBranch => SalesGroupBy.Branch, _ => PeriodGroup(from, to) };
                var rows = await SalesSummaryAsync(s, from, to, by, branchId);
                var first = kind switch { ReportKind.ByRep => "Chuyên viên", ReportKind.ByBranch => "Phân hiệu", _ => by == SalesGroupBy.Day ? "Ngày" : by == SalesGroupBy.Week ? "Tuần" : "Tháng" };
                return new([new(first, ColumnKind.Text), .. money, new("Phiếu đơn", ColumnKind.Integer, true), new("Có bán", ColumnKind.Integer, true),
                        new("Điểm có đơn", ColumnKind.Integer), new("Điểm rải", ColumnKind.Integer, true)],
                    rows.Select(r => new object?[] { r.Name, r.Quantity, r.Revenue, r.Visits, r.SoldVisits, r.OutletsWithOrder, r.SpreadPoints }).ToList());
            }
        }
    }

    /// <summary>Theo kỳ: tới 1 tháng thì từng ngày, tới 1 quý thì từng tuần, dài hơn thì từng tháng.</summary>
    public static SalesGroupBy PeriodGroup(DateOnly from, DateOnly to) => (to.DayNumber - from.DayNumber) switch { <= 31 => SalesGroupBy.Day, <= 92 => SalesGroupBy.Week, _ => SalesGroupBy.Month };

    public static string Money(decimal v) => v.ToString("#,##0", Vi);
}
