using FieldSalesDms.Web.Domain;

namespace FieldSalesDms.Web.Services.Lifecycle;

/// <summary>
/// Một lượt ghé (phiếu đơn đã vào sổ, chưa hủy) dùng cho thói quen và tín hiệu. VisitedAtLocal: giờ Việt Nam lúc lập.
/// CompetitorMention: ghi chú hoặc lý do không bán nhắc tới đối thủ (service tính bằng HabitSignalDetector.MentionsCompetitor khi nạp).
/// </summary>
public sealed record SaleRecord(DateOnly Date, DateTime VisitedAtLocal, bool Sold, decimal Amount,
    IReadOnlyDictionary<int, int> Qty, int? NoSaleReasonId, string? Note, bool CompetitorMention);

/// <summary>Kết quả thói quen 90 ngày (BR-139, 158). Pct là phần trăm (0–100), SuccessRate90d là tỷ lệ (0–1), Trend90dPct là phần trăm.</summary>
public sealed record HabitResult(IReadOnlyList<(int ProductId, decimal Pct)> ProductMix, IReadOnlyList<(int ProductId, int Qty)> UsualQuantities,
    decimal? AvgOrderValue, DayOfWeek? PreferredWeekday, Daypart? PreferredDaypart, decimal? SuccessRate90d, decimal? Trend90dPct, int SaleDays90d);

/// <summary>
/// Thói quen mua (lifecycle.md §1.3, §1.4 bước 3–4). Hàm thuần.
/// Không làm "điểm 1–5 theo phân vị trong phân hiệu" của BR-139 (câu hỏi mở 11: trùng ý RFM đã bỏ ở BR-141).
/// </summary>
public static class HabitCalculator
{
    public const int WindowDays = 90;
    /// <summary>Số lượng quen tính cho các sản phẩm có trong 6 đơn gần nhất (lifecycle.md §1.3).</summary>
    public const int UsualOrders = 6;
    public const decimal PreferredShare = 0.4m;
    public const int PreferredMinOrders = 4;
    public const decimal MaxTrendPct = 99_999m;

    public static HabitResult Compute(IReadOnlyList<SaleRecord> visitsOldestFirst, DateOnly today, decimal alpha, Func<int, int> roundStep)
    {
        var all = visitsOldestFirst.OrderBy(v => v.VisitedAtLocal).ToList();
        var from = today.AddDays(-WindowDays);
        var recent = all.Where(v => v.Date > from && v.Date <= today).ToList();
        var sold90 = recent.Where(v => v.Sold).ToList();
        var soldAll = all.Where(v => v.Sold).ToList();

        // Cơ cấu sản phẩm: % số lượng 90 ngày, làm tròn 1 chữ số, phần lẻ dồn vào sản phẩm lớn nhất để cộng đúng 100
        var qty = sold90.SelectMany(v => v.Qty).GroupBy(x => x.Key).Select(g => (ProductId: g.Key, Qty: g.Sum(x => x.Value))).Where(x => x.Qty > 0)
            .OrderByDescending(x => x.Qty).ThenBy(x => x.ProductId).ToList();
        var total = qty.Sum(x => x.Qty);
        var mix = qty.Select(x => (x.ProductId, Pct: Math.Round(100m * x.Qty / total, 1, MidpointRounding.AwayFromZero))).ToList();
        if (mix.Count > 0) mix[0] = (mix[0].ProductId, mix[0].Pct + 100m - mix.Sum(x => x.Pct));

        // Số lượng quen: EWMA từng sản phẩm trên các đơn có sản phẩm đó (BR-158)
        var usualIds = soldAll.TakeLast(UsualOrders).SelectMany(v => v.Qty.Where(q => q.Value > 0).Select(q => q.Key)).Distinct().Order().ToList();
        var usual = usualIds.Select(p => (ProductId: p, Qty: Ewma(soldAll.Where(v => v.Qty.GetValueOrDefault(p) > 0).Select(v => v.Qty[p]).ToList(), alpha, roundStep(p))))
            .Where(x => x.Qty > 0).ToList();

        decimal? avg = sold90.Count > 0 ? Math.Round(sold90.Average(v => v.Amount), 0, MidpointRounding.AwayFromZero) : null;
        decimal? success = recent.Count > 0 ? Math.Round((decimal)sold90.Count / recent.Count, 2, MidpointRounding.AwayFromZero) : null;

        var revenueNow = sold90.Sum(v => v.Amount);
        var before = from.AddDays(-WindowDays);
        var revenueBefore = all.Where(v => v.Sold && v.Date > before && v.Date <= from).Sum(v => v.Amount);
        decimal? trend = revenueBefore > 0
            ? Math.Clamp(Math.Round((revenueNow / revenueBefore - 1) * 100, 2, MidpointRounding.AwayFromZero), -100m, MaxTrendPct) : null;

        return new(mix, usual, avg, Preferred(sold90, v => v.Date.DayOfWeek), Preferred(sold90, v => PartOf(v.VisitedAtLocal)),
            success, trend, sold90.Select(v => v.Date).Distinct().Count());
    }

    /// <summary>EWMA_new = α × q + (1 − α) × EWMA_cũ, làm tròn tới bội step; còn mua (> 0) thì tối thiểu 1 step.</summary>
    public static int Ewma(IReadOnlyList<int> qtyOldestFirst, decimal alpha, int step)
    {
        if (qtyOldestFirst.Count == 0) return 0;
        step = Math.Max(1, step);
        decimal e = qtyOldestFirst[0];
        foreach (var q in qtyOldestFirst.Skip(1)) e = alpha * q + (1 - alpha) * e;
        if (e <= 0) return 0;
        var rounded = (int)Math.Round(e / step, MidpointRounding.AwayFromZero) * step;
        return Math.Max(step, rounded);
    }

    /// <summary>Sáng trước 11h, trưa 11–14h, chiều từ 14h.</summary>
    public static Daypart PartOf(DateTime local) => local.Hour switch { < 11 => Daypart.Morning, < 14 => Daypart.Midday, _ => Daypart.Afternoon };

    /// <summary>Giá trị chiếm ≥ 40% số đơn và ≥ 4 đơn; bằng nhau hoặc chưa đủ thì không đoán (null).</summary>
    private static T? Preferred<T>(IReadOnlyList<SaleRecord> orders, Func<SaleRecord, T> key) where T : struct
    {
        if (orders.Count == 0) return null;
        var groups = orders.GroupBy(key).Select(g => (g.Key, N: g.Count())).OrderByDescending(x => x.N).ToList();
        var top = groups[0];
        if (groups.Count > 1 && groups[1].N == top.N) return null;
        return top.N >= PreferredMinOrders && top.N >= PreferredShare * orders.Count ? top.Key : null;
    }
}
