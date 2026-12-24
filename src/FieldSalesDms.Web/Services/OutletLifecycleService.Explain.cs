using FieldSalesDms.Web.Services.Lifecycle;

namespace FieldSalesDms.Web.Services;

/// <summary>Giải thích chỉ số của một điểm cho hồ sơ 360° (A27): cùng dữ liệu và cùng cách tính với job đêm, tính tại chỗ, không ghi gì.</summary>
public sealed record HealthExplain(HealthBreakdown? Health, int? DaysSinceSale, int AtRiskThreshold, int CycleDays, int SaleDays90d);

public partial class OutletLifecycleService
{
    public async Task<HealthExplain?> ExplainAsync(int outletId, DateOnly today, CancellationToken ct = default)
    {
        var s = await LoadSettingsAsync();
        var data = await LoadBatchAsync([outletId], today, ct);
        if (data.Outlets.Count == 0) return null;
        var r = Compute(data.Outlets[0], data, today, s);
        var x = r.Outcome;
        var health = HealthScore.Breakdown(x.DaysSinceSale, x.AtRiskThreshold, r.Habit.SaleDays90d, x.Cycle.CycleDays,
            r.Habit.Trend90dPct, r.Habit.SuccessRate90d, r.Signals.Count(k => HabitSignalDetector.IsNegative(k.Kind)));
        return new(health, x.DaysSinceSale, x.AtRiskThreshold, x.Cycle.CycleDays, r.Habit.SaleDays90d);
    }
}
