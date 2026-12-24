using System.Globalization;
using FieldSalesDms.Web.Data;
using FieldSalesDms.Web.Domain;
using FieldSalesDms.Web.Jobs;
using Microsoft.EntityFrameworkCore;

namespace FieldSalesDms.Web.Services.Insights;

public sealed record MarketProduct(int Id, string Name, string Color, int Index);

public sealed record MarketArea(string Key, string Name, string Sub);

/// <summary>Một cột của biểu đồ: đã bán (tới hết ngày đã bán), dự kiến (sau đó), khoảng lệch, cùng kỳ năm trước, từng mặt hàng (đã bán + dự kiến).</summary>
public sealed record MarketBucket(MarketPeriod Period, bool CanOpen, double Sold, double Projected, double Low, double High, double? LastYear,
    IReadOnlyDictionary<int, double> ByProduct)
{
    public double Total => Sold + Projected;
}

/// <summary>Một dòng xếp hạng (mặt hàng hoặc khu vực) trong kỳ đang xem: số đã bán, tỷ trọng, so cùng kỳ.</summary>
public sealed record MarketRank(string Key, string Name, double Qty, decimal Share, decimal? Yoy, string? Color, int ProductIndex);

/// <summary>Ô ma trận khu vực × mặt hàng: số bao, tỷ trọng mặt hàng trong khu vực, so cùng kỳ.</summary>
public sealed record MarketCell(double Qty, decimal Share, decimal? Yoy);

public sealed record MarketHeatCell(int Year, int Month, double Value, bool Projected);

/// <summary>Ô kỳ trước / đang xem / kỳ sau.</summary>
public sealed record MarketTile(MarketPeriod Period, double Sold, double Projected, decimal? Yoy, bool HasData);

public sealed class MarketView
{
    public required string AreaKey { get; init; }
    public required string AreaName { get; init; }
    public required IReadOnlyList<MarketArea> Areas { get; init; }
    public required IReadOnlyList<MarketProduct> Products { get; init; }
    public int? ProductId { get; init; }
    public required MarketPeriod Period { get; init; }
    public required MarketLevel Grain { get; init; }
    public required IReadOnlyList<MarketLevel> Grains { get; init; }
    public required IReadOnlyList<MarketPeriod> Trail { get; init; }
    public MarketPeriod? Prev { get; init; }
    public MarketPeriod? Next { get; init; }
    public required IReadOnlyList<MarketBucket> Buckets { get; init; }
    public required IReadOnlyList<MarketTile> Tiles { get; init; }
    public required DateOnly SoldThrough { get; init; }
    public required DateOnly DataStart { get; init; }
    public required bool HasData { get; init; }
    /// <summary>Có dự kiến xa hơn 8 tuần (đủ 52 tuần số để tính mùa vụ, BR-183).</summary>
    public required bool LongRangeReady { get; init; }
    /// <summary>Có dự báo 8 tuần (đủ 4 tuần số).</summary>
    public required bool ShortRangeReady { get; init; }
    public required ForecastAccuracyView Accuracy { get; init; }
    public required IReadOnlyList<MarketRank> ProductRanks { get; init; }
    public required string ChildTitle { get; init; }
    public required IReadOnlyList<MarketRank> AreaRanks { get; init; }
    public required IReadOnlyDictionary<(string Area, int Product), MarketCell> Matrix { get; init; }
    public required IReadOnlyDictionary<int, MarketCell> MatrixTotal { get; init; }
    public required IReadOnlyList<MarketHeatCell> Heat { get; init; }
    /// <summary>Chồng các năm: mỗi năm một dãy theo cùng số thứ tự cột (chỉ ở cấp Năm, chia quý hoặc tháng).</summary>
    public IReadOnlyList<(int Year, IReadOnlyList<double?> Values)> Stack { get; init; } = [];
}

