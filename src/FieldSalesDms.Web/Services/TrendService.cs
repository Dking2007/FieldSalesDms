using System.Globalization;
using FieldSalesDms.Web.Data;
using FieldSalesDms.Web.Domain;
using Microsoft.EntityFrameworkCore;

namespace FieldSalesDms.Web.Services;

/// <summary>Một mục trong danh sách theo dõi, giảm mạnh, tăng mạnh: số bao mỗi tuần trong khoảng để vẽ đường nhỏ.</summary>
public sealed record TrendItem(string Key, string Name, string Sub, IReadOnlyList<int> Spark, int First, int Last)
{
    public int Delta => Last - First;
}

/// <summary>Một dòng "cái gì kéo lên, kéo xuống": số bao tuần đầu, tuần cuối khoảng, tỷ trọng trước → nay. Cộng các dòng bằng đúng thay đổi chung.</summary>
public sealed record TrendDriver(string Key, string Name, string? Sub, string? Color, int First, int Last, decimal ShareFirst, decimal ShareLast)
{
    public int Delta => Last - First;
}

/// <summary>Do số điểm hay do sức lấy: phần do số điểm = (số điểm mua nay − trước) × số bao mỗi điểm lúc trước; phần còn lại do mỗi điểm lấy nhiều hay ít hơn.</summary>
public sealed record TrendWhy(int BuyersFirst, int BuyersLast, int QtyFirst, int QtyLast)
{
    public int ByPoints => BuyersFirst == 0 ? QtyLast - QtyFirst : (int)Math.Round((decimal)(BuyersLast - BuyersFirst) * QtyFirst / BuyersFirst, MidpointRounding.AwayFromZero);
    public int ByDepth => QtyLast - QtyFirst - ByPoints;
}

public sealed record MosaicCell(string Key, string Product, int Qty, decimal? Pct);

public sealed record MosaicColumn(string Key, string Name, int Qty, IReadOnlyList<MosaicCell> Cells);

/// <summary>Mốc sự kiện hiện trên biểu đồ: Tết, bắt đầu bán sản phẩm mới. Index là thứ tự tuần trong khoảng.</summary>
public sealed record TrendEvent(int Index, string Label);

public sealed record TrendSeries(int Id, string Name, string Color, IReadOnlyList<int> Data);

public sealed record TrendView(
    string Key, string Home, int? ProductId, string? ProductName, int Weeks, string Title, IReadOnlyList<Crumb> Crumbs, string Summary,
    IReadOnlyList<DateOnly> WeekStarts, IReadOnlyList<int> Series, IReadOnlyList<int> LastYear, bool HasLastYear, IReadOnlyList<TrendSeries> Products,
    IReadOnlyList<TrendDriver> ByProduct, IReadOnlyList<TrendDriver> ByChild, string? ChildLabel, TrendWhy Why, IReadOnlyList<MosaicColumn> Mosaic,
    IReadOnlyList<TrendOption> Options, TrendForecast? Forecast, IReadOnlyList<TrendEvent> Events,
    IReadOnlyList<TrendItem> Pinned, IReadOnlyList<TrendItem> Falling, IReadOnlyList<TrendItem> Rising, bool IsPinned, Guid? RepId, int? BranchId)
{
    public int First => Series[0];
    public int Last => Series[^1];
    public int Delta => Last - First;
    /// <summary>Phần trăm tuần cuối so tuần đầu khoảng; null khi tuần đầu bằng 0 ("mới bán").</summary>
    public decimal? PctVsFirst => TrendService.Pct(First, Last);
    /// <summary>So cùng tuần năm trước (lùi 364 ngày cho trùng thứ); null khi năm trước chưa có số.</summary>
    public decimal? PctVsLastYear => HasLastYear ? TrendService.Pct(LastYear[^1], Last) : null;
}

