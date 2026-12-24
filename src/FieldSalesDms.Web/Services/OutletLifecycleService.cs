using System.Text.Json;
using FieldSalesDms.Web.Data;
using FieldSalesDms.Web.Domain;
using FieldSalesDms.Web.Services.Lifecycle;
using Microsoft.EntityFrameworkCore;

namespace FieldSalesDms.Web.Services;

/// <summary>
/// Vòng đời điểm bán (BR-101..103, 130..139, 157..160; lifecycle.md §1.4). Nạp dữ liệu, gọi các hàm thuần trong Services/Lifecycle, ghi kết quả.
/// Chỉ số (hạng, doanh thu 90 ngày, chu kỳ, độ ổn định…) ghi thẳng bằng ExecuteUpdate, không qua nhật ký sửa đổi (như lần ghé gần nhất ở M4):
/// đó là số tự tính, không phải thông tin điểm bán sửa tay. Đổi giai đoạn luôn có một dòng OutletStageHistory.
/// </summary>
public partial class OutletLifecycleService(AppDbContext db, ScopeService scope, SettingService settings, IClock clock, IAuditContext audit)
{
    public const int BatchSize = 500;
    public const int HistoryDays = 400;
    public const int ComebackDays = 30;
    public const string NightlyReason = "Tự tính hằng đêm";
    public const string ComebackReason = "Quay lại";
    public const string SaleReason = "Có đơn";

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public async Task<LifecycleSettings> LoadSettingsAsync()
    {
        var d = LifecycleSettings.Default;
        var freq = await settings.GetIntListAsync("VisitFrequencyByTier", [.. d.VisitFrequencyByTier]);
        return new(
            await settings.GetIntAsync("OnboardingDays", d.OnboardingDays),
            await settings.GetIntAsync("ProspectMaxVisits", d.ProspectMaxVisits),
            await settings.GetIntAsync("AtRiskMinDays", d.AtRiskMinDays),
            await settings.GetIntAsync("AtRiskMaxDays", d.AtRiskMaxDays),
            await settings.GetIntAsync("DormantOutletDays", d.DormantOutletDays),
            await settings.GetIntAsync("LostOutletDays", d.LostOutletDays),
            await settings.GetIntAsync("DefaultOrderCycleDays", d.DefaultOrderCycleDays),
            await settings.GetDecimalAsync("HabitEwmaAlpha", d.HabitEwmaAlpha),
            await settings.GetIntAsync("NewOutletDays", d.NewOutletDays),
            await settings.GetIntAsync("StaleOutletDays", d.StaleOutletDays),
            freq.Length == 5 && freq.All(x => x > 0) ? freq : d.VisitFrequencyByTier,
            TierRules.ParseThresholds(await settings.GetAsync("OutletTierThresholds")),
            await settings.GetIntAsync("NewProductDays", d.NewProductDays));
    }

    /// <summary>Job đêm: mọi điểm chưa gộp, chưa Đóng cửa / Lưu trữ, theo lô 500 điểm. Trả số điểm đã xử lý.</summary>
    public async Task<int> RecomputeAllAsync(DateOnly today, CancellationToken ct)
    {
        var s = await LoadSettingsAsync();
        var ids = await scope.Outlets(UserScope.System).AsNoTracking()
            .Where(o => o.LifecycleStage != LifecycleStage.Closed && o.LifecycleStage != LifecycleStage.Archived)
            .OrderBy(o => o.Id).Select(o => o.Id).ToListAsync(ct);
        foreach (var chunk in ids.Chunk(BatchSize)) await RecomputeOutletsAsync(chunk, today, s, ct);
        return ids.Count;
    }

    /// <summary>Tính lại một điểm (sau gộp, khôi phục, mở lại). Điểm Đóng cửa / Lưu trữ chỉ cập nhật chỉ số, giữ giai đoạn.</summary>
    public Task RecomputeAsync(int outletId, DateOnly today, CancellationToken ct = default) => RecomputeOutletsAsync([outletId], today, null, ct);

