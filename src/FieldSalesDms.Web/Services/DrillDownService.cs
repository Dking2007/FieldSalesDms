using System.Globalization;
using FieldSalesDms.Web.Data;
using FieldSalesDms.Web.Domain;
using Microsoft.EntityFrameworkCore;

namespace FieldSalesDms.Web.Services;

public enum DrillLevel { Company, Branch, Area, Rep, Outlet }

/// <summary>"Tô theo" ở cấp Toàn phòng (design-system §6c).</summary>
public enum ColorBy { PctVsLastYear, AtRiskOutlets, NewProductCoverage }

public sealed record Crumb(string Title, string? Href);

/// <summary>Một chấm trên bản đồ điều hành. Band: good | watch | weak | none. Kind: branch | area | outlet | stop. Badge: nhãn trên nóc, ví dụ "104%".</summary>
public sealed record MapNode(string Id, string Name, double Lat, double Lng, decimal Value, string Band, string? Href, string Kind, int? Seq, int? Size, string? Badge = null);

/// <summary>Một nơi so với cùng kỳ: đã bán trong kỳ, cả kỳ này năm trước, phần thời gian đã qua, 8 tuần đã hết gần nhất.</summary>
public sealed record SalesPace(int Qty, int LastYearFull, decimal Elapsed, IReadOnlyList<int> Weeks)
{
    /// <summary>Giữ nhịp hiện tại thì hết kỳ bằng bao nhiêu % cùng kỳ; chưa có cùng kỳ hoặc kỳ chưa bắt đầu thì null.</summary>
    public int? ProjectedPct => LastYearFull == 0 || Elapsed == 0 ? null : (int)Math.Round(Projected * 100m / LastYearFull, 0, MidpointRounding.AwayFromZero);
    public int Projected => Elapsed == 0 ? 0 : (int)Math.Round(Qty / Elapsed, 0, MidpointRounding.AwayFromZero);
    public string Band => DrillDownService.BandOfPct(ProjectedPct - 100m);
}

/// <summary>Đầu màn Điều hành ở cấp Toàn phòng và Phân hiệu: câu tóm tắt và dải 4 con số. Stock: hàng trên tay theo sản phẩm.</summary>
public sealed record OpsHead(string Say, SalesPace Pace, int Risk, int Outlets, IReadOnlyList<(string Product, int Qty)> Stock, decimal? DaysCover);

/// <summary>Một dòng bảng bên phải. Pace có ở cấp Toàn phòng và Phân hiệu để vẽ đường 8 tuần và vạch so cùng kỳ.</summary>
public sealed record SideRow(string Name, string? Sub, string Value, string? Href, string Band, SalesPace? Pace = null);

/// <summary>Dòng sự kiện trực tiếp lọc theo cấp đang xem (dùng ở A26 Trực tiếp).</summary>
public sealed record LiveScope(int? BranchId, int? AreaId, Guid? RepId);

public sealed record DrillView(DrillLevel Level, string Title, IReadOnlyList<Crumb> Crumbs, IReadOnlyList<StatTile> Strip, IReadOnlyList<MapNode> Nodes,
    IReadOnlyList<SideRow> Side, LiveScope LiveScope, string SideTitle, string? Note = null, string? FullHref = null, OpsHead? Head = null);

/// <summary>
/// Bản đồ điều hành đi sâu 5 cấp (navigation.md §3): Toàn phòng → Phân hiệu → Khu vực → Chuyên viên (hành trình ngày) → Điểm bán.
/// Cấp 1–3 chia theo địa lý (xã thuộc khu vực nào, khu vực thuộc phân hiệu nào), nên tổng các con bằng số của cha cùng kỳ.
/// Vị trí phân hiệu, khu vực = trọng tâm tọa độ các điểm bán. Ngoài phạm vi hoặc không tồn tại → null (trang trả 404, không tiết lộ, BR-53).
/// Cấp 4 chỉ vẽ hành trình khi được xem hành trình (BR-126); không có quyền thì chỉ hiện điểm bán chuyên viên phụ trách và danh sách phiếu đơn.
/// </summary>
public class DrillDownService(AppDbContext db, ScopeService scope, ReportService reports, TravelService travel, KpiAccess access, CoverageService coverage, StockService stock, IClock clock, ReadCache cache)
{
    public const int SparkWeeks = 8;
    private static readonly CultureInfo Vi = CultureInfo.GetCultureInfo("vi-VN");

    public static string Slug(DrillLevel l) => l switch
    {
        DrillLevel.Branch => "phan-hieu", DrillLevel.Area => "khu-vuc", DrillLevel.Rep => "chuyen-vien", DrillLevel.Outlet => "diem-ban", _ => "",
    };