/// <summary>
/// Diễn biến (A42, BR-218): đường sản lượng theo tuần đã hết (thứ Hai – Chủ nhật, tuần cuối là tuần trước), đi sâu Toàn phòng → phân hiệu → chuyên viên, lọc theo sản phẩm.
/// Số bao cộng từ <see cref="ChainFacts.Sales"/> theo ngày nghiệp vụ như Báo cáo tổng hợp và Báo cáo theo ngày (BR-222): cộng các ngày của một tuần ở Báo cáo theo ngày
/// bằng đúng số tuần ở đây. Chuyên viên thuộc phân hiệu theo <c>AppUser.BranchId</c> như Báo cáo tổng hợp. Phạm vi theo BR-53.
/// Khóa nơi: <c>all</c>, <c>b{mã phân hiệu}</c> (b0 = chuyên viên chưa có phân hiệu), <c>r{mã chuyên viên}</c>; kèm <c>|{mã sản phẩm}</c> trong danh sách theo dõi.
/// </summary>
public class TrendService(AppDbContext db, ScopeService scope, ChainFacts chain, StockService stock, CoverageService coverage, UserPreferenceService prefs, ReadCache cache)
{
    private static readonly CultureInfo Vi = CultureInfo.GetCultureInfo("vi-VN");
    public static readonly int[] Lengths = [8, 12, 26, 52];
    public const string PinsKey = "TrendPins";
    public const int MaxPins = 8, WatchSize = 8;

    /// <summary>Tết Nguyên đán (mùng 1) để hiện mốc trên biểu đồ: bảng chung của M7b (<see cref="Insights.LunarCalendar"/>).</summary>
    public static IReadOnlyList<DateOnly> Tet => Insights.LunarCalendar.All;

    public static decimal? Pct(int from, int to) => from == 0 ? null : Math.Round(100m * (to - from) / from, 1);

    /// <summary>Tuần cuối của khoảng: tuần đã hết gần nhất (thứ Hai của tuần trước), như xu hướng 12 tuần của Tổng quan.</summary>
    public static DateOnly LastWeekStart(DateOnly today) => WeekMath.WeekStartOf(today).AddDays(-7);

    public static int NormalizeWeeks(int? n) => n is { } x && Lengths.Contains(x) ? x : 8;

    private sealed record Row(Guid RepId, int ProductId, DateOnly Date, int Qty);
    private sealed record RepInfo(Guid Id, string Name, int? BranchId, DateOnly? StartDate);

    private sealed class Data
    {
        public required List<DateOnly> Weeks;
        public required Dictionary<(Guid Rep, int Product), int[]> Cur;
        public required Dictionary<(Guid Rep, int Product), int[]> Ly;
        public required Dictionary<Guid, RepInfo> Reps;
        public required Dictionary<int, string> Branches;
        public required List<(int Id, string Name, DateOnly? Launch)> Products;
        public required Dictionary<Guid, string> Areas;
        public required string HomeKey, AllName;
    }

    /// <summary>Khóa nơi mặc định: Toàn phòng, hoặc phân hiệu duy nhất được giao.</summary>
    public static string HomeOf(UserScope s) => s.BranchIds is { Count: 1 } one ? "b" + one[0] : "all";

    /// <summary>Nơi mở sẵn khi chưa chọn: Giám sát được giao một phân hiệu thì phân hiệu đó, vẫn đi lên Toàn phòng được (BR-51).</summary>
    public static string StartOf(UserScope s) => s.DefaultBranchId is { } b && HomeOf(s) == "all" ? "b" + b : HomeOf(s);

    public static string RepKey(Guid id) => "r" + id.ToString("N");

    public Task<TrendView?> GetAsync(UserScope s, string? key, int? productId, int? weeks, DateOnly today) =>
        cache.GetAsync(s, $"trend|{key}|{productId}|{weeks}|{today:yyyyMMdd}", () => ReadAsync(s, key, productId, weeks, today));

