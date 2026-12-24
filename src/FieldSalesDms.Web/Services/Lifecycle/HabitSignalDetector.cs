using FieldSalesDms.Web.Domain;

namespace FieldSalesDms.Web.Services.Lifecycle;

/// <summary>Tín hiệu đang đúng. ProductId chỉ có ở ProductDropped, ProductAdded.</summary>
public sealed record OpenSignal(HabitSignalKind Kind, int? ProductId);

/// <summary>
/// Tín hiệu đổi thói quen (BR-159, lifecycle.md §1.4 bước 5). Hàm thuần: trả các tín hiệu đang đúng hôm nay;
/// service mở tín hiệu mới, đóng tín hiệu không còn trong danh sách (tự đóng khi điều kiện hết đúng).
/// </summary>
public static class HabitSignalDetector
{
    public const decimal StretchFactor = 1.3m;
    public const decimal QtyDropRatio = 0.7m;
    public const decimal DroppedMinShare = 0.2m;
    public const int NoSaleStreakVisits = 3;
    public const int CompetitorDays = 30;
    public const int CompetitorMinNotes = 2;

    public static IReadOnlySet<OpenSignal> Detect(IReadOnlyList<SaleRecord> visitsOldestFirst, CycleInfo cycle, int? daysSinceSale, int threshold, DateOnly today)
    {
        var all = visitsOldestFirst.OrderBy(v => v.VisitedAtLocal).ToList();
        var sold = all.Where(v => v.Sold).ToList();
        var set = new HashSet<OpenSignal>();

        // Sắp trễ: D > 1,3 × C và chưa tới ngưỡng nguy cơ
        if (daysSinceSale is { } d && d > StretchFactor * cycle.CycleDays && d <= threshold) set.Add(new(HabitSignalKind.CycleStretch, null));

        // Tổng 3 đơn gần nhất < 70% của 3 đơn trước đó
        if (sold.Count >= 6)
        {
            var last3 = sold.TakeLast(3).Sum(v => v.Qty.Values.Sum());
            var prev3 = sold.SkipLast(3).TakeLast(3).Sum(v => v.Qty.Values.Sum());
            if (prev3 > 0 && last3 < QtyDropRatio * prev3) set.Add(new(HabitSignalKind.QtyDrop, null));
        }

        if (sold.Count >= 3)
        {
            var lastTwo = sold.TakeLast(2).ToList();
            var earlier = sold.SkipLast(2).ToList();
            var inLastTwo = lastTwo.Select(v => v.Qty.Where(q => q.Value > 0).Select(q => q.Key).ToHashSet()).ToList();

            // Bỏ một dòng: sản phẩm ≥ 20% cơ cấu 90 ngày trước 2 đơn gần nhất, 2 đơn đó không có
            var windowStart = lastTwo[0].Date.AddDays(-HabitCalculator.WindowDays);
            var window = earlier.Where(v => v.Date > windowStart).SelectMany(v => v.Qty).GroupBy(q => q.Key).ToDictionary(g => g.Key, g => g.Sum(q => q.Value));
            var windowTotal = window.Values.Sum();
            if (windowTotal > 0)
                foreach (var (p, q) in window.Where(x => x.Value >= DroppedMinShare * windowTotal))
                    if (!inLastTwo[0].Contains(p) && !inLastTwo[1].Contains(p)) set.Add(new(HabitSignalKind.ProductDropped, p));

            // Mở rộng: sản phẩm chưa từng lấy xuất hiện ở 2 đơn liên tiếp gần nhất
            var before = earlier.SelectMany(v => v.Qty.Where(q => q.Value > 0).Select(q => q.Key)).ToHashSet();
            foreach (var p in inLastTwo[0].Intersect(inLastTwo[1]).Where(p => !before.Contains(p))) set.Add(new(HabitSignalKind.ProductAdded, p));
        }

        // ≥ 3 lượt gần nhất liên tiếp không bán
        if (all.Count >= NoSaleStreakVisits && all.TakeLast(NoSaleStreakVisits).All(v => !v.Sold)) set.Add(new(HabitSignalKind.NoSaleStreak, null));

        // Nhắc đối thủ ≥ 2 lần trong 30 ngày
        var since = today.AddDays(-CompetitorDays);
        if (all.Count(v => v.CompetitorMention && v.Date > since && v.Date <= today) >= CompetitorMinNotes) set.Add(new(HabitSignalKind.CompetitorNote, null));

        return set;
    }

    /// <summary>Tín hiệu xấu (trừ điểm độ ổn định): mọi loại trừ Mở rộng.</summary>
    public static bool IsNegative(HabitSignalKind k) => k != HabitSignalKind.ProductAdded;

    /// <summary>Ghi chú hoặc lý do không bán có nhắc "đối thủ" (so không dấu).</summary>
    public static bool MentionsCompetitor(string? note, string? reasonName) =>
        TextSearch.Fold(note).Contains("doi thu", StringComparison.Ordinal) || TextSearch.Fold(reasonName).Contains("doi thu", StringComparison.Ordinal);
}
