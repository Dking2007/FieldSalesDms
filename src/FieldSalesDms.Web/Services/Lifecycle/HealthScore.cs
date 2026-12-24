namespace FieldSalesDms.Web.Services.Lifecycle;

/// <summary>
/// Độ ổn định mua hàng 0–100 (BR-160, lifecycle.md §1.4 bước 6; code giữ tên HealthScore).
/// Gần đây 40, đều đặn 25, xu hướng 20, tỷ lệ thành công 15, trừ 10 mỗi tín hiệu xấu đang mở (tối đa 3).
/// </summary>
public static class HealthScore
{
    public const int MaxPenaltySignals = 3;

    /// <summary>null khi chưa có đơn nào (BR-183: chưa đủ dữ liệu thì không đoán). trend null coi như 0%, success null coi như 0.</summary>
    public static int? Compute(int? daysSinceSale, int threshold, int saleDays90d, int cycleDays, decimal? trend90dPct, decimal? successRate90d, int openNegativeSignals)
    {
        if (daysSinceSale is not { } d) return null;
        var recency = 40m * Math.Clamp(1m - (decimal)d / Math.Max(1, threshold), 0m, 1m);
        var frequency = 25m * Math.Min(saleDays90d / (90m / Math.Max(1, cycleDays)), 1m);
        var trend = 20m * Math.Clamp(((trend90dPct ?? 0m) + 50m) / 100m, 0m, 1m);
        var success = 15m * Math.Clamp(successRate90d ?? 0m, 0m, 1m);
        var score = (int)Math.Round(recency + frequency + trend + success, MidpointRounding.AwayFromZero) - 10 * Math.Min(Math.Max(0, openNegativeSignals), MaxPenaltySignals);
        return Math.Clamp(score, 0, 100);
    }

    /// <summary>
    /// Tách độ ổn định thành 5 phần để giải thích trên hồ sơ (A27): bốn phần làm tròn sao cho cộng lại đúng tổng trước khi trừ (dư lớn nhất được làm tròn lên),
    /// phần trừ là điểm trừ thật sự áp dụng. Luôn có Recency + Frequency + Trend + Success − Penalty = Total = Compute(...).
    /// </summary>
    public static HealthBreakdown? Breakdown(int? daysSinceSale, int threshold, int saleDays90d, int cycleDays, decimal? trend90dPct, decimal? successRate90d, int openNegativeSignals)
    {
        var total = Compute(daysSinceSale, threshold, saleDays90d, cycleDays, trend90dPct, successRate90d, openNegativeSignals);
        if (total is not { } t || daysSinceSale is not { } d) return null;
        decimal[] raw =
        [
            40m * Math.Clamp(1m - (decimal)d / Math.Max(1, threshold), 0m, 1m),
            25m * Math.Min(saleDays90d / (90m / Math.Max(1, cycleDays)), 1m),
            20m * Math.Clamp(((trend90dPct ?? 0m) + 50m) / 100m, 0m, 1m),
            15m * Math.Clamp(successRate90d ?? 0m, 0m, 1m),
        ];
        var target = (int)Math.Round(raw.Sum(), MidpointRounding.AwayFromZero);
        var parts = raw.Select(x => (int)Math.Floor(x)).ToArray();
        foreach (var i in Enumerable.Range(0, 4).OrderByDescending(i => raw[i] - parts[i]).Take(Math.Max(0, target - parts.Sum()))) parts[i]++;
        return new HealthBreakdown(t, parts[0], parts[1], parts[2], parts[3], parts.Sum() - t);
    }
}

/// <summary>Độ ổn định tách phần: mua gần đây (40), mua đều đặn (25), lượng lấy tăng hay giảm (20), ghé là bán được (15), trừ tín hiệu xấu.</summary>
public sealed record HealthBreakdown(int Total, int Recency, int Frequency, int Trend, int Success, int Penalty);