/// <summary>
/// Màn Thị trường, phần "Theo thời gian và khu vực" (BR-221): một biểu đồ đi sâu nhiều năm → năm → quý → tháng → tuần → ngày, cột con cộng lại đúng bằng cột cha.
/// Số đã bán đọc từ <see cref="SalesCube"/> (cùng nguồn phiếu đơn với Báo cáo, Số liệu ngày, Diễn biến, BR-222) tới hết ngày bảng tổng hợp đã tính;
/// sổ cũ (BR-152a) chia đều cho ngày làm việc của tháng. Khu vực: cả phòng, phân hiệu, chuyên viên (theo phân hiệu của chuyên viên như Diễn biến).
/// Dự kiến: tháng hiện tại giữ nhịp bán từ đầu tháng; 8 tuần tới theo dự báo (BR-168); xa hơn là mức hai tuần gần nhất × mùa vụ các năm trước có Tết
/// (cần ≥ 52 tuần số, không thì không có, BR-183). Khoảng lệch 6% + 1% mỗi tháng, tối đa 20%; đủ 4 tuần đo thì dùng sai số đo được.
/// </summary>
public sealed class MarketService(AppDbContext db, ScopeService scope, SalesCubeService cube, ForecastService forecasts, IClock clock, ReadCache cache)
{
    public const int ShortWeeks = 8, LongMinWeeks = 52;
    private static readonly CultureInfo Vi = CultureInfo.GetCultureInfo("vi-VN");

    private sealed record Row(DateOnly Date, Guid Rep, int Product, double Qty);

    /// <summary>Ngày cuối đã có số: hôm qua, hoặc ngày cuối bảng tổng hợp đã tính ở lần chạy đêm gần nhất nếu sớm hơn.</summary>
    public async Task<DateOnly> SoldThroughAsync(CancellationToken ct = default)
    {
        var yesterday = clock.BusinessDate(clock.UtcNow).AddDays(-1);
        var last = await db.JobRuns.AsNoTracking().Where(r => r.Name == SalesCubeJob.JobName && r.Status == JobRunStatus.Finished)
            .MaxAsync(r => (DateOnly?)r.BusinessDate, ct);
        return last is { } d && d.AddDays(-1) < yesterday ? d.AddDays(-1) : yesterday;
    }

    public async Task<MarketView?> GetAsync(UserScope s, string? areaKey, int? productId, MarketLevel level, DateOnly? date, MarketLevel? grain, bool stack, CancellationToken ct = default)
    {
        var d = await SoldThroughAsync(ct);
        return await cache.GetAsync(s, $"market|{areaKey}|{productId}|{level}|{date:yyyyMMdd}|{grain}|{stack}|{d:yyyyMMdd}", () => LoadAsync(s, areaKey, productId, level, date, grain, stack, d, ct));
    }

