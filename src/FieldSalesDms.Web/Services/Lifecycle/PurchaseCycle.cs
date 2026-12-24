using FieldSalesDms.Web.Domain;

namespace FieldSalesDms.Web.Services.Lifecycle;

/// <summary>Chu kỳ mua của một điểm (BR-133, 157). GapCount: số khoảng cách đã dùng (tối đa 6); Regularity null khi chưa đủ 3 ngày mua.</summary>
public sealed record CycleInfo(int CycleDays, Regularity? Regularity, int GapCount, DateOnly? NextExpectedSale);

/// <summary>
/// Chu kỳ mua, độ đều, ngưỡng nguy cơ (lifecycle.md §1.4 bước 1–2). Hàm thuần.
/// Đếm ngày: ngày lịch trừ ngày Nghỉ trong kế hoạch của chuyên viên phụ trách; Chủ nhật vẫn tính (câu hỏi mở 5), để mua đều mỗi tuần ra C = 7.
/// </summary>
public static class PurchaseCycle
{
    public const int MaxGaps = 6;

    /// <summary>Số ngày trong khoảng (from, to], không tính ngày Nghỉ. to trước from thì 0.</summary>
    public static int DaysBetween(DateOnly from, DateOnly to, IReadOnlySet<DateOnly> offDays)
    {
        if (to <= from) return 0;
        var off = offDays.Count == 0 ? 0 : offDays.Count(d => d > from && d <= to);
        return Math.Max(0, to.DayNumber - from.DayNumber - off);
    }

    /// <summary>saleDays: các ngày có đơn (mỗi ngày một lần), mới nhất trước.</summary>
    public static CycleInfo Compute(IReadOnlyList<DateOnly> saleDays, IReadOnlySet<DateOnly> offDays, int defaultCycle)
    {
        var gaps = saleDays.Zip(saleDays.Skip(1), (newer, older) => DaysBetween(older, newer, offDays)).Take(MaxGaps).ToList();
        var enough = gaps.Count >= 2; // ≥ 3 ngày mua
        var cycle = enough ? Math.Max(1, (int)Math.Round(Median(gaps), MidpointRounding.AwayFromZero)) : defaultCycle;
        Regularity? reg = enough ? Cv(gaps) switch { <= 0.35 => Regularity.Regular, <= 0.7 => Regularity.Irregular, _ => Regularity.Random } : null;
        DateOnly? next = saleDays.Count > 0 && reg != Regularity.Random ? saleDays[0].AddDays(cycle) : null;
        return new(cycle, reg, gaps.Count, next);
    }

    /// <summary>BR-131: min(max(round(1,5 × C), min), max).</summary>
    public static int AtRiskThreshold(int cycleDays, int min, int max) =>
        Math.Min(Math.Max((int)Math.Round(1.5m * cycleDays, MidpointRounding.AwayFromZero), min), max);

    private static double Median(IReadOnlyList<int> xs)
    {
        var s = xs.Order().ToList();
        return s.Count % 2 == 1 ? s[s.Count / 2] : (s[s.Count / 2 - 1] + s[s.Count / 2]) / 2.0;
    }

    /// <summary>Hệ số biến thiên = độ lệch chuẩn (tổng thể) / trung bình.</summary>
    private static double Cv(IReadOnlyList<int> xs)
    {
        var mean = xs.Average();
        if (mean <= 0) return 0;
        var variance = xs.Sum(x => (x - mean) * (x - mean)) / xs.Count;
        return Math.Sqrt(variance) / mean;
    }
}
