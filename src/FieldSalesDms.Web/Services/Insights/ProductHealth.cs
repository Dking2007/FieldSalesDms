using FieldSalesDms.Web.Data;
using FieldSalesDms.Web.Domain;
using Microsoft.EntityFrameworkCore;

namespace FieldSalesDms.Web.Services.Insights;

public enum ProductVerdict { Pillar, RoomToGrow, LowRepeat, Weak, Trial, NotEnough }

public enum TrendCall { Up, Flat, Down, Unknown }

/// <summary>Nhịp bán 12 tuần: Call là hướng đã qua kiểm định, WeeklyPct là mức đổi mỗi tuần so mức giữa; Holiday khi khoảng này có tuần quanh Tết.</summary>
public sealed record WeeklyTrend(TrendCall Call, double? WeeklyPct, bool Holiday);

/// <summary>Một mặt hàng trên bảng đánh giá (BR-223). Reach, Repeat tính bằng phần trăm trong 90 ngày; RepeatLow..RepeatHigh là khoảng tin cậy 80%.</summary>
public sealed record ProductHealthRow(int ProductId, string Name, int Index, int Buyers, int Outlets, double Reach, double? Repeat, double RepeatLow, double RepeatHigh,
    WeeklyTrend Trend, IReadOnlyList<int> Weeks, ProductVerdict Verdict, bool Borderline, int OnHand, decimal? DaysCover);

/// <summary>Một điểm bán để xếp khả năng lấy thêm mặt hàng: loại điểm, xã, các mặt hàng đã lấy trong 90 ngày.</summary>
public sealed record ShopFacts(int OutletId, string Type, int CommuneId, IReadOnlySet<int> Carried);

/// <summary>Kết quả xếp khả năng. Accuracy: trong 100 cặp (một điểm đã lấy, một điểm chưa lấy) xếp đúng bao nhiêu cặp khi thử trên phần điểm giấu đi; null khi chưa đủ điểm.</summary>
public sealed record ProspectRanking(IReadOnlyDictionary<int, double> Chance, int? Accuracy)
{
    public const int MinAccuracy = 60;
    public bool Reliable => Accuracy >= MinAccuracy;
}

/// <summary>
/// Đánh giá mặt hàng (BR-223): đặt độ phủ cạnh tỷ lệ mua lại, kèm nhịp bán 12 tuần đã loại dao động ngẫu nhiên. Chỉ mô tả số liệu, không đề xuất khuyến mại (BR-169).
/// Số điểm mua và mua lại tính như A18 (BR-196) nên khớp với phần chi tiết mặt hàng.
/// </summary>
public sealed class ProductHealthService(AppDbContext db, ScopeService scope, ChainFacts chain, StockService stock, SettingService settings, ReadCache cache)
{
    public const int WindowDays = 90, TrendWeeks = 12, MinTrendWeeks = 6, TrialDays = 45, Folds = 5, MinEachSide = 20;
    public const double HalfLine = 50, Z90 = 1.645;

    public Task<IReadOnlyList<ProductHealthRow>> GetAsync(UserScope s, DateOnly today) => cache.GetAsync(s, $"health|{today:yyyyMMdd}", () => LoadAsync(s, today));

    private IQueryable<Outlet> Open(UserScope s) => scope.Outlets(s).AsNoTracking().Where(o => o.LifecycleStage != LifecycleStage.Closed && o.LifecycleStage != LifecycleStage.Archived);