    /// <summary>Tính lại các điểm cho trước (một giao dịch). settings null thì đọc cấu hình. Chạy lại cùng ngày ra cùng kết quả, không thêm lịch sử, không mở trùng tín hiệu.</summary>
    public async Task RecomputeOutletsAsync(IReadOnlyCollection<int> outletIds, DateOnly today, LifecycleSettings? s = null, CancellationToken ct = default)
    {
        if (outletIds.Count == 0) return;
        s ??= await LoadSettingsAsync();
        var ids = outletIds.ToList();
        var ownTx = db.Database.CurrentTransaction is null ? await db.Database.BeginTransactionAsync(ct) : null;
        try
        {
            var data = await LoadBatchAsync(ids, today, ct);
            var now = clock.UtcNow;
            var habits = await db.OutletHabits.Where(h => ids.Contains(h.OutletId)).ToDictionaryAsync(h => h.OutletId, ct);
            var openSignals = (await db.HabitSignals.Where(x => ids.Contains(x.OutletId) && x.ClosedOn == null).ToListAsync(ct)).ToLookup(x => x.OutletId);

            foreach (var o in data.Outlets)
            {
                var r = Compute(o, data, today, s);

                // Tín hiệu: mở cái mới, đóng cái hết đúng (BR-159)
                var open = openSignals[o.Id].ToList();
                foreach (var sig in r.Signals.Where(x => !open.Any(y => y.Kind == x.Kind && y.ProductId == x.ProductId)))
                    db.HabitSignals.Add(new HabitSignal { OutletId = o.Id, Kind = sig.Kind, ProductId = sig.ProductId, OpenedOn = today });
                foreach (var old in open.Where(y => !r.Signals.Contains(new OpenSignal(y.Kind, y.ProductId)))) old.ClosedOn = today;

                if (!habits.TryGetValue(o.Id, out var h)) db.OutletHabits.Add(h = new OutletHabit { OutletId = o.Id });
                h.ProductMix = JsonSerializer.Serialize(r.Habit.ProductMix.Select(x => new { productId = x.ProductId, pct = x.Pct }), Json);
                h.UsualQuantities = JsonSerializer.Serialize(r.Habit.UsualQuantities.Select(x => new { productId = x.ProductId, qty = x.Qty }), Json);
                (h.AvgOrderValue, h.PreferredWeekday, h.PreferredDaypart, h.SuccessRate90d, h.Trend90dPct, h.ComputedAtUtc) =
                    (r.Habit.AvgOrderValue, r.Habit.PreferredWeekday, r.Habit.PreferredDaypart, r.Habit.SuccessRate90d, r.Habit.Trend90dPct, now);

                if (r.Outcome.Changed)
                    db.OutletStageHistories.Add(new OutletStageHistory
                    {
                        OutletId = o.Id, FromStage = o.Stage, ToStage = r.Outcome.Stage, ChangedAtUtc = now,
                        Reason = r.Outcome.Comeback ? ComebackReason : NightlyReason,
                    });
                await WriteMetricsAsync(o, r, now, ct);
            }
            await db.SaveChangesAsync(ct);
            if (ownTx is not null) await ownTx.CommitAsync(ct);
        }
        finally
        {
            if (ownTx is not null) await ownTx.DisposeAsync();
        }
    }

    // ---------- nạp dữ liệu ----------

    private sealed record OutletRow(int Id, LifecycleStage Stage, LifecycleStage? PendingStage, DateTime? PendingSinceUtc, DateTime CreatedAtUtc,
        Guid? RepId, DateOnly? ComebackUntil, DateOnly? ArchiveSuggestedOn);

    private sealed record VisitRow(int OutletId, DateOnly Date, DateTime VisitedAtUtc, bool Sold, bool Saved, decimal Amount,
        int? NoSaleReasonId, string? ReasonName, string? Note, List<LineRow> Lines);

    private sealed record LineRow(int ProductId, int Quantity);

    private sealed record Batch(List<OutletRow> Outlets, ILookup<int, VisitRow> Visits, ILookup<Guid, DateOnly> OffDays,
        IReadOnlyDictionary<int, int> PackStep, IReadOnlyDictionary<int, DateOnly> NewProducts);