    private async Task<MarketView?> LoadAsync(UserScope s, string? areaKey, int? productId, MarketLevel level, DateOnly? date, MarketLevel? grain, bool stack, DateOnly d, CancellationToken ct)
    {
        var visible = await scope.Reps(s).Select(u => u.Id).ToListAsync(ct);
        var branches = await scope.Branches(s).AsNoTracking().OrderBy(b => b.Name).ToDictionaryAsync(b => b.Id, b => b.Name, ct);
        var home = TrendService.HomeOf(s);
        var startKey = TrendService.StartOf(s);
        var key = string.IsNullOrEmpty(areaKey) ? (startKey != home && !branches.ContainsKey(int.Parse(startKey[1..], CultureInfo.InvariantCulture)) ? home : startKey) : areaKey;

        // Dòng theo ngày × chuyên viên × mặt hàng trong phạm vi người xem; sổ cũ chia cho ngày làm việc của tháng
        var real = await cube.Query(s).GroupBy(c => new { c.Date, c.RepId, c.ProductId }).Select(g => new { g.Key.Date, g.Key.RepId, g.Key.ProductId, Qty = g.Sum(x => x.Quantity) }).ToListAsync(ct);
        var legacy = await cube.Query(s, includeLegacy: true).Where(c => c.IsLegacy).GroupBy(c => new { c.Date, c.RepId, c.ProductId }).Select(g => new { g.Key.Date, g.Key.RepId, g.Key.ProductId, Qty = g.Sum(x => x.Quantity) }).ToListAsync(ct);
        var realMonths = real.Select(r => (r.RepId, new DateOnly(r.Date.Year, r.Date.Month, 1))).ToHashSet();
        var rows = real.Select(r => new Row(r.Date, r.RepId, r.ProductId, r.Qty)).ToList();
        foreach (var l in legacy.Where(l => !realMonths.Contains((l.RepId, l.Date)) && l.Date <= d))
            rows.AddRange(SpreadMonth(l.Date, l.Qty).Select(x => new Row(x.Day, l.RepId, l.ProductId, x.Qty)));

        var repIds = rows.Select(r => r.Rep).Concat(visible).Distinct().ToList();
        var reps = await db.Users.AsNoTracking().Where(u => repIds.Contains(u.Id)).Select(u => new { u.Id, u.FullName, u.BranchId }).ToListAsync(ct);
        var repInfo = reps.ToDictionary(r => r.Id);
        string BranchKeyOf(Guid rep) => "b" + (repInfo.GetValueOrDefault(rep)?.BranchId ?? 0);
        bool InArea(string k, Guid rep) => k == "all" || (k[0] == 'r' ? ForecastService.RepKey(rep) == k : BranchKeyOf(rep) == k);

        // Danh sách khu vực chọn được
        var areas = new List<MarketArea>();
        if (home == "all") areas.Add(new("all", s.AllBranches ? "Toàn phòng" : "Các phân hiệu được giao", $"{branches.Count} phân hiệu"));
        foreach (var (bid, bname) in branches) areas.Add(new("b" + bid, "Phân hiệu " + bname, "phân hiệu"));
        var areaNames = await db.SalesAreaAssignments.AsNoTracking().Where(a => visible.Contains(a.RepId) && a.ToDate == null).OrderBy(a => a.Role)
            .Select(a => new { a.RepId, a.SalesArea.Name }).ToListAsync(ct);
        foreach (var r in reps.Where(r => visible.Contains(r.Id)).OrderBy(r => r.FullName, StringComparer.Create(Vi, false)))
        {
            var an = string.Join(", ", areaNames.Where(a => a.RepId == r.Id).Select(a => a.Name).Distinct());
            areas.Add(new(ForecastService.RepKey(r.Id), r.FullName, an.Length > 0 ? an : (r.BranchId is { } b && branches.TryGetValue(b, out var bn) ? bn : "")));
        }
        if (!areas.Any(a => a.Key == key)) return null;
        var area = areas.First(a => a.Key == key);

        var mine = rows.Where(r => InArea(key, r.Rep)).ToList();
        var pids = rows.Select(r => r.Product).Distinct().ToList();
        var products = (await db.Products.AsNoTracking().Where(p => pids.Contains(p.Id)).OrderBy(p => p.SortOrder).ThenBy(p => p.Name).Select(p => new { p.Id, p.Name }).ToListAsync(ct))
            .Select((p, i) => new MarketProduct(p.Id, p.Name, ProductLook.Color(p.Name, i), i)).ToList();
        if (productId is { } pf && !products.Any(p => p.Id == pf)) productId = null;
        var sel = mine.Where(r => productId is null || r.Product == productId).ToList();

        // Số thật theo mặt hàng × ngày (khu vực đang xem), và cả phòng theo mặt hàng để tính mùa vụ
        var actual = sel.GroupBy(r => r.Product).ToDictionary(g => g.Key, g => g.GroupBy(r => r.Date).ToDictionary(x => x.Key, x => x.Sum(r => r.Qty)));
        var dept = rows.Where(r => productId is null || r.Product == productId).GroupBy(r => r.Product).ToDictionary(g => g.Key, g => g.GroupBy(r => r.Date).ToDictionary(x => x.Key, x => x.Sum(r => r.Qty)));
        var start = sel.Count > 0 ? new DateOnly(sel.Min(r => r.Date).Year, 1, 1) : new DateOnly(d.Year, 1, 1);
        var end = new DateOnly(d.Year + 1, 12, 31);
        var firstData = sel.Count > 0 ? sel.Min(r => r.Date) : d.AddDays(1); // cùng kỳ trước ngày có số đầu tiên thì không tính

        // Dự kiến
        var scopeKey = ForecastService.ScopeKey(key, productId);
        var accuracy = await forecasts.AccuracyAsync(scopeKey, WeekMath.WeekStartOf(d.AddDays(1)), ct);
        var proj = new Dictionary<int, Dictionary<DateOnly, double>>();
        var shortReady = false;
        var longReady = false;
        foreach (var (pid, daily) in actual)
        {
            var (p, sr, lr) = Project(daily, dept.GetValueOrDefault(pid) ?? daily, d, end);
            proj[pid] = p;
            shortReady |= sr;
            longReady |= lr;
        }
        double Pct(DateOnly day) => accuracy.HasEnoughData ? accuracy.Mape8w!.Value / 100 : BandPct(MonthsAhead(d, day));

        // Bộ cộng theo khoảng ngày (cộng dồn để tính nhanh)
        var dayIndex = new Dictionary<DateOnly, (double Sold, double Proj, double Low, double High, Dictionary<int, double> ByP)>();
        foreach (var (pid, daily) in actual)
            foreach (var (day, q) in daily)
            {
                if (day > d) continue;
                var e = dayIndex.GetValueOrDefault(day, (0, 0, 0, 0, new Dictionary<int, double>()));
                e.ByP[pid] = e.ByP.GetValueOrDefault(pid) + q;
                dayIndex[day] = (e.Sold + q, e.Proj, e.Low, e.High, e.ByP);
            }
        foreach (var (pid, daily) in proj)
            foreach (var (day, q) in daily)
            {
                var e = dayIndex.GetValueOrDefault(day, (0, 0, 0, 0, new Dictionary<int, double>()));
                e.ByP[pid] = e.ByP.GetValueOrDefault(pid) + q;
                var pct = Pct(day);
                dayIndex[day] = (e.Sold, e.Proj + q, e.Low + q * (1 - pct), e.High + q * (1 + pct), e.ByP);
            }
        double SoldIn(DateOnly a, DateOnly b) => dayIndex.Where(x => x.Key >= a && x.Key <= b).Sum(x => x.Value.Sold);

        var period = MarketCalendar.Of(level, date ?? d, start, end);
        var g = grain is { } gg && MarketCalendar.Grains(level).Contains(gg) ? gg : MarketCalendar.DefaultGrain(level);
        bool SundayHas(DateOnly x) => dayIndex.TryGetValue(x, out var v) && v.Sold + v.Proj > 0;
        var parts = MarketCalendar.Parts(period, g, SundayHas);
        var buckets = parts.Select(p =>
        {
            var days = dayIndex.Where(x => x.Key >= p.From && x.Key <= p.To).Select(x => x.Value).ToList();
            var byP = new Dictionary<int, double>();
            foreach (var x in days) foreach (var (k, v) in x.ByP) byP[k] = byP.GetValueOrDefault(k) + v;
            var ly = MarketCalendar.SameLastYear(g, p.From, p.To, start);
            return new MarketBucket(p, g != MarketLevel.Day, days.Sum(x => x.Sold), days.Sum(x => x.Proj), days.Sum(x => x.Low + x.Sold), days.Sum(x => x.High + x.Sold),
                ly is { } r && p.From <= d && r.To >= firstData ? SoldIn(r.From, r.To) : null, byP);
        }).ToList();

        MarketTile Tile(MarketPeriod p)
        {
            var upTo = p.To < d ? p.To : d;
            var sold = p.From <= d ? SoldIn(p.From, upTo) : 0;
            var pr = dayIndex.Where(x => x.Key >= p.From && x.Key <= p.To).Sum(x => x.Value.Proj);
            decimal? yoy = null;
            if (p.From <= d && MarketCalendar.SameLastYear(p.Level, p.From, upTo, start) is { } ly && ly.To >= firstData)
            {
                var prev = SoldIn(ly.From, ly.To);
                if (prev > 0) yoy = Math.Round((decimal)((sold - prev) / prev * 100), 1);
            }
            return new MarketTile(p, sold, pr, yoy, sold + pr > 0);
        }
        var prevP = period.From > start ? MarketCalendar.Of(level, period.From.AddDays(-1), start, end) : null;
        var nextP = period.To < end ? MarketCalendar.Of(level, period.To.AddDays(1), start, end) : null;
        if (level == MarketLevel.Years) (prevP, nextP) = (null, null);
        var tiles = new[] { prevP, period, nextP }.Where(p => p is not null).Select(p => Tile(p!)).ToList();

        // Đường dẫn ngược: nhiều năm → năm → quý → tháng → tuần → ngày
        var trail = new List<MarketPeriod>();
        foreach (var l in Enum.GetValues<MarketLevel>().Where(l => l < level)) trail.Add(MarketCalendar.Of(l, period.From, start, end));

        // Xếp hạng mặt hàng và khu vực con trong kỳ (số đã bán tới hết ngày đã bán)
        var to = period.To < d ? period.To : d;
        var lyRange = period.From <= d ? MarketCalendar.SameLastYear(level == MarketLevel.Years ? MarketLevel.Year : level, period.From, to, start) : null;
        var inNow = mine.Where(r => r.Date >= period.From && r.Date <= to).ToList();
        var inLy = lyRange is { } lr2 ? mine.Where(r => r.Date >= lr2.From && r.Date <= lr2.To).ToList() : [];
        decimal? Yoy(double now, double before) => before > 0 ? Math.Round((decimal)((now - before) / before * 100), 1) : null;
        var totalNow = inNow.Sum(r => r.Qty);
        var productRanks = products.Select(p => (p, q: inNow.Where(r => r.Product == p.Id).Sum(r => r.Qty), l: inLy.Where(r => r.Product == p.Id).Sum(r => r.Qty)))
            .Where(x => x.q > 0 || x.l > 0).OrderByDescending(x => x.q)
            .Select(x => new MarketRank(x.p.Id.ToString(CultureInfo.InvariantCulture), x.p.Name, x.q, Share(x.q, totalNow), Yoy(x.q, x.l), x.p.Color, x.p.Index)).ToList();

        var children = key == "all" ? branches.Keys.Select(b => "b" + b).Concat(mine.Any(r => BranchKeyOf(r.Rep) == "b0") ? ["b0"] : []).ToList()
            : key[0] == 'b' ? reps.Where(r => "b" + (r.BranchId ?? 0) == key && visible.Contains(r.Id)).OrderBy(r => r.FullName, StringComparer.Create(Vi, false)).Select(r => ForecastService.RepKey(r.Id)).ToList()
            : [];
        string ChildName(string k) => k == "b0" ? "Chưa có phân hiệu" : k[0] == 'b' ? branches.GetValueOrDefault(int.Parse(k[1..], CultureInfo.InvariantCulture), "") : areas.FirstOrDefault(a => a.Key == k)?.Name ?? "";
        var selNow = inNow.Where(r => productId is null || r.Product == productId).ToList();
        var selLy = inLy.Where(r => productId is null || r.Product == productId).ToList();
        var selTotal = selNow.Sum(r => r.Qty);
        var areaRanks = children.Select(c => (c, q: selNow.Where(r => InArea(c, r.Rep)).Sum(r => r.Qty), l: selLy.Where(r => InArea(c, r.Rep)).Sum(r => r.Qty)))
            .OrderByDescending(x => x.q).Select(x => new MarketRank(x.c, ChildName(x.c), x.q, Share(x.q, selTotal), Yoy(x.q, x.l), null, 0)).ToList();
        var matrix = new Dictionary<(string, int), MarketCell>();
        foreach (var c in children)
        {
            var cn = inNow.Where(r => InArea(c, r.Rep)).ToList();
            var cl = inLy.Where(r => InArea(c, r.Rep)).ToList();
            var ct2 = cn.Sum(r => r.Qty);
            foreach (var p in products)
            {
                var q = cn.Where(r => r.Product == p.Id).Sum(r => r.Qty);
                matrix[(c, p.Id)] = new MarketCell(q, Share(q, ct2), Yoy(q, cl.Where(r => r.Product == p.Id).Sum(r => r.Qty)));
            }
        }
        var matrixTotal = products.ToDictionary(p => p.Id, p => new MarketCell(inNow.Where(r => r.Product == p.Id).Sum(r => r.Qty), Share(inNow.Where(r => r.Product == p.Id).Sum(r => r.Qty), totalNow),
            Yoy(inNow.Where(r => r.Product == p.Id).Sum(r => r.Qty), inLy.Where(r => r.Product == p.Id).Sum(r => r.Qty))));

        // Các tháng qua từng năm
        var heat = new List<MarketHeatCell>();
        for (var y = start.Year; y <= Math.Min(end.Year, d.Year + 1); y++)
            for (var m = 1; m <= 12; m++)
            {
                var (a, b) = (new DateOnly(y, m, 1), new DateOnly(y, m, 1).AddMonths(1).AddDays(-1));
                var cells = dayIndex.Where(x => x.Key >= a && x.Key <= b).Select(x => x.Value).ToList();
                heat.Add(new(y, m, cells.Sum(x => x.Sold + x.Proj), cells.Any(x => x.Proj > 0)));
            }
        if (heat.Count > 0 && heat.Where(h => h.Year == d.Year + 1).All(h => h.Value == 0)) heat.RemoveAll(h => h.Year == d.Year + 1);

        var stackRows = new List<(int, IReadOnlyList<double?>)>();
        if (stack && level == MarketLevel.Year && g is MarketLevel.Quarter or MarketLevel.Month)
            for (var y = Math.Max(start.Year, period.From.Year - 3); y <= period.From.Year; y++)
            {
                var yp = MarketCalendar.Of(MarketLevel.Year, new DateOnly(y, 6, 1), start, end);
                stackRows.Add((y, MarketCalendar.Parts(yp, g).Select(p => (double?)dayIndex.Where(x => x.Key >= p.From && x.Key <= p.To).Sum(x => x.Value.Sold + x.Value.Proj)).ToList()));
            }

        return new MarketView
        {
            AreaKey = key, AreaName = area.Name, Areas = areas, Products = products, ProductId = productId, Period = period, Grain = g, Grains = MarketCalendar.Grains(level),
            Trail = trail, Prev = prevP, Next = nextP, Buckets = buckets, Tiles = tiles, SoldThrough = d, DataStart = start, HasData = sel.Count > 0,
            LongRangeReady = longReady, ShortRangeReady = shortReady, Accuracy = accuracy, ProductRanks = productRanks,
            ChildTitle = key == "all" ? "Phân hiệu nào bán nhiều" : key[0] == 'b' ? "Chuyên viên nào bán nhiều" : "",
            AreaRanks = areaRanks, Matrix = matrix, MatrixTotal = matrixTotal, Heat = heat, Stack = stackRows,
        };
    }