    private async Task<IReadOnlyList<ProductHealthRow>> LoadAsync(UserScope s, DateOnly today)
    {
        var products = await db.Products.AsNoTracking().Where(p => p.Status != ProductStatus.Discontinued && p.Status != ProductStatus.Draft).OrderBy(p => p.SortOrder).ThenBy(p => p.Name)
            .Select(p => new { p.Id, p.Name, p.LaunchDate }).ToListAsync();
        var since = today.AddDays(-WindowDays + 1);
        var sales = chain.Sales(s);
        var buyers = (await sales.Where(f => f.Date >= since && f.Date <= today).Select(f => new { f.ProductId, f.OutletId, f.Date }).Distinct()
            .GroupBy(x => new { x.ProductId, x.OutletId }).Select(g => new { g.Key.ProductId, Days = g.Count() }).ToListAsync())
            .GroupBy(x => x.ProductId).ToDictionary(g => g.Key, g => (All: g.Count(), Again: g.Count(x => x.Days >= 2)));
        var outlets = await Open(s).CountAsync();
        var thisWeek = WeekMath.WeekStartOf(today);
        var first = thisWeek.AddDays(-7 * TrendWeeks);
        var daily = (await sales.Where(f => f.Date >= first && f.Date < thisWeek).GroupBy(f => new { f.ProductId, f.Date }).Select(g => new { g.Key.ProductId, g.Key.Date, Qty = g.Sum(x => x.Qty) }).ToListAsync())
            .GroupBy(x => x.ProductId).ToDictionary(g => g.Key, g => g.GroupBy(x => (x.Date.DayNumber - first.DayNumber) / 7).ToDictionary(w => w.Key, w => w.Sum(x => x.Qty)));
        var flow = (await stock.GetFlowAsync(s, today, today)).GroupBy(f => f.ProductId).ToDictionary(g => g.Key, g => (Held: g.Sum(f => f.Current), Daily: g.Sum(f => f.AvgDaily28)));
        var min = await settings.GetIntAsync("PreferenceMinOutlets", 20);
        var holiday = Enumerable.Range(0, TrendWeeks).Any(i => LunarCalendar.TetWeekOffset(first.AddDays(7 * i)) is not null);

        return products.Select((p, i) =>
        {
            var (all, again) = buyers.GetValueOrDefault(p.Id);
            var weeks = Enumerable.Range(0, TrendWeeks).Select(w => daily.GetValueOrDefault(p.Id)?.GetValueOrDefault(w) ?? 0).ToList();
            var (held, perDay) = flow.GetValueOrDefault(p.Id);
            return Judge(p.Id, p.Name, i, all, again, outlets, weeks, p.LaunchDate is { } d && d <= today ? today.DayNumber - d.DayNumber : null, holiday, min)
                with { OnHand = held, DaysCover = perDay > 0 ? Math.Round(held / perDay, 1) : null };
        }).ToList();
    }

    /// <summary>Phần tính thuần. daysSinceLaunch null khi mặt hàng không có ngày ra mắt.</summary>
    public static ProductHealthRow Judge(int id, string name, int index, int buyers, int again, int outlets, IReadOnlyList<int> weeks, int? daysSinceLaunch, bool holiday, int minOutlets)
    {
        var reach = outlets == 0 ? 0 : Math.Round(100.0 * Math.Min(buyers, outlets) / outlets, 1);
        double? repeat = buyers == 0 ? null : Math.Round(100.0 * again / buyers, 1);
        var (low, high) = Wilson(again, buyers);
        var verdict = buyers < minOutlets ? ProductVerdict.NotEnough
            : daysSinceLaunch < TrialDays ? ProductVerdict.Trial
            : (reach >= HalfLine, repeat >= HalfLine) switch
            {
                (true, true) => ProductVerdict.Pillar,
                (false, true) => ProductVerdict.RoomToGrow,
                (true, false) => ProductVerdict.LowRepeat,
                _ => ProductVerdict.Weak,
            };
        var borderline = verdict is not (ProductVerdict.NotEnough or ProductVerdict.Trial) && low < HalfLine && high > HalfLine;
        return new(id, name, index, buyers, outlets, reach, repeat, low, high, TrendOf(weeks, holiday), weeks, verdict, borderline, 0, null);
    }

    /// <summary>Khoảng tin cậy 80% của một tỷ lệ (Wilson), tính bằng phần trăm: ít điểm thì khoảng rộng, tránh kết luận từ vài điểm mua lại.</summary>
    public static (double Low, double High) Wilson(int hit, int n)
    {
        if (n == 0) return (0, 100);
        double z = ForecastModels.Z80, p = (double)hit / n, d = 1 + z * z / n, mid = (p + z * z / (2 * n)) / d, half = z * Math.Sqrt(p * (1 - p) / n + z * z / (4.0 * n * n)) / d;
        return (Math.Round(100 * Math.Max(0, mid - half), 1), Math.Round(100 * Math.Min(1, mid + half), 1));
    }

    /// <summary>
    /// Nhịp bán từ tuần đầu có bán: độ dốc là số giữa của mọi cặp tuần (Theil–Sen) nên một tuần có đơn lớn bất thường không kéo lệch;
    /// chỉ gọi là tăng hay giảm khi kiểm định Mann–Kendall đạt mức tin cậy 90%, không thì là giữ mức.
    /// </summary>
    public static WeeklyTrend TrendOf(IReadOnlyList<int> weeks, bool holiday = false)
    {
        var y = weeks.SkipWhile(v => v == 0).ToArray();
        var n = y.Length;
        if (n < MinTrendWeeks) return new(TrendCall.Unknown, null, holiday);
        var slopes = new List<double>();
        var sign = 0;
        for (var i = 0; i < n; i++)
            for (var j = i + 1; j < n; j++) { slopes.Add((double)(y[j] - y[i]) / (j - i)); sign += Math.Sign(y[j] - y[i]); }
        var level = Median(y.Select(v => (double)v));
        if (level <= 0) return new(TrendCall.Unknown, null, holiday);
        var z = sign == 0 ? 0 : (sign - Math.Sign(sign)) / Math.Sqrt(n * (n - 1) * (2 * n + 5) / 18.0);
        return new(z >= Z90 ? TrendCall.Up : z <= -Z90 ? TrendCall.Down : TrendCall.Flat, Math.Round(100 * Median(slopes) / level, 1), holiday);
    }