    public static DrillLevel? FromSlug(string? slug) => slug switch
    {
        "phan-hieu" => DrillLevel.Branch, "khu-vuc" => DrillLevel.Area, "chuyen-vien" => DrillLevel.Rep, "diem-ban" => DrillLevel.Outlet, _ => null,
    };

    /// <summary>Thêm chữ "Khu vực", "Phân hiệu" trước tên, trừ khi tên đã có sẵn chữ đó.</summary>
    public static string Named(string prefix, string? name) =>
        name is null ? prefix : name.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) ? name : prefix + " " + name;

    public static string Href(DrillLevel l, object id, Period p) => l == DrillLevel.Company ? $"/admin?{p.Query}" : $"/admin/dieu-hanh/{Slug(l)}/{id}?{p.Query}";

    /// <summary>% so cùng kỳ → dải màu: ≥ 0 tốt, từ −10% tới 0 cần chú ý, dưới −10% yếu, không có cùng kỳ thì none.</summary>
    /// <summary>Màu so cùng kỳ (design-system.md 6a2): từ 97% xanh, 85–96% cam, dưới 85% đỏ. pct là % tăng giảm.</summary>
    public static string BandOfPct(decimal? pct) => pct switch { null => "none", >= -3 => "good", >= -15 => "watch", _ => "weak" };

    /// <summary>Nhãn trên nóc: % so cùng kỳ viết dạng tỷ lệ (−4% → "96%").</summary>
    public static string? RatioBadge(decimal? pct) => pct is { } x ? (100 + x).ToString("0", Vi) + "%" : null;

    public static string BandOfHealth(int? h) => h switch { null => "none", >= 70 => "good", >= 40 => "watch", _ => "weak" };

    /// <summary>Dải màu theo tỷ lệ so với giá trị lớn nhất cùng cấp (cấp Phân hiệu tô khu vực theo sản lượng).</summary>
    public static string BandOfShare(decimal v, decimal max) => max <= 0 || v <= 0 ? "none" : v * 3 >= max * 2 ? "good" : v * 3 >= max ? "watch" : "weak";

    public Task<DrillView?> GetAsync(UserScope s, DrillLevel level, string? id, Period p, ColorBy colorBy, DateOnly today) =>
        cache.GetAsync(s, $"drill|{level}|{id}|{p.Query}|{colorBy}|{today:yyyyMMdd}", () => LoadAsync(s, level, id, p, colorBy, today));

    private async Task<DrillView?> LoadAsync(UserScope s, DrillLevel level, string? id, Period p, ColorBy colorBy, DateOnly today)
    {
        var to = p.ToDate(today).To;
        return level switch
        {
            DrillLevel.Company => await CompanyAsync(s, p, to, today, colorBy),
            DrillLevel.Branch => int.TryParse(id, out var b) ? await BranchAsync(s, b, p, to, today) : null,
            DrillLevel.Area => int.TryParse(id, out var a) ? await AreaAsync(s, a, p, to) : null,
            DrillLevel.Rep => Guid.TryParse(id, out var r) ? await RepAsync(s, r, p, to, today) : null,
            DrillLevel.Outlet => int.TryParse(id, out var o) ? await OutletAsync(s, o, p) : null,
            _ => null,
        };
    }

    private sealed record Pt(int Id, int CommuneId, double Lat, double Lng, int? Health, OutletTier Tier, string Name, LifecycleStage Stage);

    /// <summary>Khu vực đang hoạt động trong phạm vi và xã của từng khu vực.</summary>
    private async Task<List<(int Id, string Name, int BranchId, HashSet<int> Communes)>> AreasAsync(UserScope s, int? branchId = null) =>
        (await scope.SalesAreas(s).AsNoTracking().Where(a => a.IsActive && (branchId == null || a.BranchId == branchId)).OrderBy(a => a.SortOrder).ThenBy(a => a.Name)
            .Select(a => new { a.Id, a.Name, a.BranchId, Communes = a.Communes.Select(c => c.CommuneId).ToList() }).ToListAsync())
        .Select(a => (a.Id, a.Name, a.BranchId, a.Communes.ToHashSet())).ToList();

    private async Task<List<Pt>> PointsAsync(UserScope s, IReadOnlyCollection<int> communes) =>
        await scope.Outlets(s).AsNoTracking().Where(o => communes.Contains(o.CommuneId) && o.Latitude != null && o.Longitude != null
                && o.LifecycleStage != LifecycleStage.Archived && o.LifecycleStage != LifecycleStage.Closed)
            .Select(o => new Pt(o.Id, o.CommuneId, o.Latitude!.Value, o.Longitude!.Value, o.HealthScore, o.Tier, o.Name, o.LifecycleStage)).ToListAsync();

    /// <summary>Sản lượng, doanh thu theo khu vực trong [from, to] (khóa là mã khu vực).</summary>
    private async Task<Dictionary<string, SalesRow>> ByAreaAsync(UserScope s, DateOnly from, DateOnly to) =>
        (await reports.SalesSummaryAsync(s, from, to, SalesGroupBy.Area)).ToDictionary(r => r.Key);

    private static (double Lat, double Lng)? Centroid(IEnumerable<Pt> pts)
    {
        var list = pts.ToList();
        return list.Count == 0 ? null : (list.Average(x => x.Lat), list.Average(x => x.Lng));
    }

    private (DateOnly From, DateOnly To) LastYear(Period p, DateOnly to)
    {
        var ly = p.SameLastYear();
        var end = ly.From.AddDays(to.DayNumber - p.From.DayNumber);
        return (ly.From, end > ly.To ? ly.To : end);
    }

    private async Task<int> ActiveRepsTodayAsync(UserScope s, int? branchId)
    {
        var reps = scope.Users(s).Where(u => branchId == null || u.BranchId == branchId).Select(u => u.Id);
        return await scope.ByRep(s, SalesQuery.ValidVisits(db.Visits)).Where(v => v.BusinessDate == clock.BusinessDate(clock.UtcNow) && reps.Contains(v.RepId))
            .Select(v => v.RepId).Distinct().CountAsync();
    }

    private sealed record PaceBase(IReadOnlyDictionary<string, SalesRow> LastYearFull, IReadOnlyDictionary<int, int[]> WeeksByCommune, decimal Elapsed);

    private async Task<PaceBase> PaceBaseAsync(UserScope s, Period p, DateOnly to, DateOnly today)
    {
        var (first, ly) = (WeekMath.WeekStartOf(today).AddDays(-7 * SparkWeeks), p.SameLastYear());
        var weeks = (await reports.DailyByCommuneAsync(s, first, first.AddDays(7 * SparkWeeks - 1))).GroupBy(x => x.CommuneId).ToDictionary(g => g.Key, g =>
        {
            var w = new int[SparkWeeks];
            foreach (var x in g) w[(x.Date.DayNumber - first.DayNumber) / 7] += x.Qty;
            return w;
        });
        var total = WorkCalendar.Count(p.From, p.To);
        return new(await ByAreaAsync(s, ly.From, ly.To), weeks, total == 0 ? 1 : (decimal)WorkCalendar.Count(p.From, to) / total);
    }

    private static SalesPace PaceOf(PaceBase b, int qty, IEnumerable<int> areaIds, IReadOnlyCollection<int> communes)
    {
        var weeks = new int[SparkWeeks];
        foreach (var c in communes) if (b.WeeksByCommune.TryGetValue(c, out var w)) for (var i = 0; i < SparkWeeks; i++) weeks[i] += w[i];
        return new(qty, areaIds.Sum(a => b.LastYearFull.GetValueOrDefault(a.ToString())?.Quantity ?? 0), b.Elapsed, weeks);
    }

    /// <summary>rows: các nơi con với % so cùng kỳ, để câu tóm tắt chỉ ra nơi cần xem trước.</summary>
    private async Task<OpsHead> HeadAsync(UserScope s, SalesPace pace, int lastYearToDate, IReadOnlyCollection<Pt> pts, IEnumerable<(string Name, decimal? Pct)> rows, int? branchId, DateOnly today)
    {
        var flow = await stock.GetFlowAsync(s, today, today, branchId);
        var (held, daily) = (flow.Sum(f => f.Current), flow.Sum(f => f.AvgDaily28));
        var gap = pace.Qty - lastYearToDate;
        var known = rows.Where(r => r.Pct is not null).OrderBy(r => r.Pct).ToList();
        var (slow, ahead) = (known.Where(r => r.Pct < -3).Take(2).Select(r => r.Name).ToList(), known.Where(r => r.Pct > 0).OrderByDescending(r => r.Pct).Take(3).Select(r => r.Name).ToList());
        var say = lastYearToDate == 0 ? "Chưa có số cùng kỳ năm trước để so."
            : $"{(gap < 0 ? "Thấp hơn" : "Cao hơn")} {Math.Abs(gap).ToString("N0", Vi)} bao so với cùng thời điểm năm trước."
              + (slow.Count > 0 ? $" Cần xem trước: {string.Join(", ", slow)}." : "") + (ahead.Count > 0 ? $" Đang vượt: {string.Join(", ", ahead)}." : "");
        return new(say, pace, pts.Count(x => x.Health is < 40 || x.Stage == LifecycleStage.AtRisk), pts.Count,
            flow.GroupBy(f => f.ProductName).Select(g => (g.Key, g.Sum(f => f.Current))).Where(x => x.Item2 > 0).ToList(), daily > 0 ? Math.Round(held / daily, 1) : null);
    }

    private static List<StatTile> SalesStrip(decimal revenue, int qty, decimal? pct, int active) =>
    [
        new("Doanh thu", revenue, "đ", null, null),
        new("Sản lượng", qty, "bao", null, null),
        new("So cùng kỳ", pct ?? 0, pct is null ? "chưa có cùng kỳ" : "%", null, null),
        new("Chuyên viên đang hoạt động hôm nay", active, "người", null, null),
    ];

    private async Task<DrillView> CompanyAsync(UserScope s, Period p, DateOnly to, DateOnly today, ColorBy colorBy)
    {
        var areas = await AreasAsync(s);
        var pts = await PointsAsync(s, areas.SelectMany(a => a.Communes).ToHashSet());
        var (now, before) = (await ByAreaAsync(s, p.From, to), await ByAreaAsync(s, LastYear(p, to).From, LastYear(p, to).To));
        var branches = await scope.Branches(s).AsNoTracking().Where(b => b.IsActive).OrderBy(b => b.Name).Select(b => new { b.Id, b.Name }).ToListAsync();
        var basis = await PaceBaseAsync(s, p, to, today);
        var coverage = colorBy == ColorBy.NewProductCoverage ? await NewProductCoverageAsync(s, today) : null;

        var rows = branches.Select(b =>
        {
            var mine = areas.Where(a => a.BranchId == b.Id).ToList();
            var communes = mine.SelectMany(a => a.Communes).ToHashSet();
            var bp = pts.Where(x => communes.Contains(x.CommuneId)).ToList();
            var qty = mine.Sum(a => now.GetValueOrDefault(a.Id.ToString())?.Quantity ?? 0);
            var rev = mine.Sum(a => now.GetValueOrDefault(a.Id.ToString())?.Revenue ?? 0);
            var ly = mine.Sum(a => before.GetValueOrDefault(a.Id.ToString())?.Quantity ?? 0);
            var pct = DashboardService.Pct(qty, ly);
            var risk = bp.Count == 0 ? (decimal?)null : Math.Round(100m * bp.Count(x => x.Health is < 40) / bp.Count, 1);
            var cov = coverage?.GetValueOrDefault(b.Id.ToString());
            var band = colorBy switch
            {
                ColorBy.AtRiskOutlets => risk switch { null => "none", <= 10 => "good", <= 25 => "watch", _ => "weak" },
                ColorBy.NewProductCoverage => cov switch { null => "none", >= 50 => "good", >= 25 => "watch", _ => "weak" },
                _ => BandOfPct(pct),
            };
            var shown = colorBy switch { ColorBy.AtRiskOutlets => risk, ColorBy.NewProductCoverage => cov, _ => pct };
            return (b.Id, b.Name, Qty: qty, Rev: rev, Pct: pct, Shown: shown, Band: band, Center: Centroid(bp), Pace: PaceOf(basis, qty, mine.Select(a => a.Id), communes));
        }).ToList();

        var totals = await reports.TotalsAsync(s, p.From, to);
        var ly = await reports.TotalsAsync(s, LastYear(p, to).From, LastYear(p, to).To);
        var pace = new SalesPace(totals.Quantity, rows.Sum(r => r.Pace.LastYearFull), basis.Elapsed, Enumerable.Range(0, SparkWeeks).Select(i => rows.Sum(r => r.Pace.Weeks[i])).ToList());
        var unit = colorBy switch { ColorBy.AtRiskOutlets => "% điểm có nguy cơ", ColorBy.NewProductCoverage => "% độ phủ sản phẩm mới", _ => "% so cùng kỳ" };
        return new(DrillLevel.Company, "Toàn phòng", [new("Toàn phòng", null)],
            SalesStrip(totals.Revenue, totals.Quantity, DashboardService.Pct(totals.Quantity, ly.Quantity), await ActiveRepsTodayAsync(s, null)),
            rows.Where(r => r.Center is not null).Select(r => new MapNode(r.Id.ToString(), r.Name, r.Center!.Value.Lat, r.Center.Value.Lng, r.Qty, r.Band,
                Href(DrillLevel.Branch, r.Id, p), "branch", null, null, colorBy == ColorBy.PctVsLastYear ? RatioBadge(r.Pct) : r.Shown is { } sh ? sh.ToString("0", Vi) + "%" : null)).ToList(),
            // Nơi cần xem trước lên đầu: chậm nhất so cùng kỳ, nhiều điểm có nguy cơ nhất, phủ ít nhất
            rows.OrderBy(r => r.Shown is null).ThenBy(r => colorBy == ColorBy.AtRiskOutlets ? -r.Shown : r.Shown).ThenByDescending(r => r.Qty).Select(r => new SideRow(r.Name, $"{r.Qty.ToString("N0", Vi)} bao",
                colorBy == ColorBy.PctVsLastYear ? RatioBadge(r.Pct) ?? "–" : r.Shown is { } v ? v.ToString("0.#", Vi) + "%" : "–", Href(DrillLevel.Branch, r.Id, p), r.Band, r.Pace)).ToList(),
            new(null, null, null), colorBy switch { ColorBy.AtRiskOutlets => "Phân hiệu, nhiều nguy cơ trước", ColorBy.NewProductCoverage => "Phân hiệu, phủ ít trước", _ => "Phân hiệu, chậm nhất trước" },
            "Màu theo " + unit + ". Vị trí phân hiệu là trọng tâm các điểm bán.", Head: await HeadAsync(s, pace, ly.Quantity, pts, rows.Select(r => (r.Name, r.Pct)), null, today));
    }

    private async Task<Dictionary<string, decimal>?> NewProductCoverageAsync(UserScope s, DateOnly today)
    {
        var newest = (await coverage.NewProductsAsync(today)).FirstOrDefault();
        return newest is null ? null : (await coverage.ForProductAsync(s, newest.Id, CoverageGroup.Branch, today))?.Rows.ToDictionary(r => r.Key, r => r.Percent);
    }

    private async Task<DrillView?> BranchAsync(UserScope s, int branchId, Period p, DateOnly to, DateOnly today)
    {
        if (!scope.CanSeeBranch(s, branchId)) return null;
        var branch = await db.Branches.AsNoTracking().Where(b => b.Id == branchId).Select(b => new { b.Id, b.Name }).FirstOrDefaultAsync();
        if (branch is null) return null;
        var areas = await AreasAsync(s, branchId);
        var pts = await PointsAsync(s, areas.SelectMany(a => a.Communes).ToHashSet());
        var (now, before) = (await ByAreaAsync(s, p.From, to), await ByAreaAsync(s, LastYear(p, to).From, LastYear(p, to).To));
        var ids = areas.Select(a => a.Id).ToList();
        var reps = (await db.SalesAreaAssignments.AsNoTracking().Where(SalesAreaService.ActiveOn(today)).Where(x => ids.Contains(x.SalesAreaId) && x.Role == AreaRole.Primary)
            .Select(x => new { x.SalesAreaId, x.RepId, x.Rep.FullName }).ToListAsync()).GroupBy(x => x.SalesAreaId).ToDictionary(g => g.Key, g => g.First());

        var basis = await PaceBaseAsync(s, p, to, today);
        var rows = areas.Select(a =>
        {
            var row = now.GetValueOrDefault(a.Id.ToString());
            return (a.Id, a.Name, Qty: row?.Quantity ?? 0, Rev: row?.Revenue ?? 0, Ly: before.GetValueOrDefault(a.Id.ToString())?.Quantity ?? 0,
                Center: Centroid(pts.Where(x => a.Communes.Contains(x.CommuneId))), Rep: reps.GetValueOrDefault(a.Id),
                Pace: PaceOf(basis, row?.Quantity ?? 0, [a.Id], a.Communes));
        }).ToList();
        var max = rows.Count == 0 ? 0 : rows.Max(r => r.Qty);
        var (qty, rev, ly) = (rows.Sum(r => r.Qty), rows.Sum(r => r.Rev), rows.Sum(r => r.Ly));
        var pace = new SalesPace(qty, rows.Sum(r => r.Pace.LastYearFull), basis.Elapsed, Enumerable.Range(0, SparkWeeks).Select(i => rows.Sum(r => r.Pace.Weeks[i])).ToList());
        return new(DrillLevel.Branch, Named("Phân hiệu", branch.Name), [new("Toàn phòng", Href(DrillLevel.Company, "", p)), new(Named("Phân hiệu", branch.Name), null)],
            SalesStrip(rev, qty, DashboardService.Pct(qty, ly), await ActiveRepsTodayAsync(s, branchId)),
            rows.Where(r => r.Center is not null).Select(r => new MapNode(r.Id.ToString(), r.Name, r.Center!.Value.Lat, r.Center.Value.Lng, r.Qty, BandOfShare(r.Qty, max),
                Href(DrillLevel.Area, r.Id, p), "area", null, null, RatioBadge(DashboardService.Pct(r.Qty, r.Ly)))).ToList(),
            rows.OrderByDescending(r => r.Qty).Select(r => new SideRow(r.Name, r.Rep is { } rp ? "Phụ trách: " + rp.FullName : "Chưa có người phụ trách",
                r.Qty.ToString("N0", Vi) + " bao", Href(DrillLevel.Area, r.Id, p), BandOfShare(r.Qty, max), r.Pace)).ToList(),
            new(branchId, null, null), "Khu vực và người phụ trách", "Màu theo sản lượng của khu vực so với khu vực bán nhiều nhất.",
            Head: await HeadAsync(s, pace, ly, pts, rows.Select(r => (r.Name, DashboardService.Pct(r.Qty, r.Ly))), branchId, today));
    }

    private async Task<DrillView?> AreaAsync(UserScope s, int areaId, Period p, DateOnly to)
    {
        var area = await scope.SalesAreas(s).AsNoTracking().Where(a => a.Id == areaId)
            .Select(a => new { a.Id, a.Name, a.BranchId, Branch = a.Branch.Name, Communes = a.Communes.Select(c => c.CommuneId).ToList() }).FirstOrDefaultAsync();
        if (area is null) return null;
        var today = clock.BusinessDate(clock.UtcNow);
        var pts = await PointsAsync(s, area.Communes);
        var communes = area.Communes;
        var sales = (await reports.SalesSummaryAsync(s, p.From, to, SalesGroupBy.Area)).FirstOrDefault(r => r.Key == areaId.ToString());
        var byOutlet = await OutletSalesAsync(s, p.From, to, communes);
        var visits = await scope.ByRep(s, SalesQuery.ValidVisits(db.Visits)).CountAsync(v => v.BusinessDate >= p.From && v.BusinessDate <= to && communes.Contains(v.Outlet.CommuneId));
        var rep = await db.SalesAreaAssignments.AsNoTracking().Where(SalesAreaService.ActiveOn(today)).Where(x => x.SalesAreaId == areaId && x.Role == AreaRole.Primary)
            .Select(x => new { x.RepId, x.Rep.FullName }).FirstOrDefaultAsync();
        var risk = pts.Count(x => x.Health is < 40 || x.Stage == LifecycleStage.AtRisk);
        var side = new List<SideRow>();
        if (rep is not null) side.Add(new("Hành trình " + rep.FullName, "Người phụ trách", "", Href(DrillLevel.Rep, rep.RepId, p), "none"));
        side.AddRange(pts.OrderBy(x => x.Health ?? 1000).ThenBy(x => x.Name).Take(50).Select(x => new SideRow(x.Name, OutletProfileService.HealthBand(x.Health).Text,
            byOutlet.GetValueOrDefault(x.Id).ToString("N0", Vi) + " bao", Href(DrillLevel.Outlet, x.Id, p), BandOfHealth(x.Health))));
        return new(DrillLevel.Area, Named("Khu vực", area.Name),
            [new("Toàn phòng", Href(DrillLevel.Company, "", p)), new(Named("Phân hiệu", area.Branch), Href(DrillLevel.Branch, area.BranchId, p)), new(Named("Khu vực", area.Name), null)],
            [
                new("Điểm rải", sales?.SpreadPoints ?? 0, "điểm", null, null),
                new("Lượt ghé", visits, "phiếu", null, null),
                new("Sản lượng", sales?.Quantity ?? 0, "bao", null, null),
                new("Điểm có nguy cơ", risk, "điểm", null, null),
            ],
            pts.Select(x => new MapNode(x.Id.ToString(), x.Name, x.Lat, x.Lng, byOutlet.GetValueOrDefault(x.Id), BandOfHealth(x.Health), Href(DrillLevel.Outlet, x.Id, p), "outlet", null, (int)x.Tier)).ToList(),
            side, new(area.BranchId, areaId, null), "Điểm bán xếp theo độ ổn định mua hàng", "Màu theo độ ổn định mua hàng, chấm to là hạng cao.");
    }

    private async Task<Dictionary<int, int>> OutletSalesAsync(UserScope s, DateOnly from, DateOnly to, IReadOnlyCollection<int> communes) =>
        await reports.QuantityByOutletAsync(s, from, to, communes);

    private async Task<(int BranchId, string Branch, int AreaId, string Area)?> HomeOfRepAsync(Guid repId, DateOnly today) =>
        await db.SalesAreaAssignments.AsNoTracking().Where(SalesAreaService.ActiveOn(today)).Where(x => x.RepId == repId).OrderBy(x => x.Role)
            .Select(x => new { x.SalesArea.BranchId, Branch = x.SalesArea.Branch.Name, x.SalesAreaId, x.SalesArea.Name }).FirstOrDefaultAsync() is { } h
            ? (h.BranchId, h.Branch, h.SalesAreaId, h.Name) : null;

    private async Task<DrillView?> RepAsync(UserScope s, Guid repId, Period p, DateOnly to, DateOnly today)
    {
        if (!await scope.CanSeeRepAsync(s, repId)) return null;
        var rep = await db.Users.AsNoTracking().Where(u => u.Id == repId).Select(u => new { u.FullName, u.BranchId, Branch = u.Branch != null ? u.Branch.Name : null }).FirstAsync();
        var home = await HomeOfRepAsync(repId, today);
        var crumbs = new List<Crumb> { new("Toàn phòng", Href(DrillLevel.Company, "", p)) };
        if (home is { } h)
        {
            crumbs.Add(new(Named("Phân hiệu", h.Branch), Href(DrillLevel.Branch, h.BranchId, p)));
            crumbs.Add(new(Named("Khu vực", h.Area), Href(DrillLevel.Area, h.AreaId, p)));
        }
        else if (rep.BranchId is { } bid) crumbs.Add(new(Named("Phân hiệu", rep.Branch), Href(DrillLevel.Branch, bid, p)));
        crumbs.Add(new("Hành trình " + rep.FullName, null));

        var day = p.Kind == PeriodKind.Day ? p.From : (to < today ? to : today);
        var totals = await reports.TotalsAsync(s, p.From, to, null, repId);
        var plan = (await reports.PlanExecutionAsync(s, p.From, to, rep.BranchId)).FirstOrDefault(r => r.RepId == repId);
        var strip = new List<StatTile>
        {
            new("Lượt ghé", totals.Visits, "phiếu", null, null),
            new("Điểm rải", totals.SpreadPoints, "điểm", null, null),
            new("Sản lượng", totals.Quantity, "bao", null, null),
            new("Đúng kế hoạch", plan?.ExecutionPct ?? 0, plan?.ExecutionPct is null ? "chưa có kế hoạch" : "%", null, null),
        };

        var nodes = new List<MapNode>();
        var side = new List<SideRow>();
        string note;
        if (await access.CanViewTravelAsync(s, repId) && await travel.GetDayAsync(s, repId, day) is { } j)
        {
            foreach (var st in j.Stops.Where(x => x.Lat is not null && x.Lng is not null))
                nodes.Add(new($"s{st.Seq}", st.OutletName ?? StopName(st.Kind), st.Lat!.Value, st.Lng!.Value, st.Quantity, st.Kind != StopKind.Visit ? "none" : st.Quantity > 0 ? "good" : "watch",
                    st.OutletId is { } oid ? Href(DrillLevel.Outlet, oid, p) : null, "stop", st.Seq, null));
            side.AddRange(j.Stops.Select(st => new SideRow($"{st.Seq}. {clock.ToLocal(st.AtUtc):HH:mm} {StopName(st.Kind)}", st.OutletName,
                st.Kind == StopKind.Visit ? (st.Quantity > 0 ? st.Quantity.ToString("N0", Vi) + " bao" : "không bán") : st.Kind == StopKind.Receipt ? st.Quantity.ToString("N0", Vi) + " bao" : "",
                st.OutletId is { } oid ? Href(DrillLevel.Outlet, oid, p) : null, st.Kind != StopKind.Visit ? "none" : st.Quantity > 0 ? "good" : "watch")));
            note = $"Ngày {day:dd/MM/yyyy}. Thứ tự các điểm đã đến, không phải đường đi thật.";
        }
        else
        {
            var outlets = await scope.Outlets(s).AsNoTracking().Where(o => o.AssignedRepId == repId && o.Latitude != null && o.Longitude != null && o.LifecycleStage != LifecycleStage.Archived)
                .Select(o => new { o.Id, o.Name, Lat = o.Latitude!.Value, Lng = o.Longitude!.Value, o.HealthScore, o.Tier }).ToListAsync();
            nodes.AddRange(outlets.Select(o => new MapNode(o.Id.ToString(), o.Name, o.Lat, o.Lng, 0, BandOfHealth(o.HealthScore), Href(DrillLevel.Outlet, o.Id, p), "outlet", null, (int)o.Tier)));
            var visits = await SalesQuery.ValidVisits(db.Visits).AsNoTracking().Where(v => v.RepId == repId && v.BusinessDate == day).OrderBy(v => v.VisitedAtUtc)
                .Select(v => new { v.OutletId, v.Outlet.Name, v.VisitedAtUtc, Qty = v.Lines.Sum(l => l.Quantity), Sold = v.Result == VisitResult.Sold }).ToListAsync();
            side.AddRange(visits.Select(v => new SideRow($"{clock.ToLocal(v.VisitedAtUtc):HH:mm} Phiếu đơn", v.Name, v.Sold ? v.Qty.ToString("N0", Vi) + " bao" : "không bán",
                Href(DrillLevel.Outlet, v.OutletId, p), v.Sold ? "good" : "watch")));
            note = $"Ngày {day:dd/MM/yyyy}. Bản đồ hiện điểm bán chuyên viên phụ trách; xem hành trình cần được cấp quyền xem hành trình.";
        }
        return new(DrillLevel.Rep, "Hành trình " + rep.FullName, crumbs, strip, nodes, side, new(rep.BranchId, home?.AreaId, repId), "Phiếu đơn trong ngày", note,
            $"/admin/doi-ngu/{repId}");
    }

    private static string StopName(StopKind k) => k switch { StopKind.AppOpen => "Mở phần mềm", StopKind.Visit => "Phiếu đơn", StopKind.Receipt => "Nhận hàng", _ => "Chốt ngày" };

    private async Task<DrillView?> OutletAsync(UserScope s, int outletId, Period p)
    {
        var o = await scope.Outlets(s).AsNoTracking().Where(x => x.Id == outletId).Select(x => new
        {
            x.Id, x.Name, x.CommuneId, Commune = x.Commune.Name, x.Latitude, x.Longitude, x.HealthScore, x.OrderCycleDays, x.NextExpectedSaleAt, x.AssignedRepId,
            Rep = x.AssignedRep != null ? x.AssignedRep.FullName : null, x.Tier, x.Revenue90d, x.OwnerName, x.Phone, x.LastSaleAtUtc,
        }).FirstOrDefaultAsync();
        if (o is null) return null;
        var area = await db.SalesAreaCommunes.AsNoTracking().Where(c => c.CommuneId == o.CommuneId && c.SalesArea.IsActive)
            .Select(c => new { c.SalesAreaId, c.SalesArea.Name, c.SalesArea.BranchId, Branch = c.SalesArea.Branch.Name }).FirstOrDefaultAsync();
        var crumbs = new List<Crumb> { new("Toàn phòng", Href(DrillLevel.Company, "", p)) };
        if (area is not null)
        {
            crumbs.Add(new(Named("Phân hiệu", area.Branch), Href(DrillLevel.Branch, area.BranchId, p)));
            crumbs.Add(new(Named("Khu vực", area.Name), Href(DrillLevel.Area, area.SalesAreaId, p)));
        }
        if (o.AssignedRepId is { } rid && o.Rep is not null) crumbs.Add(new("Hành trình " + o.Rep, Href(DrillLevel.Rep, rid, p)));
        crumbs.Add(new(o.Name, null));
        var band = OutletProfileService.HealthBand(o.HealthScore);
        var nodes = o.Latitude is { } lat && o.Longitude is { } lng
            ? new List<MapNode> { new(o.Id.ToString(), o.Name, lat, lng, 0, BandOfHealth(o.HealthScore), null, "outlet", null, (int)o.Tier) } : [];
        var side = new List<SideRow>
        {
            new("Xã, phường", null, o.Commune, null, "none"),
            new("Chủ điểm", null, o.OwnerName ?? "–", null, "none"),
            new("Số điện thoại", null, o.Phone is { } ph ? PhoneNumber.Format(ph) : "–", null, "none"),
            new("Chuyên viên phụ trách", null, o.Rep ?? "Chưa phân công", null, "none"),
            new("Doanh thu 90 ngày", null, o.Revenue90d.ToString("N0", Vi) + " đ", null, "none"),
            new("Lần mua gần nhất", null, o.LastSaleAtUtc is { } ls ? clock.ToLocal(ls).ToString("dd/MM/yyyy") : "Chưa có", null, "none"),
        };
        return new(DrillLevel.Outlet, o.Name, crumbs,
            [
                new("Chu kỳ mua", o.OrderCycleDays ?? 0, o.OrderCycleDays is null ? "chưa đủ 3 lần mua" : "ngày", null, null),
                o.NextExpectedSaleAt is { } n && n.DayNumber - clock.BusinessDate(clock.UtcNow).DayNumber is var left
                    ? new(left < 0 ? "Trễ hẹn mua" : "Hẹn mua", Math.Abs(left), $"ngày{(left < 0 ? "" : " nữa")} ({n:dd/MM})", null, null)
                    : new("Hẹn mua", 0, "chưa đoán được", null, null),
                new("Độ ổn định mua hàng", o.HealthScore ?? 0, band.Text, null, null),
            ],
            nodes, side, new(area?.BranchId, area?.SalesAreaId, o.AssignedRepId), "Hồ sơ điểm bán", null, $"/admin/diem-ban/{o.Id}");
    }
}