    private static decimal Share(double part, double total) => total > 0 ? Math.Round((decimal)(part / total * 100), 1) : 0;

    /// <summary>Khoảng lệch khi chưa đo được sai số: 6% cho tháng đang chạy, thêm 1% mỗi tháng xa hơn, tối đa 20%.</summary>
    public static double BandPct(int monthsAhead) => Math.Min(0.20, 0.06 + 0.01 * monthsAhead);

    public static int MonthsAhead(DateOnly soldThrough, DateOnly day)
    {
        var first = soldThrough.AddDays(1);
        return Math.Max(0, (day.Year * 12 + day.Month) - (first.Year * 12 + first.Month));
    }

    /// <summary>Chia số một tháng cho các ngày làm việc, phần dư theo phần lẻ lớn nhất để cộng lại đúng bằng số tháng.</summary>
    public static IEnumerable<(DateOnly Day, double Qty)> SpreadMonth(DateOnly month, int qty)
    {
        var days = WorkCalendar.Days(month, month.AddMonths(1).AddDays(-1)).ToList();
        if (days.Count == 0) yield break;
        var each = qty / days.Count;
        var rest = qty - each * days.Count;
        for (var i = 0; i < days.Count; i++) yield return (days[i], each + (i < rest ? 1 : 0));
    }

