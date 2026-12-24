using System.Globalization;
using FieldSalesDms.Web.Data;
using FieldSalesDms.Web.Domain;
using Microsoft.EntityFrameworkCore;

namespace FieldSalesDms.Web.Services.Insights;

public enum FindingKind { Risk, Opportunity, Trend, Chain }

/// <summary>Một số chính: giá trị, thay đổi (phần trăm hoặc điểm), câu nói rõ so với gì, 12 tháng đã hết để vẽ đường nhỏ.</summary>
public sealed record AnalysisHeadline(string Label, string Value, string Unit, decimal? Delta, string Versus, bool IsPoints, IReadOnlyList<int> Spark);

public sealed record FindingBar(string Label, double Value, bool On);

/// <summary>Một phát hiện có dẫn chứng (BR-197): biểu đồ nhỏ, ít nhất hai con số, một việc nên làm, nút sang màn chi tiết. Key dùng để ẩn.</summary>
public sealed record Finding(string Key, FindingKind Kind, string Title, IReadOnlyList<FindingBar> Bars, IReadOnlyList<(string Label, string Value)> Evidence, string Action, string Href);

/// <summary>Một lần mua: một điểm, một sản phẩm, một ngày. Đầu vào của phần độ ưa chuộng.</summary>
public readonly record struct Purchase(int OutletId, int ProductId, DateOnly Date);

/// <summary>Percent null khi nhóm chưa đủ số điểm (BR-196).</summary>
public sealed record PreferenceCell(int Outlets, int Frequent, decimal? Percent);
public sealed record PreferenceRow(int ProductId, string Name, int Index, IReadOnlyList<PreferenceCell> Cells, decimal? Rebuy, double? CycleDays, decimal Share);
public sealed record ProductSwitch(string From, string To, int Outlets);
public sealed record ProductPair(string A, string B, decimal Percent);
public sealed record PreferenceView(IReadOnlyList<string> Groups, IReadOnlyList<PreferenceRow> Rows, IReadOnlyList<ProductSwitch> Switches, IReadOnlyList<ProductPair> Pairs);

public sealed record AnalysisView(string PeriodKey, string Title, DateOnly From, DateOnly Through, IReadOnlyList<AnalysisHeadline> Headlines, IReadOnlyList<Finding> Findings, int Hidden, PreferenceView Preference, string GroupBy);