    private static double Median(IEnumerable<double> v)
    {
        var a = v.Order().ToArray();
        return (a[(a.Length - 1) / 2] + a[a.Length / 2]) / 2;
    }

    /// <summary>Khả năng từng điểm đang hoạt động sẽ lấy mặt hàng, học từ các điểm giống nó (BR-223).</summary>
    public Task<ProspectRanking> ProspectsAsync(UserScope s, int productId, DateOnly today) => cache.GetAsync(s, $"prospects|{productId}|{today:yyyyMMdd}", async () =>
    {
        var since = today.AddDays(-WindowDays + 1);
        var carried = (await chain.Sales(s).Where(f => f.Date >= since && f.Date <= today).Select(f => new { f.OutletId, f.ProductId }).Distinct().ToListAsync()).ToLookup(x => x.OutletId, x => x.ProductId);
        var shops = (await Open(s).Select(o => new { o.Id, o.Type, o.CommuneId }).ToListAsync()).Select(o => new ShopFacts(o.Id, o.Type.ToString(), o.CommuneId, carried[o.Id].ToHashSet())).ToList();
        return Rank(shops, productId);
    });

    /// <summary>
    /// Phần tính thuần. Khả năng = tỷ lệ đã lấy của nhóm điểm cùng loại và cùng số mặt hàng khác đang lấy, chỉnh theo xã; nhóm ít điểm thì kéo về mức chung.
    /// Tự kiểm: chia điểm làm 5 phần, giấu từng phần rồi xếp thử bằng bốn phần còn lại.
    /// </summary>
    public static ProspectRanking Rank(IReadOnlyList<ShopFacts> shops, int productId)
    {
        double wins = 0, pairs = 0;
        for (var f = 0; f < Folds; f++)
        {
            var hidden = shops.Where(x => x.OutletId % Folds == f).ToList();
            var guess = Learn(shops.Where(x => x.OutletId % Folds != f), productId);
            var (yes, no) = (hidden.Where(x => x.Carried.Contains(productId)).Select(guess).ToList(), hidden.Where(x => !x.Carried.Contains(productId)).Select(guess).Order().ToArray());
            foreach (var v in yes)
            {
                var (below, upTo) = (LowerBound(no, v, false), LowerBound(no, v, true));
                wins += below + (upTo - below) / 2.0;
            }
            pairs += (double)yes.Count * no.Length;
        }
        var have = shops.Count(x => x.Carried.Contains(productId));
        var learned = Learn(shops, productId);
        return new(shops.Where(x => !x.Carried.Contains(productId)).ToDictionary(x => x.OutletId, x => Math.Round(learned(x), 3)),
            have < MinEachSide || shops.Count - have < MinEachSide || pairs == 0 ? null : (int)Math.Round(100 * wins / pairs));
    }

    private static int LowerBound(double[] sorted, double v, bool inclusive)
    {
        int lo = 0, hi = sorted.Length;
        while (lo < hi) { var mid = (lo + hi) / 2; if (sorted[mid] < v || inclusive && sorted[mid] == v) lo = mid + 1; else hi = mid; }
        return lo;
    }

    private static Func<ShopFacts, double> Learn(IEnumerable<ShopFacts> train, int productId)
    {
        const double pull = 10; // nhóm dưới khoảng 10 điểm thì tin mức chung nhiều hơn số của chính nhóm
        int Others(ShopFacts x) => Math.Min(4, x.Carried.Count - (x.Carried.Contains(productId) ? 1 : 0));
        var list = train.ToList();
        Dictionary<TKey, (int N, int K)> Count<TKey>(Func<ShopFacts, TKey> key) where TKey : notnull => list.GroupBy(key).ToDictionary(g => g.Key, g => (g.Count(), g.Count(x => x.Carried.Contains(productId))));
        static double Pulled((int N, int K) c, double toward) => (c.K + pull * toward) / (c.N + pull);
        var (types, groups, communes) = (Count(x => x.Type), Count(x => (x.Type, Others(x))), Count(x => x.CommuneId));
        var all = (list.Count(x => x.Carried.Contains(productId)) + 1.0) / (list.Count + 2.0);
        static double Odds(double p) => p / (1 - p);
        return x =>
        {
            var group = Pulled(groups.GetValueOrDefault((x.Type, Others(x))), Pulled(types.GetValueOrDefault(x.Type), all));
            var odds = Odds(group) * Odds(Pulled(communes.GetValueOrDefault(x.CommuneId), all)) / Odds(all);
            return odds / (1 + odds);
        };
    }
}
