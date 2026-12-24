using System.Globalization;
using FieldSalesDms.Web.Data;
using FieldSalesDms.Web.Domain;
using FieldSalesDms.Web.Services.Lifecycle;
using Microsoft.EntityFrameworkCore;

namespace FieldSalesDms.Web.Services.Insights;

/// <summary>Một lượt ghé để tính đặc trưng thôi mua.</summary>
public readonly record struct ChurnVisit(DateOnly Date, bool Sold, int Qty, bool Competitor);

/// <summary>Đặc trưng thôi mua tại một ngày (market-intelligence §2.4): D/C, xu hướng số lượng, chuỗi ghé không bán, ghi chú đối thủ, mật độ điểm khác trong 500 m.</summary>
public sealed record ChurnFeatures(double LateRatio, double QtyTrend, int NoSaleStreak, int CompetitorNotes, int NearbyOutlets)
{
    public const int DefaultCycle = 30;

    public double[] Vector => [LateRatio, -QtyTrend, NoSaleStreak, CompetitorNotes, NearbyOutlets];

    /// <summary>Đặc trưng tại ngày <paramref name="t"/> từ các lượt ghé tới hết ngày đó; null khi không có đơn trong 90 ngày (không phải điểm đang mua).</summary>
    public static ChurnFeatures? At(DateOnly t, IReadOnlyList<ChurnVisit> visits, int nearby)
    {
        var upTo = visits.Where(v => v.Date <= t).OrderBy(v => v.Date).ToList();
        var sales = upTo.Where(v => v.Sold && v.Qty > 0).ToList();
        if (sales.Count == 0 || sales[^1].Date <= t.AddDays(-90)) return null;
        var days = sales.Where(v => v.Date > t.AddDays(-180)).Select(v => v.Date).Distinct().ToList();
        var gaps = days.Zip(days.Skip(1), (a, b) => b.DayNumber - a.DayNumber).Order().ToList();
        double cycle = gaps.Count >= 2 ? gaps[gaps.Count / 2] : DefaultCycle; // trung vị khi có ≥ 3 lần mua (BR-133)
        var late = (t.DayNumber - sales[^1].Date.DayNumber) / Math.Max(1, cycle);
        double Qty(int from, int to) => sales.Where(v => v.Date > t.AddDays(-from) && v.Date <= t.AddDays(-to)).Sum(v => v.Qty);
        var (recent, before) = (Qty(45, 0), Qty(90, 45));
        var trend = before > 0 ? (recent - before) / before : 0;
        var streak = upTo.AsEnumerable().Reverse().TakeWhile(v => !v.Sold).Count();
        var competitor = upTo.Count(v => v.Competitor && v.Date > t.AddDays(-90));
        return new(Math.Round(late, 2), Math.Round(trend, 3), streak, competitor, nearby);
    }

    private static readonly CultureInfo Vi = CultureInfo.GetCultureInfo("vi-VN");

    /// <summary>Câu lý do của đặc trưng i, null khi giá trị không đáng nêu.</summary>
    public string? Reason(int feature) => feature switch
    {
        0 when LateRatio > 1 => $"Trễ {LateRatio.ToString("0.#", Vi)} lần chu kỳ",
        1 when QtyTrend <= -0.1 => $"Giảm {Math.Round(-QtyTrend * 100, MidpointRounding.AwayFromZero).ToString("0", Vi)}% số lượng",
        2 when NoSaleStreak >= 2 => $"{NoSaleStreak} lần ghé liền không bán",
        3 when CompetitorNotes >= 1 => $"{CompetitorNotes} lần ghi chú đối thủ",
        4 when NearbyOutlets >= 5 => $"{NearbyOutlets} điểm khác trong 500 m",
        _ => null,
    };

    /// <summary>Lý do theo luật khi chưa có mô hình: xếp theo mức nặng so với ngưỡng.</summary>
    public IReadOnlyList<string> RuleReasons() =>
        new (int F, double Severity)[] { (0, LateRatio - 1), (1, -QtyTrend - 0.1), (2, (NoSaleStreak - 1) / 2.0), (3, CompetitorNotes / 2.0), (4, (NearbyOutlets - 4) / 10.0) }
            .OrderByDescending(x => x.Severity).Select(x => Reason(x.F)).OfType<string>().Take(3).ToList();
}

public sealed record ChurnRow(int OutletId, string OutletName, string? RepName, double Probability, IReadOnlyList<string> Reasons);