    private async Task<TrendView?> ReadAsync(UserScope s, string? key, int? productId, int? weeks, DateOnly today)
    {
        var n = NormalizeWeeks(weeks);
        var d = await LoadAsync(s, n, today);
        var k = string.IsNullOrWhiteSpace(key) ? Start(s, d) : key.Trim();
        if (k == "all" && d.HomeKey != "all") k = d.HomeKey;
        if (!await ValidAsync(s, d, k)) return null;
        var p = productId is { } pid && d.Products.Any(x => x.Id == pid) ? pid : (int?)null;
        var last = n - 1;

        var series = Ser(d, k, p);
        var ly = Ser(d, k, p, lastYear: true);
        var products = d.Products.Select((x, i) => new TrendSeries(x.Id, x.Name, Insights.ProductLook.Color(x.Name, i), Ser(d, k, x.Id))).Where(x => x.Data.Any(v => v > 0)).ToList();

        // Cái gì kéo lên, kéo xuống: theo sản phẩm và theo nơi con (cộng đúng bằng thay đổi chung)
        var total = Ser(d, k, null);
        var byProduct = products.Select(x => Driver($"{k}|{x.Id}", x.Name, null, x.Color, x.Data, total)).OrderBy(x => x.Delta).ToList();
        var children = Children(d, k);
        var byChild = children.Select(c => (c, data: Ser(d, c, p))).Where(x => x.data.Any(v => v > 0))
            .Select(x => Driver(x.c, Name(d, x.c), Sub(d, x.c), null, x.data, series)).OrderBy(x => x.Delta).ToList();

        // Số điểm mua tuần đầu và tuần cuối (và từng tuần cho Excel làm sau)
        var (w0, w1) = (d.Weeks[0], d.Weeks[last]);
        var buyerRows = await chain.Sales(s).Where(f => (f.Date >= w0 && f.Date <= w0.AddDays(6)) || (f.Date >= w1 && f.Date <= w1.AddDays(6)))
            .Select(f => new { f.RepId, f.ProductId, f.OutletId, Late = f.Date >= w1 }).Distinct().ToListAsync();
        int Buyers(string key2, int? prod, bool late) => buyerRows.Where(b => b.Late == late && In(d, key2, b.RepId) && (prod is null || b.ProductId == prod)).Select(b => b.OutletId).Distinct().Count();
        var why = new TrendWhy(Buyers(k, p, false), Buyers(k, p, true), series[0], series[last]);

        var mosaic = children.Select(c => new MosaicColumn(c, Name(d, c), Ser(d, c, null)[last],
                products.Select(x => { var sx = Ser(d, c, x.Id); return new MosaicCell($"{c}|{x.Id}", x.Name, sx[last], Pct(sx[0], sx[last]) / 100m); }).Where(x => x.Qty > 0).ToList()))
            .Where(c => c.Qty > 0).OrderByDescending(c => c.Qty).ToList();

        var options = await OptionsAsync(s, d, k, p, Buyers, today);
        var events = Events(d, p);
        var pins = await PinsAsync(s, d);
        var pinned = pins.Select(x => Item(d, x)).ToList();
        var candidates = WatchCandidates(d, Start(s, d)).Select(x => Item(d, x)).ToList();
        var crumbs = Crumbs(d, k, p);
        var title = Name(d, k) + (p is { } pp ? ", " + d.Products.First(x => x.Id == pp).Name : "");
        Guid? repId = k[0] == 'r' ? Guid.ParseExact(k[1..], "N") : null;
        int? branchId = k[0] == 'b' && int.TryParse(k[1..], out var bid) && bid > 0 ? bid : repId is { } rid ? d.Reps.GetValueOrDefault(rid)?.BranchId : null;
        return new TrendView(k, d.HomeKey, p, p is { } pn ? d.Products.First(x => x.Id == pn).Name : null, n, title, crumbs, Summary(d, k, p, series, byProduct, byChild),
            d.Weeks, series, ly, ly.Any(v => v > 0), products, byProduct, byChild,
            children.Count == 0 ? null : k == "all" ? "Theo phân hiệu" : "Theo chuyên viên", why, mosaic, options, TrendAdvisor.Forecast(series), events,
            pinned, candidates.Where(x => x.Delta < 0).OrderBy(x => x.Delta).Take(WatchSize).ToList(),
            candidates.Where(x => x.Delta > 0).OrderByDescending(x => x.Delta).Take(WatchSize).ToList(),
            pins.Contains(p is null ? k : $"{k}|{p}"), repId, branchId);
    }

    /// <summary>Số điểm có mua từng tuần của nơi đang xem (cột "Điểm có mua" khi xuất Excel).</summary>
    public async Task<IReadOnlyList<int>> WeeklyBuyersAsync(UserScope s, TrendView v)
    {
        var (from, to) = (v.WeekStarts[0], v.WeekStarts[^1].AddDays(6));
        var reps = await RepsOfKeyAsync(s, v.Key);
        var q = chain.Sales(s).Where(f => f.Date >= from && f.Date <= to && (v.ProductId == null || f.ProductId == v.ProductId));
        if (reps is not null) q = q.Where(f => reps.Contains(f.RepId));
        var rows = await q.Select(f => new { f.OutletId, f.Date }).Distinct().ToListAsync();
        return v.WeekStarts.Select(w => rows.Where(r => r.Date >= w && r.Date <= w.AddDays(6)).Select(r => r.OutletId).Distinct().Count()).ToList();
    }