    /// <summary>
    /// Dự kiến theo ngày làm việc sau <paramref name="d"/> tới <paramref name="end"/> cho một mặt hàng ở khu vực đang xem. Trả kèm có dự báo 8 tuần, có dự kiến xa.
    /// <paramref name="season"/> là số cả phòng của mặt hàng đó, để tính mùa vụ tháng và hệ số Tết.
    /// </summary>
    public static (Dictionary<DateOnly, double> Proj, bool Short, bool Long) Project(IReadOnlyDictionary<DateOnly, double> daily, IReadOnlyDictionary<DateOnly, double> season, DateOnly d, DateOnly end)
    {
        var result = new Dictionary<DateOnly, double>();
        var first = d.AddDays(1);
        var curWeek = WeekMath.WeekStartOf(first);
        var weeks = ForecastService.Weekly(daily.Where(x => x.Key <= d).Select(x => (x.Key, (int)Math.Round(x.Value))), curWeek);
        if (weeks.Count < ForecastService.MinHistoryWeeks) return (result, false, false);

        // 1) Tháng hiện tại: nhịp bán từ đầu tháng
        var monthStart = new DateOnly(first.Year, first.Month, 1);
        var monthEnd = monthStart.AddMonths(1).AddDays(-1);
        var mtdDays = WorkCalendar.Count(monthStart, d);
        double? pace = first.Day > 1 && mtdDays > 0 ? daily.Where(x => x.Key >= monthStart && x.Key <= d).Sum(x => x.Value) / mtdDays : null;

        // 2) 8 tuần: dự báo tuần chia đều cho ngày làm việc của tuần
        var fc = ForecastModels.Auto(weeks, ShortWeeks).Points.ToDictionary(p => p.WeekStart, p => p.Predicted);
        var shortEnd = curWeek.AddDays(7 * ShortWeeks - 1);

        // 3) Xa hơn: mức hai tuần gần nhất × mùa vụ tháng × hệ số Tết, từ số cả phòng (cần ≥ 52 tuần)
        var seasonWeeks = ForecastService.Weekly(season.Where(x => x.Key <= d).Select(x => (x.Key, (int)Math.Round(x.Value))), curWeek);
        var longReady = weeks.Count >= LongMinWeeks && seasonWeeks.Count >= LongMinWeeks;
        Func<DateOnly, double>? factor = null;
        double baseDaily = 0;
        if (longReady)
        {
            var tet = ForecastModels.TetFactors(seasonWeeks);
            double T(DateOnly x) => LunarCalendar.TetWeekOffset(WeekMath.WeekStartOf(x)) is { } o && tet.TryGetValue(o, out var f) && f > 0 ? f : 1;
            var monthly = new double[13];
            var counts = new int[13];
            var all = 0.0;
            var allDays = 0;
            foreach (var w in seasonWeeks)
                for (var x = w.WeekStart; x < w.WeekStart.AddDays(7); x = x.AddDays(1))
                {
                    if (!WorkCalendar.IsWorkingDay(x)) continue;
                    var v = season.GetValueOrDefault(x) / T(x);
                    monthly[x.Month] += v; counts[x.Month]++; all += v; allDays++;
                }
            var mean = allDays > 0 ? all / allDays : 0;
            var fm = Enumerable.Range(0, 13).Select(m => m > 0 && counts[m] > 0 && mean > 0 ? monthly[m] / counts[m] / mean : 1).ToArray();
            factor = x => Math.Max(0.05, fm[x.Month] * T(x));
            var recent = WorkCalendar.Days(d.AddDays(-13), d).ToList();
            baseDaily = recent.Count == 0 ? 0 : recent.Sum(x => daily.GetValueOrDefault(x) / factor(x)) / recent.Count;
        }

        for (var x = first; x <= end; x = x.AddDays(1))
        {
            if (!WorkCalendar.IsWorkingDay(x)) continue;
            double? v = null;
            if (pace is { } p0 && x <= monthEnd) v = p0;
            else if (x <= shortEnd && fc.TryGetValue(WeekMath.WeekStartOf(x), out var wk)) v = wk / Math.Max(1, WorkCalendar.Count(WeekMath.WeekStartOf(x), WeekMath.WeekStartOf(x).AddDays(6)));
            else if (factor is not null) v = baseDaily * factor(x);
            if (v is { } q && q > 0) result[x] = q;
        }
        return (result, true, longReady);
    }
}