/// <summary>Điểm có khả năng thôi mua cao nhất của lần tính gần nhất; <see cref="AsOf"/> null là chưa có lần tính nào.</summary>
public sealed record ChurnView(DateOnly? AsOf, string? Method, int Scored, IReadOnlyList<ChurnRow> Top);

/// <summary>
/// Dự đoán điểm bán sắp thôi mua (market-intelligence §2.4), chạy hằng tháng trong InsightMonthlyJob. Nhãn huấn luyện: điểm đang mua mà trong 60 ngày sau
/// chuyển Ngủ đông hoặc Mất (<see cref="OutletStageHistory"/>). Dưới <see cref="MinCases"/> ca thì theo luật: khả năng = (100 − điểm sức khỏe) / 100;
/// đủ ca thì học hồi quy logistic. Chỉ là số tham khảo theo điểm bán, không giao cho ai (BR-219).
/// </summary>
public sealed class ChurnService(AppDbContext db, ScopeService scope, IClock clock, ILogger<ChurnService> log)
{
    public const int MinCases = 300, HorizonDays = 60, TrainMonths = 24;
    public const string Rule = "Rule", Logistic = "Logistic";

    public static string MethodFor(int cases) => cases >= MinCases ? Logistic : Rule;

    public async Task<int> RunMonthlyAsync(DateOnly asOf, CancellationToken ct = default)
    {
        var from = asOf.AddMonths(-TrainMonths).AddDays(-180);
        var reasons = await db.NoSaleReasons.AsNoTracking().ToDictionaryAsync(r => r.Id, r => r.Name, ct);
        var raw = await SalesQuery.ValidVisits(db.Visits.AsNoTracking()).Where(v => v.BusinessDate >= from && v.BusinessDate <= asOf)
            .Select(v => new { v.OutletId, v.BusinessDate, Sold = v.Result == VisitResult.Sold, Qty = v.Lines.Sum(l => l.Quantity), v.NoSaleReasonId, v.Note }).ToListAsync(ct);
        var visits = raw.GroupBy(v => v.OutletId).ToDictionary(g => g.Key, g => (IReadOnlyList<ChurnVisit>)g
            .Select(v => new ChurnVisit(v.BusinessDate, v.Sold, v.Qty, HabitSignalDetector.MentionsCompetitor(v.Note, v.NoSaleReasonId is { } r ? reasons.GetValueOrDefault(r) : null)))
            .OrderBy(v => v.Date).ToList());
        var ids = visits.Keys.ToList();
        var outlets = await db.Outlets.AsNoTracking().Where(o => ids.Contains(o.Id) && o.MergedIntoId == null)
            .Select(o => new { o.Id, o.Latitude, o.Longitude, o.HealthScore, o.LifecycleStage }).ToListAsync(ct);
        var nearby = Nearby(outlets.Where(o => o.Latitude is not null && o.Longitude is not null && o.LifecycleStage is not (LifecycleStage.Closed or LifecycleStage.Archived or LifecycleStage.Lost))
            .Select(o => (o.Id, o.Latitude!.Value, o.Longitude!.Value)).ToList());

        // Ca huấn luyện: mỗi cuối tháng T (T + 60 ngày ≤ hôm nay), điểm đang mua tại T; nhãn 1 khi trong (T, T + 60] chuyển Ngủ đông / Mất
        var lost = (await db.OutletStageHistories.AsNoTracking().Where(h => h.ToStage == LifecycleStage.Dormant || h.ToStage == LifecycleStage.Lost)
            .Select(h => new { h.OutletId, h.ChangedAtUtc }).ToListAsync(ct)).Select(h => (h.OutletId, Day: clock.BusinessDate(h.ChangedAtUtc))).ToList();
        var lostBy = lost.GroupBy(h => h.OutletId).ToDictionary(g => g.Key, g => g.Select(x => x.Day).ToList());
        var samples = new List<(double[] X, int Y)>();
        for (var t = MonthEnd(asOf.AddMonths(-TrainMonths)); t.AddDays(HorizonDays) <= asOf; t = MonthEnd(t.AddDays(1)))
            foreach (var (id, vs) in visits)
                if (ChurnFeatures.At(t, vs, nearby.GetValueOrDefault(id)) is { } f)
                    samples.Add((f.Vector, lostBy.TryGetValue(id, out var days) && days.Any(d => d > t && d <= t.AddDays(HorizonDays)) ? 1 : 0));
        var cases = samples.Count(s => s.Y == 1);
        var method = MethodFor(cases);
        LogisticRegression? model = null;
        if (method == Logistic)
        {
            model = new LogisticRegression();
            model.Fit([.. samples.Select(s => s.X)], [.. samples.Select(s => s.Y)]);
        }

        var now = clock.UtcNow;
        var rows = new List<ChurnScore>();
        foreach (var o in outlets)
        {
            if (ChurnFeatures.At(asOf, visits[o.Id], nearby.GetValueOrDefault(o.Id)) is not { } f) continue;
            if (model is null)
            {
                if (o.HealthScore is not { } h) continue; // chưa có điểm sức khỏe: chưa đủ dữ liệu (BR-183)
                rows.Add(new ChurnScore { OutletId = o.Id, AsOf = asOf, ComputedAtUtc = now, Method = Rule, Probability = Math.Clamp((100 - h) / 100.0, 0, 1), TopReasons = [.. f.RuleReasons()] });
            }
            else
            {
                var top = model.Explain(f.Vector).Where(c => c.Contribution > 0).Select(c => f.Reason(c.Feature)).OfType<string>().Take(3).ToArray();
                rows.Add(new ChurnScore { OutletId = o.Id, AsOf = asOf, ComputedAtUtc = now, Method = Logistic, Probability = Math.Round(model.Predict(f.Vector), 4), TopReasons = top });
            }
        }
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        await db.ChurnScores.Where(c => c.AsOf == asOf).ExecuteDeleteAsync(ct);
        db.ChurnScores.AddRange(rows);
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        foreach (var r in rows) db.Entry(r).State = EntityState.Detached;
        log.LogInformation("Điểm sắp thôi mua {AsOf}: {Count} điểm, {Cases} ca học, cách tính {Method}", asOf, rows.Count, cases, method);
        return rows.Count;
    }