    private async Task<List<Guid>?> RepsOfKeyAsync(UserScope s, string key) => key switch
    {
        "all" => null,
        _ when key[0] == 'r' => [Guid.ParseExact(key[1..], "N")],
        _ => int.Parse(key[1..], CultureInfo.InvariantCulture) is var b && b > 0
            ? await scope.Users(s).Where(u => u.BranchId == b).Select(u => u.Id).ToListAsync()
            : await scope.Users(s).Where(u => u.BranchId == null).Select(u => u.Id).ToListAsync(),
    };

    /// <summary>Bảng xuất Excel: mỗi tuần một dòng, từng sản phẩm, tổng, cùng kỳ năm trước, số điểm có mua.</summary>
    public static ReportTable ExcelTable(TrendView v, IReadOnlyList<int> buyers)
    {
        List<ReportColumn> cols = [new("Tuần", ColumnKind.Integer), new("Ngày", ColumnKind.Text), .. v.Products.Select(p => new ReportColumn(p.Name, ColumnKind.Integer, true)),
            new("Tổng", ColumnKind.Integer, true), new("Cùng kỳ năm trước", ColumnKind.Integer, true), new("Điểm có mua", ColumnKind.Integer)];
        var rows = v.WeekStarts.Select((w, i) => (object?[])[WeekMath.IsoWeek(w), $"{w:dd/MM}–{w.AddDays(6):dd/MM/yyyy}", .. v.Products.Select(p => (object?)p.Data[i]),
            v.Series[i], v.LastYear[i], i < buyers.Count ? buyers[i] : null]).ToList();
        return new(cols, rows);
    }

    /// <summary>Ghim hoặc bỏ ghim một mục theo dõi (lưu theo tài khoản). Trả danh sách mới; khóa không hợp lệ hoặc ngoài phạm vi thì không đổi gì.</summary>
    public async Task<bool> TogglePinAsync(UserScope s, string? key, int? productId, DateOnly today)
    {
        if (string.IsNullOrWhiteSpace(key)) return false;
        var d = await LoadAsync(s, 8, today);
        if (!await ValidAsync(s, d, key) || productId is { } p0 && d.Products.All(x => x.Id != p0)) return false;
        var item = productId is { } p ? $"{key}|{p}" : key;
        var pins = (await PinsAsync(s, d)).ToList();
        if (!pins.Remove(item)) pins.Add(item);
        while (pins.Count > MaxPins) pins.RemoveAt(0);
        await prefs.SetAsync(s.UserId, PinsKey, string.Join(';', pins));
        return true;
    }

    private async Task<List<string>> PinsAsync(UserScope s, Data d)
    {
        var raw = await prefs.GetAsync(s.UserId, PinsKey);
        if (raw is null)
            // Chưa ghim lần nào: tự ghim nơi mặc định và 3 nơi con bán nhiều nhất tuần trước
        {
            var start = Start(s, d);
            return [start, .. Children(d, start).OrderByDescending(c => Ser(d, c, null)[^1]).Take(3)];
        }
        var list = new List<string>();
        foreach (var x in raw.Split(';', StringSplitOptions.RemoveEmptyEntries))
        {
            var (k, pr) = Split(x);
            if (await ValidAsync(s, d, k) && (pr is null || d.Products.Any(p => p.Id == pr))) list.Add(x);
        }
        return list;
    }

    private static (string Key, int? Product) Split(string item)
    {
        var i = item.IndexOf('|');
        return i < 0 ? (item, null) : (item[..i], int.TryParse(item[(i + 1)..], out var p) ? p : null);
    }