/// <summary>
/// Phân tích và dẫn chứng (A39, BR-196, BR-197). Số bao và tiền đọc từ <see cref="SalesCubeService"/> (đến hết hôm qua, như Thị trường), tuần lấy từ <see cref="TrendService"/>,
/// nhà phân phối lấy từ <see cref="SupplyChainService"/>, nên bấm vào từng phát hiện thấy đúng con số đó ở màn chi tiết.
/// </summary>
public sealed class AnalysisService(AppDbContext db, ScopeService scope, ChainFacts chain, SalesCubeService cube, MarketService market, TrendService trends, SupplyChainService supply,
    SettingService settings, UserPreferenceService prefs, IClock clock, ReadCache cache)
{
    public const int WindowDays = 90, SwitchDays = 45, LowStockDays = 5;
    private const string HiddenKey = "AnalysisHidden", AuditEntity = "Finding";
    private static readonly CultureInfo Vi = CultureInfo.GetCultureInfo("vi-VN");
    private static string N(double v) => v.ToString("N0", Vi);
    private static string P(decimal v) => v.ToString("0.#", Vi) + "%";

    public async Task<AnalysisView> GetAsync(UserScope s, string? period, string? groupBy, CancellationToken ct = default)
    {
        var through = await market.SoldThroughAsync(ct);
        return await cache.GetAsync(s, $"analysis|{period}|{groupBy}|{through:yyyyMMdd}", () => LoadAsync(s, period, groupBy, through, ct));
    }

    private async Task<AnalysisView> LoadAsync(UserScope s, string? period, string? groupBy, DateOnly through, CancellationToken ct)
    {
        var (key, from, title) = period switch
        {
            "quy" => ("quy", new DateOnly(through.Year, (through.Month - 1) / 3 * 3 + 1, 1), $"Phân tích quý {(through.Month + 2) / 3}/{through.Year}"),
            "nam" => ("nam", new DateOnly(through.Year, 1, 1), $"Phân tích năm {through.Year}"),
            _ => ("thang", new DateOnly(through.Year, through.Month, 1), $"Phân tích tháng {through.Month}/{through.Year}"),
        };
        var byProvince = groupBy == "tinh";
        var preference = await PreferenceAsync(s, byProvince, through, ct);
        var byType = byProvince ? await PreferenceAsync(s, false, through, ct) : preference;
        var chainNow = await supply.GetAsync(s, new ChainFilter(from, through));

        var hidden = await HiddenAsync(s);
        var all = new[] { await RiskAsync(s, through), Opportunity(byType), await TrendAsync(s, through), Chain(chainNow) }.OfType<Finding>()
            .Select(f => f with { Key = $"{f.Key}|{through.ToString("yyyy-MM", CultureInfo.InvariantCulture)}" }).ToList();
        var shown = all.Where(f => !hidden.Contains(f.Key)).ToList();
        return new AnalysisView(key, title, from, through, await HeadlinesAsync(s, from, through, chainNow, ct), shown, all.Count - shown.Count, preference, byProvince ? "tinh" : "loai");
    }

    /// <summary>Ẩn một phát hiện không đúng với riêng người xem trong tháng này; nhật ký ghi lại (BR-197).</summary>
    public async Task HideAsync(UserScope s, string key, string title)
    {
        if (key.Length is 0 or > 80) return;
        // Chỉ giữ khóa của tháng này và tháng trước, khóa cũ hết tác dụng
        var oldest = clock.BusinessDate(clock.UtcNow).AddMonths(-1).ToString("yyyy-MM", CultureInfo.InvariantCulture);
        var keep = (await HiddenAsync(s)).Where(k => string.CompareOrdinal(k[(k.LastIndexOf('|') + 1)..], oldest) >= 0).Append(key.Replace(';', ' ')).Distinct();
        await SaveHiddenAsync(s, string.Join(';', keep), key, "Ẩn phát hiện: " + (title.Length > 200 ? title[..200] : title));
    }

    public Task ShowAllAsync(UserScope s) => SaveHiddenAsync(s, "", "*", "Hiện lại các phát hiện đã ẩn");

    private async Task SaveHiddenAsync(UserScope s, string value, string key, string reason)
    {
        await prefs.SetAsync(s.UserId, HiddenKey, value, save: false);
        db.AuditLogs.Add(new AuditLog { AtUtc = clock.UtcNow, UserId = s.UserId, Entity = AuditEntity, Key = key, Action = AuditAction.Update, Reason = reason });
        await db.SaveChangesAsync();
    }

    private async Task<HashSet<string>> HiddenAsync(UserScope s) => [.. (await prefs.GetAsync(s.UserId, HiddenKey) ?? "").Split(';', StringSplitOptions.RemoveEmptyEntries)];

    // ---------- Bốn số chính ----------
    private async Task<IReadOnlyList<AnalysisHeadline>> HeadlinesAsync(UserScope s, DateOnly from, DateOnly through, ChainSummary c, CancellationToken ct)
    {
        var start = new DateOnly(from.Year - 1, 1, 1);
        var raw = await cube.Query(s, includeLegacy: true).Where(r => r.Date >= start && r.Date <= through)
            .GroupBy(r => new { r.Date, r.IsLegacy }).Select(g => new { g.Key.Date, g.Key.IsLegacy, Qty = g.Sum(x => x.Quantity), Money = g.Sum(x => x.Revenue) }).ToListAsync(ct);
        // Sổ cũ ghi cả tháng vào ngày 1: chia cho các ngày làm việc như Thị trường để so đúng cùng số ngày
        var days = raw.Where(r => !r.IsLegacy).Select(r => (r.Date, Qty: (double)r.Qty, r.Money))
            .Concat(raw.Where(r => r.IsLegacy && r.Qty > 0).SelectMany(r => MarketService.SpreadMonth(r.Date, r.Qty).Select(x => (Date: x.Day, x.Qty, Money: r.Money * (decimal)(x.Qty / r.Qty))))).ToList();
        (double Qty, decimal Money) Sum(DateOnly a, DateOnly b) => days.Where(d => d.Date >= a && d.Date <= b).Aggregate((0.0, 0m), (t, d) => (t.Item1 + d.Qty, t.Item2 + d.Money));
        static decimal? Pct(decimal a, decimal b) => b > 0 ? Math.Round(100 * (a - b) / b, 1) : null;

        // 12 tháng đã hết, cho đường nhỏ
        var month = new DateOnly(through.Year, through.Month, 1);
        var months = Enumerable.Range(0, 12).Select(i => month.AddMonths(i - 12)).ToList();
        var full = months.Select(m => Sum(m, m.AddMonths(1).AddDays(-1))).ToList();
        var (now, ly) = (Sum(from, through), Sum(from.AddYears(-1), through.AddYears(-1)));

        var buyers = (await chain.Sales(s).Where(f => f.Date >= months[0] && f.Date < month).GroupBy(f => new { f.Date.Year, f.Date.Month })
            .Select(g => new { g.Key.Year, g.Key.Month, Outlets = g.Select(x => x.OutletId).Distinct().Count() }).ToListAsync(ct)).ToDictionary(x => new DateOnly(x.Year, x.Month, 1), x => x.Outlets);
        Task<int> BuyersAsync(DateOnly to) => chain.Sales(s).Where(f => f.Date > to.AddDays(-28) && f.Date <= to).Select(f => f.OutletId).Distinct().CountAsync(ct);
        var (b1, b0) = (await BuyersAsync(through), await BuyersAsync(through.AddDays(-28)));

        // Tỷ trọng phòng = chuyên viên nhập / nhà phân phối bán ra, chỉ tính nơi có báo cáo bán ra trong khoảng ngày (BR-190)
        var withReport = c.Rows.Where(r => r.HasReport).ToList();
        var sold = withReport.Sum(r => r.Sold ?? 0);
        decimal? share = sold > 0 ? Math.Round(100m * withReport.Sum(r => r.RepReceived) / sold, 0) : null;
        var reports = await chain.Reports(s).Where(r => r.From >= months[0] && r.To < month).GroupBy(r => new { r.To.Year, r.To.Month })
            .Select(g => new { g.Key.Year, g.Key.Month, Qty = g.Sum(x => x.Qty) }).ToListAsync(ct);
        var taken = (await chain.Receipts(s).Where(r => r.Date >= months[0] && r.Date < month).GroupBy(r => new { r.Date.Year, r.Date.Month })
            .Select(g => new { g.Key.Year, g.Key.Month, Qty = g.Sum(x => x.Qty) }).ToListAsync(ct)).ToDictionary(x => (x.Year, x.Month), x => x.Qty);
        var shares = reports.Where(r => r.Qty > 0).OrderBy(r => (r.Year, r.Month)).Select(r => (int)Math.Round(100.0 * taken.GetValueOrDefault((r.Year, r.Month)) / r.Qty)).ToList();

        return
        [
            new("Sản lượng", N(now.Qty), "bao", Pct((decimal)now.Qty, (decimal)ly.Qty), "cùng kỳ", false, full.Select(m => (int)m.Qty).ToList()),
            new("Doanh thu", N((double)now.Money / 1e6), "triệu đồng", Pct(now.Money, ly.Money), "cùng kỳ", false, full.Select(m => (int)(m.Money / 1000)).ToList()),
            new("Điểm có mua trong 4 tuần", N(b1), "điểm", Pct(b1, b0), "4 tuần trước", false, months.Select(m => buyers.GetValueOrDefault(m)).ToList()),
            new("Tỷ trọng phòng", share is { } v ? $"{v:0}%" : "—", share is null ? "chưa có báo cáo bán ra" : "", share is { } x && shares.Count > 0 ? x - shares[^1] : null, "tháng trước", true, shares),
        ];
    }

    // ---------- Phát hiện ----------
    /// <summary>Rủi ro: nơi giảm nhiều bao nhất trong 8 tuần, ít nhất 5%.</summary>
    private async Task<Finding?> RiskAsync(UserScope s, DateOnly through)
    {
        var today = through.AddDays(1);
        if (await trends.GetAsync(s, null, null, 8, today) is not { } all) return null;
        var worst = all.ByChild.Where(c => c.First > 0 && 100m * c.Delta / c.First <= -5).MinBy(c => c.Delta);
        if (worst is null || await trends.GetAsync(s, worst.Key, null, 8, today) is not { } v) return null;
        var (run, w) = (DeclineRun(v.Series), v.Why);
        var pct = TrendService.Pct(v.First, v.Last) ?? 0;
        static double Each(int qty, int points) => points == 0 ? 0 : (double)qty / points;
        return new($"risk-{worst.Key}", FindingKind.Risk, run >= 3 ? $"{worst.Name} giảm {run} tuần liền" : $"{worst.Name} giảm {P(-pct)} sau 8 tuần", Weeks(v.Series, v),
            [("Sản lượng tuần", $"{N(v.First)} → {N(v.Last)} bao (−{P(-pct)})"), ("Điểm có mua trong tuần", $"{N(w.BuyersFirst)} → {N(w.BuyersLast)}"),
             ("Mỗi điểm lấy", $"{Each(w.QtyFirst, w.BuyersFirst).ToString("0.#", Vi)} → {Each(w.QtyLast, w.BuyersLast).ToString("0.#", Vi)} bao")],
            Math.Abs(w.ByPoints) >= Math.Abs(w.ByDepth) ? "Phần mất chủ yếu do ít điểm mua hơn. Xem các điểm đã ngừng lấy trước." : "Số điểm mua gần như giữ nguyên nhưng mỗi điểm lấy ít hơn. Kiểm tra giá và hàng đang bày ở đó.",
            // Diễn biến cần quyền riêng; ai không có thì đi sâu ở Thị trường (cùng trang Phân tích yêu cầu)
            s.Can(Perm.TrendView) ? $"/admin/dien-bien?k={worst.Key}&n=8" : "/admin/thi-truong");
    }

    private static List<FindingBar> Weeks(IReadOnlyList<int> data, TrendView v) => data.Select((q, i) => new FindingBar("Tuần từ " + v.WeekStarts[i].ToString("dd/MM", Vi), q, true)).ToList();

    /// <summary>Số tuần giảm liên tiếp tính từ tuần cuối.</summary>
    public static int DeclineRun(IReadOnlyList<int> weeks)
    {
        var n = 0;
        for (var i = weeks.Count - 1; i > 0 && weeks[i] < weeks[i - 1]; i--) n++;
        return n;
    }

    /// <summary>Cơ hội: loại điểm chuộng một sản phẩm hơn các loại khác nhiều nhất mà vẫn còn ít nhất 10 điểm chưa mua thường xuyên.</summary>
    public static Finding? Opportunity(PreferenceView v)
    {
        var best = v.Rows.SelectMany(r => r.Cells.Select((c, i) => (Row: r, Cell: c, Group: v.Groups[i], Others: r.Cells.Where((x, j) => j != i && x.Percent is not null).Select(x => x.Percent!.Value).DefaultIfEmpty(-1).Average())))
            .Where(x => x.Cell.Percent is { } p && x.Others >= 0 && p - x.Others >= 3 && x.Cell.Outlets - x.Cell.Frequent >= 10).OrderByDescending(x => x.Cell.Percent!.Value - x.Others).FirstOrDefault();
        if (best.Row is null) return null;
        var (row, cell, group) = (best.Row, best.Cell, best.Group.ToLower(Vi));
        var left = cell.Outlets - cell.Frequent;
        return new($"chance-{row.ProductId}-{best.Group}", FindingKind.Opportunity, $"{row.Name} được {group} ưa chuộng",
            row.Cells.Select((c, i) => new FindingBar(v.Groups[i], (double)(c.Percent ?? 0), v.Groups[i] == best.Group)).ToList(),
            [($"{best.Group} mua thường xuyên", $"{P(cell.Percent!.Value)}, loại khác {P(Math.Round(best.Others, 1))}"), ("Mua lại sau lần đầu", row.Rebuy is { } r ? P(r) + " điểm" : "chưa đủ số liệu"), ($"{best.Group} chưa mua thường xuyên", $"{N(left)} điểm")],
            $"Ưu tiên giới thiệu {row.Name} ở {N(left)} {group} này.", $"/admin/san-pham?sp={row.ProductId}");
    }

    /// <summary>Xu hướng: sản phẩm đổi tỷ trọng nhiều nhất trong 12 tuần, ít nhất 1 điểm phần trăm.</summary>
    private async Task<Finding?> TrendAsync(UserScope s, DateOnly through)
    {
        if (await trends.GetAsync(s, null, null, 12, through.AddDays(1)) is not { } v || v.ByProduct.Count < 2) return null;
        var (t0, t1) = (v.ByProduct.Sum(d => d.First), v.ByProduct.Sum(d => d.Last));
        if (t0 == 0 || t1 == 0) return null;
        decimal Before(TrendDriver d) => Math.Round(100m * d.First / t0, 1);
        decimal After(TrendDriver d) => Math.Round(100m * d.Last / t1, 1);
        decimal Move(TrendDriver d) => After(d) - Before(d);
        string Sh(TrendDriver d) => $"{P(Before(d))} → {P(After(d))}";
        var top = v.ByProduct.MaxBy(d => Math.Abs(Move(d)))!;
        if (Math.Abs(Move(top)) < 1) return null;
        var up = Move(top) > 0;
        var other = v.ByProduct.Where(d => Math.Sign(Move(d)) == (up ? -1 : 1)).MaxBy(d => Math.Abs(Move(d)));
        var series = v.Products.First(p => top.Key.EndsWith("|" + p.Id, StringComparison.Ordinal));
        var evidence = new List<(string, string)> { ($"Tỷ trọng {top.Name}", Sh(top)), ($"{top.Name} mỗi tuần", $"{N(top.First)} → {N(top.Last)} bao") };
        if (other is not null) evidence.Add(($"Tỷ trọng {other.Name}", Sh(other)));
        return new($"trend-{series.Id}", FindingKind.Trend, up ? $"{top.Name} tăng tỷ trọng sau 12 tuần" : $"{top.Name} giảm tỷ trọng sau 12 tuần", Weeks(series.Data, v), evidence,
            up ? $"Giữ đủ {top.Name} trên tay chuyên viên, tránh đứt hàng khi nhu cầu đang lên." : $"Xem {top.Name} giảm ở phân hiệu nào trước khi nhập thêm.", s.Can(Perm.TrendView) ? $"/admin/dien-bien?sp={series.Id}&n=12" : $"/admin/san-pham?sp={series.Id}");
    }

    /// <summary>Chuỗi hàng: nhà phân phối còn dưới 5 ngày hàng; không có thì nơi hàng đọng hoặc số lệch.</summary>
    public static Finding? Chain(ChainSummary c)
    {
        var rows = c.Rows.Where(r => r.DaysOfSupply is not null).OrderBy(r => r.DaysOfSupply).ToList();
        if (rows.Count == 0) return null;
        static (string, string) Stock(DistributorChainRow r) => (r.Name, $"{N(r.Stock)} bao, đủ {r.DaysOfSupply!.Value.ToString("0.#", Vi)} ngày");
        var total = ("Toàn phòng còn ở nhà phân phối", $"{N(c.DistributorStock)} bao");
        List<FindingBar> Bars(List<DistributorChainRow> on) => rows.Select(r => new FindingBar($"{r.Name} (ngày đủ bán)", (double)r.DaysOfSupply!.Value, on.Contains(r))).ToList();
        var low = rows.Where(r => r.DaysOfSupply < LowStockDays).ToList();
        if (low.Count > 0)
            return new("chain-low", FindingKind.Chain, $"{low.Count} nhà phân phối sắp hết hàng", Bars(low), [.. low.Take(3).Select(Stock), total], $"Đề nghị công ty xuất thêm cho {low.Count} nơi này.", "/admin/hang-hoa/chuoi-hang");
        var odd = rows.Where(r => r.Flags.Contains(ChainFlag.Mismatch) || r.Flags.Contains(ChainFlag.OverStock)).OrderByDescending(r => r.DaysOfSupply).ToList();
        return odd.Count == 0 ? null : new("chain-odd", FindingKind.Chain, $"{odd.Count} nhà phân phối hàng đọng hoặc số lệch", Bars(odd), [.. odd.Take(3).Select(Stock), total],
            "Đối chiếu số nhập, bán ra với nhà phân phối trước khi công ty xuất tiếp.", "/admin/hang-hoa/chuoi-hang");
    }

    // ---------- Độ ưa chuộng (BR-196) ----------
    private async Task<PreferenceView> PreferenceAsync(UserScope s, bool byProvince, DateOnly through, CancellationToken ct)
    {
        var since = through.AddDays(-WindowDays);
        var rows = await chain.Sales(s).Where(f => f.Date > since && f.Date <= through).Select(f => new { f.VisitId, f.OutletId, f.ProductId, f.Date, f.Qty }).ToListAsync(ct);
        var products = (await db.Products.AsNoTracking().Where(p => p.Status != ProductStatus.Draft).OrderBy(p => p.SortOrder).ThenBy(p => p.Name).Select(p => new { p.Id, p.Name }).ToListAsync(ct)).Select(p => (p.Id, p.Name)).ToList();
        var open = scope.Outlets(s).AsNoTracking().Where(o => o.LifecycleStage != LifecycleStage.Closed && o.LifecycleStage != LifecycleStage.Archived);
        var groups = byProvince ? (await open.Select(o => new { o.Id, o.Commune.Province.Name }).ToListAsync(ct)).ToDictionary(o => o.Id, o => o.Name)
            : (await open.Select(o => new { o.Id, o.Type }).ToListAsync(ct)).ToDictionary(o => o.Id, o => Labels.Of(o.Type));
        return Preference(rows.Select(r => new Purchase(r.OutletId, r.ProductId, r.Date)).Distinct().ToList(), rows.GroupBy(r => r.VisitId).Select(g => (IReadOnlySet<int>)g.Select(x => x.ProductId).ToHashSet()).ToList(),
            rows.GroupBy(r => r.ProductId).ToDictionary(g => g.Key, g => g.Sum(x => (long)x.Qty)), products, groups, through, await settings.GetIntAsync("PreferenceMinOutlets", 20));
    }

    /// <summary>Phần tính thuần. purchases: các lần mua trong 90 ngày; baskets: tập sản phẩm của từng phiếu có bán; groups: nhóm của mọi điểm đang hoạt động.</summary>
    public static PreferenceView Preference(IReadOnlyList<Purchase> purchases, IReadOnlyList<IReadOnlySet<int>> baskets, IReadOnlyDictionary<int, long> qty, IReadOnlyList<(int Id, string Name)> products,
        IReadOnlyDictionary<int, string> groups, DateOnly today, int minOutlets)
    {
        var names = groups.Values.Distinct().Order(StringComparer.Create(Vi, false)).ToList();
        var sizes = groups.GroupBy(g => g.Value).ToDictionary(g => g.Key, g => g.Count());
        var total = Math.Max(1, qty.Values.Sum());
        var byProduct = purchases.GroupBy(p => p.ProductId).ToDictionary(g => g.Key, g => g.GroupBy(x => x.OutletId).ToDictionary(x => x.Key, x => x.Select(y => y.Date).Distinct().Order().ToList()));
        var rows = products.Select((p, index) => (p, index)).Where(x => byProduct.ContainsKey(x.p.Id)).Select(x =>
        {
            var outlets = byProduct[x.p.Id];
            var frequent = outlets.Where(o => o.Value.Count >= 2).Select(o => groups.GetValueOrDefault(o.Key)).OfType<string>().GroupBy(g => g).ToDictionary(g => g.Key, g => g.Count());
            var gaps = outlets.Values.SelectMany(d => d.Zip(d.Skip(1), (a, b) => b.DayNumber - a.DayNumber)).Order().ToList();
            return new PreferenceRow(x.p.Id, x.p.Name, x.index,
                names.Select(g => new PreferenceCell(sizes[g], frequent.GetValueOrDefault(g), sizes[g] < minOutlets ? null : Math.Round(100m * frequent.GetValueOrDefault(g) / sizes[g], 1))).ToList(),
                outlets.Count < minOutlets ? null : Math.Round(100m * outlets.Count(o => o.Value.Count >= 2) / outlets.Count, 1),
                gaps.Count == 0 ? null : (gaps[(gaps.Count - 1) / 2] + gaps[gaps.Count / 2]) / 2.0, Math.Round(100m * qty.GetValueOrDefault(x.p.Id) / total, 1));
        }).ToList();

        var name = products.ToDictionary(p => p.Id, p => p.Name);
        // Đổi sản phẩm: thôi mua A ít nhất 45 ngày và lần đầu mua B (trong 90 ngày) là sau lần cuối mua A
        var switches = purchases.GroupBy(p => p.OutletId).SelectMany(o =>
        {
            var seen = o.GroupBy(x => x.ProductId).Select(g => (Id: g.Key, First: g.Min(x => x.Date), Last: g.Max(x => x.Date))).ToList();
            return seen.Where(a => a.Last <= today.AddDays(-SwitchDays)).SelectMany(a => seen.Where(b => b.Id != a.Id && b.First > a.Last).Select(b => (From: a.Id, To: b.Id)));
        }).GroupBy(x => x).OrderByDescending(g => g.Count()).Take(4).Select(g => new ProductSwitch(name.GetValueOrDefault(g.Key.From, ""), name.GetValueOrDefault(g.Key.To, ""), g.Count())).ToList();

        var pairs = baskets.SelectMany(b => b.SelectMany(x => b.Where(y => y > x).Select(y => (A: x, B: y)))).GroupBy(x => x).OrderByDescending(g => g.Count()).Take(4)
            .Select(g => new ProductPair(name.GetValueOrDefault(g.Key.A, ""), name.GetValueOrDefault(g.Key.B, ""), Math.Round(100m * g.Count() / baskets.Count, 1))).ToList();
        return new PreferenceView(names, rows, switches, pairs);
    }
}