    private static DateOnly MonthEnd(DateOnly d) => new DateOnly(d.Year, d.Month, 1).AddMonths(1).AddDays(-1);

    /// <summary>Số điểm đang hoạt động khác trong 500 m (câu hỏi mở 6 của M7b). Lọc nhanh theo ô vĩ độ trước khi tính khoảng cách.</summary>
    private static Dictionary<int, int> Nearby(List<(int Id, double Lat, double Lng)> pts)
    {
        var result = new Dictionary<int, int>();
        var sorted = pts.OrderBy(p => p.Lat).ToList();
        const double dLat = 0.0046; // ≈ 500 m
        for (var i = 0; i < sorted.Count; i++)
        {
            var n = 0;
            for (var j = i - 1; j >= 0 && sorted[i].Lat - sorted[j].Lat <= dLat; j--) if (Geo.DistanceMeters(sorted[i].Lat, sorted[i].Lng, sorted[j].Lat, sorted[j].Lng) <= 500) n++;
            for (var j = i + 1; j < sorted.Count && sorted[j].Lat - sorted[i].Lat <= dLat; j++) if (Geo.DistanceMeters(sorted[i].Lat, sorted[i].Lng, sorted[j].Lat, sorted[j].Lng) <= 500) n++;
            result[sorted[i].Id] = n;
        }
        return result;
    }

    /// <summary>Lần tính gần nhất: các điểm khả năng thôi mua cao nhất trong phạm vi người xem (BR-53).</summary>
    public async Task<ChurnView> GetAsync(UserScope s, int top = 10, CancellationToken ct = default)
    {
        var asOf = await db.ChurnScores.AsNoTracking().MaxAsync(c => (DateOnly?)c.AsOf, ct);
        if (asOf is null) return new(null, null, 0, []);
        var q = from c in db.ChurnScores.AsNoTracking()
                where c.AsOf == asOf
                join o in scope.Outlets(s) on c.OutletId equals o.Id
                select new { c, o.Name, Rep = o.AssignedRep != null ? o.AssignedRep.FullName : null };
        var scored = await q.CountAsync(ct);
        var rows = await q.OrderByDescending(x => x.c.Probability).Take(top).ToListAsync(ct);
        return new(asOf, rows.FirstOrDefault()?.c.Method, scored, rows.Select(x => new ChurnRow(x.c.OutletId, x.Name, x.Rep, x.c.Probability, x.c.TopReasons)).ToList());
    }
}