    private async Task<Data> LoadAsync(UserScope s, int n, DateOnly today)
    {
        var lastWeek = LastWeekStart(today);
        var weeks = Enumerable.Range(0, n).Select(i => lastWeek.AddDays(-7 * (n - 1 - i))).ToList();
        var (a0, a1) = (weeks[0], lastWeek.AddDays(6));
        var (y0, y1) = (a0.AddDays(-364), a1.AddDays(-364));
        var rows = (await chain.Sales(s).Where(f => (f.Date >= a0 && f.Date <= a1) || (f.Date >= y0 && f.Date <= y1))
            .GroupBy(f => new { f.RepId, f.ProductId, f.Date }).Select(g => new { g.Key.RepId, g.Key.ProductId, g.Key.Date, Qty = g.Sum(x => x.Qty) }).ToListAsync())
            .Select(x => new Row(x.RepId, x.ProductId, x.Date, x.Qty)).ToList();
        var cur = new Dictionary<(Guid, int), int[]>();
        var ly = new Dictionary<(Guid, int), int[]>();
        foreach (var r in rows)
        {
            var (map, day) = r.Date >= a0 ? (cur, r.Date.DayNumber) : (ly, r.Date.DayNumber + 364);
            var i = (day - a0.DayNumber) / 7;
            if (i < 0 || i >= n) continue;
            if (!map.TryGetValue((r.RepId, r.ProductId), out var arr)) map[(r.RepId, r.ProductId)] = arr = new int[n];
            arr[i] += r.Qty;
        }
        var activeReps = await scope.Reps(s).Select(u => u.Id).ToListAsync();
        var ids = rows.Select(r => r.RepId).Concat(activeReps).Distinct().ToList();
        var reps = (await db.Users.AsNoTracking().Where(u => ids.Contains(u.Id)).Select(u => new { u.Id, u.FullName, u.BranchId, u.StartDate }).ToListAsync())
            .ToDictionary(u => u.Id, u => new RepInfo(u.Id, u.FullName, u.BranchId, u.StartDate));
        var branches = await scope.Branches(s).AsNoTracking().ToDictionaryAsync(b => b.Id, b => b.Name);
        var pids = rows.Select(r => r.ProductId).Distinct().ToList();
        var products = (await db.Products.AsNoTracking().Where(p => pids.Contains(p.Id)).OrderBy(p => p.SortOrder).ThenBy(p => p.Name).Select(p => new { p.Id, p.Name, p.LaunchDate }).ToListAsync())
            .Select(p => (p.Id, p.Name, p.LaunchDate)).ToList();
        var areas = (await db.SalesAreaAssignments.AsNoTracking().Where(a => ids.Contains(a.RepId) && a.ToDate == null).OrderBy(a => a.Role).Select(a => new { a.RepId, a.SalesArea.Name }).ToListAsync())
            .GroupBy(a => a.RepId).ToDictionary(g => g.Key, g => string.Join(", ", g.Select(x => x.Name).Distinct()));
        var home = HomeOf(s);
        var allName = s.AllBranches ? "Toàn phòng" : "Các phân hiệu được giao";
        return new Data { Weeks = weeks, Cur = cur, Ly = ly, Reps = reps, Branches = branches, Products = products, Areas = areas, HomeKey = home, AllName = allName };
    }

    private static string Start(UserScope s, Data d) => StartOf(s) is var k && k[0] == 'b' && int.TryParse(k[1..], out var b) && !d.Branches.ContainsKey(b) ? d.HomeKey : StartOf(s);

    private async Task<bool> ValidAsync(UserScope s, Data d, string k)
    {
        if (k == "all") return d.HomeKey == "all";
        if (k.Length < 2) return false;
        if (k[0] == 'b' && int.TryParse(k[1..], NumberStyles.None, CultureInfo.InvariantCulture, out var b))
            return b == 0 ? s.AllBranches && d.Reps.Values.Any(r => r.BranchId is null && d.Cur.Keys.Any(c => c.Rep == r.Id)) : d.Branches.ContainsKey(b);
        if (k[0] == 'r' && Guid.TryParseExact(k[1..], "N", out var rep))
            return d.Reps.TryGetValue(rep, out var info) && (d.HomeKey == "all" || "b" + info.BranchId == d.HomeKey) && await scope.CanSeeRepAsync(s, rep);
        return false;
    }

    private static bool In(Data d, string key, Guid rep) => key switch
    {
        "all" => true,
        _ when key[0] == 'r' => RepKey(rep) == key,
        _ => d.Reps.TryGetValue(rep, out var r) ? "b" + (r.BranchId ?? 0) == key : key == "b0",
    };

    private static int[] Ser(Data d, string key, int? product, bool lastYear = false)
    {
        var n = d.Weeks.Count;
        var sum = new int[n];
        foreach (var ((rep, prod), arr) in lastYear ? d.Ly : d.Cur)
            if ((product is null || prod == product) && In(d, key, rep))
                for (var i = 0; i < n; i++) sum[i] += arr[i];
        return sum;
    }