    private async Task<Batch> LoadBatchAsync(List<int> ids, DateOnly today, CancellationToken ct)
    {
        var from = today.AddDays(-HistoryDays);
        var outlets = await db.Outlets.AsNoTracking().Where(o => ids.Contains(o.Id) && o.MergedIntoId == null)
            .Select(o => new OutletRow(o.Id, o.LifecycleStage, o.PendingStage, o.PendingSinceUtc, o.CreatedAtUtc, o.AssignedRepId, o.ComebackUntil, o.ArchiveSuggestedOn))
            .ToListAsync(ct);
        var visits = await db.Visits.AsNoTracking()
            .Where(v => ids.Contains(v.OutletId) && !v.IsCancelled && v.BusinessDate > from && v.BusinessDate <= today)
            .Select(v => new VisitRow(v.OutletId, v.BusinessDate, v.VisitedAtUtc, v.Result == VisitResult.Sold, v.Status == VisitStatus.Saved, v.TotalAmount,
                v.NoSaleReasonId, v.NoSaleReason != null ? v.NoSaleReason.Name : null, v.Note,
                v.Lines.Select(l => new LineRow(l.ProductId, l.Quantity)).ToList()))
            .ToListAsync(ct);
        var repIds = outlets.Where(o => o.RepId != null).Select(o => o.RepId!.Value).Distinct().ToList();
        var off = await db.PlanDays.AsNoTracking()
            .Where(d => d.DayType == PlanDayType.Off && repIds.Contains(d.WeeklyPlan.RepId) && d.Date > from && d.Date <= today)
            .Select(d => new { d.WeeklyPlan.RepId, d.Date }).ToListAsync(ct);
        var products = await db.Products.AsNoTracking().ToListAsync(ct);
        var newDays = await settings.GetIntAsync("NewProductDays", LifecycleSettings.Default.NewProductDays);
        var newProducts = products.Where(p => ProductRules.IsNew(p, today, newDays)).ToDictionary(p => p.Id, p => p.LaunchDate!.Value);
        return new(outlets, visits.ToLookup(v => v.OutletId), off.ToLookup(x => x.RepId, x => x.Date),
            products.ToDictionary(p => p.Id, p => PackStep(p.Unit)), newProducts);
    }

    /// <summary>Bước làm tròn số lượng quen: cây → 1, còn lại (bao) → 10 (câu hỏi mở 6).</summary>
    public static int PackStep(string? unit) => string.Equals(unit?.Trim(), "cây", StringComparison.OrdinalIgnoreCase) ? 1 : 10;

    // ---------- tính ----------

    private sealed record Computed(LifecycleOutcome Outcome, HabitResult Habit, IReadOnlySet<OpenSignal> Signals, int? Health, decimal Revenue90d, OutletTier Tier,
        DateTime? LastVisitAtUtc, DateTime? FirstSaleAtUtc, DateTime? LastSaleAtUtc, int UnsoldVisitCount, bool HasCurrentNewProduct);

    private Computed Compute(OutletRow o, Batch data, DateOnly today, LifecycleSettings s)
    {
        var all = data.Visits[o.Id].ToList();
        var saved = all.Where(v => v.Saved).OrderBy(v => v.VisitedAtUtc).ToList();
        var sales = saved.Where(v => v.Sold).ToList();
        var saleDays = sales.Select(v => v.Date).Distinct().OrderDescending().ToList();
        var off = o.RepId is { } rep ? data.OffDays[rep].ToHashSet() : [];
        var firstSale = saleDays.Count > 0 ? saleDays[^1] : (DateOnly?)null;
        var unsold = saved.Count(v => !v.Sold && (firstSale is null || v.Date < firstSale));

        var input = new LifecycleInput(o.Stage, o.PendingStage, o.PendingSinceUtc is { } p ? clock.BusinessDate(p) : null,
            clock.BusinessDate(o.CreatedAtUtc), saleDays, off, unsold, today);
        var outcome = LifecycleRules.Evaluate(input, s);

        var records = saved.Select(v => new SaleRecord(v.Date, clock.ToLocal(v.VisitedAtUtc), v.Sold, v.Amount,
            v.Lines.GroupBy(l => l.ProductId).ToDictionary(g => g.Key, g => g.Sum(l => l.Quantity)), v.NoSaleReasonId, v.Note,
            HabitSignalDetector.MentionsCompetitor(v.Note, v.ReasonName))).ToList();
        var habit = HabitCalculator.Compute(records, today, s.HabitEwmaAlpha, id => data.PackStep.GetValueOrDefault(id, 10));
        var signals = HabitSignalDetector.Detect(records, outcome.Cycle, outcome.DaysSinceSale, outcome.AtRiskThreshold, today);
        var health = HealthScore.Compute(outcome.DaysSinceSale, outcome.AtRiskThreshold, habit.SaleDays90d, outcome.Cycle.CycleDays,
            habit.Trend90dPct, habit.SuccessRate90d, signals.Count(x => HabitSignalDetector.IsNegative(x.Kind)));
        var from90 = today.AddDays(-HabitCalculator.WindowDays);
        var revenue = sales.Where(v => v.Date > from90).Sum(v => v.Amount);
        var hasNew = sales.Any(v => v.Lines.Any(l => data.NewProducts.TryGetValue(l.ProductId, out var launch) && v.Date >= launch));

        return new(outcome, habit, signals, health, revenue, TierRules.Classify(revenue, s.TierThresholds),
            all.Count > 0 ? all.Max(v => v.VisitedAtUtc) : null,
            sales.Count > 0 ? sales.Min(v => v.VisitedAtUtc) : null, sales.Count > 0 ? sales.Max(v => v.VisitedAtUtc) : null,
            unsold, hasNew);
    }

    private Task WriteMetricsAsync(OutletRow o, Computed r, DateTime now, CancellationToken ct)
    {
        var x = r.Outcome;
        var enough = x.Cycle.GapCount >= 2; // BR-183: chu kỳ, ngày dự kiến, độ đều cần ≥ 3 ngày mua
        int? cycle = enough ? x.Cycle.CycleDays : null;
        var next = enough ? x.Cycle.NextExpectedSale : null;
        var comeback = x.Comeback && r.LastSaleAtUtc is { } ls ? clock.BusinessDate(ls).AddDays(ComebackDays) : o.ComebackUntil;
        DateOnly? archive = x.SuggestArchive ? o.ArchiveSuggestedOn ?? clock.BusinessDate(now) : null;
        DateTime? pendingSince = x.PendingSince is { } ps ? clock.StartOfDayUtc(ps) : null;
        var stage = x.Stage;
        var changed = x.Changed;
        return db.Outlets.Where(e => e.Id == o.Id).ExecuteUpdateAsync(u => u
            .SetProperty(e => e.LifecycleStage, stage)
            .SetProperty(e => e.PendingStage, x.PendingStage)
            .SetProperty(e => e.PendingSinceUtc, pendingSince)
            .SetProperty(e => e.StageChangedAtUtc, e => changed ? now : e.StageChangedAtUtc)
            .SetProperty(e => e.Tier, r.Tier)
            .SetProperty(e => e.Revenue90d, r.Revenue90d)
            .SetProperty(e => e.LastVisitAtUtc, r.LastVisitAtUtc)
            .SetProperty(e => e.LastSaleAtUtc, r.LastSaleAtUtc)
            .SetProperty(e => e.FirstSaleAtUtc, r.FirstSaleAtUtc)
            .SetProperty(e => e.OrderCycleDays, cycle)
            .SetProperty(e => e.NextExpectedSaleAt, next)
            .SetProperty(e => e.Regularity, x.Cycle.Regularity)
            .SetProperty(e => e.HealthScore, r.Health)
            .SetProperty(e => e.ComebackUntil, comeback)
            .SetProperty(e => e.HasCurrentNewProduct, r.HasCurrentNewProduct)
            .SetProperty(e => e.ArchiveSuggestedOn, archive)
            .SetProperty(e => e.UnsoldVisitCount, r.UnsoldVisitCount), ct);
    }
}