    private static List<string> Children(Data d, string key)
    {
        if (key == "all")
        {
            var list = d.Branches.Keys.OrderBy(b => d.Branches[b]).Select(b => "b" + b).ToList();
            if (d.Cur.Keys.Any(c => d.Reps.TryGetValue(c.Rep, out var r) && r.BranchId is null)) list.Add("b0");
            return list;
        }
        if (key[0] != 'b') return [];
        var reps = d.Reps.Values.Where(r => "b" + (r.BranchId ?? 0) == key).OrderBy(r => r.Name, StringComparer.Create(Vi, false));
        return reps.Select(r => RepKey(r.Id)).ToList();
    }

    private static string Name(Data d, string key) => key switch
    {
        "all" => d.AllName,
        "b0" => "Chưa có phân hiệu",
        _ when key[0] == 'b' => d.Branches.GetValueOrDefault(int.Parse(key[1..], CultureInfo.InvariantCulture), ""),
        _ => d.Reps.GetValueOrDefault(Guid.ParseExact(key[1..], "N"))?.Name ?? "",
    };

    private static string Sub(Data d, string key) => key switch
    {
        "all" => $"{d.Branches.Count} phân hiệu",
        _ when key[0] == 'b' => $"{Children(d, key).Count} chuyên viên",
        _ => d.Areas.GetValueOrDefault(Guid.ParseExact(key[1..], "N")) ?? Name(d, "b" + (d.Reps.GetValueOrDefault(Guid.ParseExact(key[1..], "N"))?.BranchId ?? 0)),
    };

    /// <summary>Khu vực để nêu trong phương án (không nêu tên người, BR-219): khu vực đang phụ trách, chưa có thì phân hiệu.</summary>
    private static string Area(Data d, Guid rep) => d.Areas.GetValueOrDefault(rep) ?? (d.Reps.GetValueOrDefault(rep)?.BranchId is { } b && d.Branches.TryGetValue(b, out var bn) ? "phân hiệu " + bn : "khu vực chưa phân công");

    private static string Parent(Data d, string key) => key[0] == 'r' ? "b" + (d.Reps.GetValueOrDefault(Guid.ParseExact(key[1..], "N"))?.BranchId ?? 0) : "all";

    private static List<Crumb> Crumbs(Data d, string key, int? product)
    {
        var path = new List<string>();
        for (var k = key; ; k = Parent(d, k))
        {
            path.Insert(0, k);
            if (k == d.HomeKey || k == "all") break;
        }
        var crumbs = path.Select((k, i) => new Crumb(Name(d, k), i == path.Count - 1 && product is null ? null : "/admin/dien-bien?k=" + k)).ToList();
        if (product is { } p) crumbs.Add(new(d.Products.First(x => x.Id == p).Name, null));
        return crumbs;
    }

    private static TrendDriver Driver(string key, string name, string? sub, string? color, IReadOnlyList<int> data, IReadOnlyList<int> total) =>
        new(key, name, sub, color, data[0], data[^1], total[0] == 0 ? 0 : (decimal)data[0] / total[0], total[^1] == 0 ? 0 : (decimal)data[^1] / total[^1]);

    private static string Summary(Data d, string key, int? product, IReadOnlyList<int> series, IReadOnlyList<TrendDriver> byProduct, IReadOnlyList<TrendDriver> byChild)
    {
        var delta = series[^1] - series[0];
        if (delta == 0) return "Đứng yên trong khoảng này.";
        var where = new List<string>();
        if (product is null && (delta < 0 ? byProduct.FirstOrDefault() : byProduct.LastOrDefault()) is { } bp && bp.Delta * delta > 0) where.Add(bp.Name);
        if ((delta < 0 ? byChild.FirstOrDefault() : byChild.LastOrDefault()) is { } bc && bc.Delta * delta > 0) where.Add(bc.Name);
        return $"Tuần {WeekMath.IsoWeek(d.Weeks[^1])} bán {(delta < 0 ? "ít hơn" : "nhiều hơn")} {Math.Abs(delta).ToString("#,##0", Vi)} bao so với tuần {WeekMath.IsoWeek(d.Weeks[0])}"
            + (where.Count > 0 ? $", rõ nhất ở {string.Join(" và ", where)}." : ".");
    }

    private static List<TrendEvent> Events(Data d, int? product)
    {
        var (from, to) = (d.Weeks[0], d.Weeks[^1].AddDays(6));
        int Index(DateOnly x) => (x.DayNumber - from.DayNumber) / 7;
        var list = Tet.Where(t => t >= from && t <= to).Select(t => new TrendEvent(Index(t), "Tết")).ToList();
        list.AddRange(d.Products.Where(p => p.Launch is { } l && l >= from && l <= to && (product is null || p.Id == product))
            .Select(p => new TrendEvent(Index(p.Launch!.Value), "Bắt đầu bán " + p.Name)));
        return list.OrderBy(e => e.Index).ToList();
    }

    private TrendItem Item(Data d, string item)
    {
        var (k, p) = Split(item);
        var data = Ser(d, k, p);
        var pname = p is { } pp ? d.Products.FirstOrDefault(x => x.Id == pp).Name : null;
        return new(item, Name(d, k), pname ?? Sub(d, k), data, data[0], data[^1]);
    }

    /// <summary>Ứng viên cho danh sách giảm mạnh, tăng mạnh: từng phân hiệu và từng chuyên viên của nơi mở sẵn (Giám sát: phân hiệu được giao, BR-51), theo từng sản phẩm.</summary>
    private static IEnumerable<string> WatchCandidates(Data d, string start)
    {
        var places = (start == "all" ? Children(d, "all") : [start]).ToList();
        places.AddRange(places.Where(x => x[0] == 'b').SelectMany(b => Children(d, b)).ToList());
        return places.SelectMany(k => d.Products.Select(p => $"{k}|{p.Id}"));
    }

    private async Task<IReadOnlyList<TrendOption>> OptionsAsync(UserScope s, Data d, string key, int? product, Func<string, int?, bool, int> buyers, DateOnly today)
    {
        var last = d.Weeks.Count - 1;
        var reps = d.Reps.Values.Where(r => In(d, key, r.Id) && d.Cur.Keys.Any(c => c.Rep == r.Id)).ToList();
        var cells = new List<AdvisorCell>();
        foreach (var r in reps)
        {
            var onHand = await stock.GetOnHandAsync(r.Id);
            var daily = await stock.AverageDailySalesAsync(r.Id, 28, today);
            foreach (var (id, name, _) in d.Products)
                if (d.Cur.TryGetValue((r.Id, id), out var arr))
                    cells.Add(new AdvisorCell(RepKey(r.Id), Area(d, r.Id), id, name, arr[0], arr[last], buyers(RepKey(r.Id), id, false), buyers(RepKey(r.Id), id, true),
                        onHand.GetValueOrDefault(id), daily.GetValueOrDefault(id)));
        }
        var advReps = reps.Select(r =>
        {
            var bk = "b" + (r.BranchId ?? 0);
            return new AdvisorRep(RepKey(r.Id), Area(d, r.Id), r.StartDate is { } sd && sd > today.AddDays(-90), Ser(d, RepKey(r.Id), null)[last], buyers(RepKey(r.Id), null, true),
                Ser(d, bk, null)[last], buyers(bk, null, true));
        }).ToList();

        AdvisorShare? share = null;
        var news = await coverage.NewProductsAsync(today);
        if (news.Select(x => x.Id).FirstOrDefault(id => d.Products.Any(p => p.Id == id)) is var np and > 0)
        {
            var npName = d.Products.First(p => p.Id == np).Name;
            decimal Share(string k) { var t = Ser(d, k, null)[last]; return t == 0 ? 0 : (decimal)Ser(d, k, np)[last] / t; }
            var refShare = Share(d.HomeKey);
            var place = key == d.HomeKey && Children(d, key).Count > 0
                ? Children(d, key).Where(c => Ser(d, c, null)[last] > 0).OrderBy(Share).FirstOrDefault() ?? key
                : key;
            if (place != d.HomeKey)
                share = new AdvisorShare(place, place[0] == 'r' ? Area(d, Guid.ParseExact(place[1..], "N")) : Name(d, place), np, npName, Ser(d, place, np)[last], Ser(d, place, null)[last],
                    refShare, Name(d, d.HomeKey), buyers(place, np, true), buyers(place, null, true));
        }
        return TrendAdvisor.Options(cells, advReps, share, product);
    }
}
