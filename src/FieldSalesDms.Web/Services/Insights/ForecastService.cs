using FieldSalesDms.Web.Data;
using FieldSalesDms.Web.Domain;
using Microsoft.EntityFrameworkCore;

namespace FieldSalesDms.Web.Services.Insights;

/// <summary>Sai số đo được của một phạm vi: trung bình 8 tuần gần nhất (BR-168); dưới 4 tuần đo thì chưa đủ (BR-183).</summary>
public sealed record ForecastAccuracyView(double? Mape8w, int MeasuredWeeks)
{
    public const int MinWeeks = 4;
    public const double UnreliableAbove = 30;
    public bool HasEnoughData => MeasuredWeeks >= MinWeeks && Mape8w is not null;
    public bool IsUnreliable => HasEnoughData && Mape8w > UnreliableAbove;
}

/// <summary>
/// Dự báo 8 tuần theo chuyên viên × sản phẩm và tự kiểm sai số (market-intelligence §2.2, BR-168). Số thật đọc từ <see cref="SalesCube"/>;
/// sổ cũ (BR-152a) chỉ bù mùa vụ khi số thật chưa đủ 52 tuần. Chuyên viên là đơn vị vì mỗi khu vực có đúng một người phụ trách chính (BR-179)
/// và mọi màn số liệu khác đều gom theo chuyên viên → phân hiệu (BR-222).
/// </summary>
public sealed class ForecastService(AppDbContext db, IClock clock, ILogger<ForecastService> log)
{
    public const int Horizon = 8, HistoryWeeks = 208, MinHistoryWeeks = 4, ActiveWeeks = 26;

    public static string AllKey => "all";
    public static string BranchKey(int? branchId) => "b" + (branchId ?? 0);
    public static string RepKey(Guid repId) => "r" + repId.ToString("N");
    public static string ScopeKey(string area, int? productId) => productId is { } p ? $"{area}|p{p}" : area;

    /// <summary>
    /// Dự báo của lần chạy thứ Hai <paramref name="runDate"/>: lịch sử là các tuần đã hết trước ngày chạy; mỗi chuyên viên × sản phẩm có bán trong 26 tuần qua
    /// và đủ 4 tuần số (BR-183) được 8 tuần dự báo. Xóa rồi ghi lại các dòng của ngày chạy trong một giao dịch (idempotent). Trả số dòng đã ghi.
    /// </summary>
    public async Task<int> RunAsync(DateOnly runDate, CancellationToken ct = default)
    {
        runDate = WeekMath.WeekStartOf(runDate);
        var from = runDate.AddDays(-7 * HistoryWeeks);
        var daily = await db.SalesCubes.AsNoTracking().Where(c => !c.IsLegacy && c.Date >= from && c.Date < runDate)
            .GroupBy(c => new { c.RepId, c.ProductId, c.Date }).Select(g => new { g.Key.RepId, g.Key.ProductId, g.Key.Date, Qty = g.Sum(x => x.Quantity) }).ToListAsync(ct);
        var legacy = await db.SalesCubes.AsNoTracking().Where(c => c.IsLegacy && c.Date >= from && c.Date < runDate)
            .GroupBy(c => new { c.RepId, c.ProductId, c.Date }).Select(g => new { g.Key.RepId, g.Key.ProductId, g.Key.Date, Qty = g.Sum(x => x.Quantity) }).ToListAsync(ct);
        var legacyBy = legacy.GroupBy(x => (x.RepId, x.ProductId)).ToDictionary(g => g.Key, g => g.Select(x => (x.Date, x.Qty)).ToList());
        var activeFrom = runDate.AddDays(-7 * ActiveWeeks);
        var now = clock.UtcNow;
        var rows = new List<Forecast>();
        foreach (var g in daily.GroupBy(x => (x.RepId, x.ProductId)))
        {
            if (!g.Any(x => x.Date >= activeFrom && x.Qty > 0)) continue;
            var weeks = Weekly(g.Select(x => (x.Date, x.Qty)), runDate);
            if (weeks.Count < 52 && legacyBy.TryGetValue(g.Key, out var lm)) weeks = PrependLegacy(weeks, lm);
            if (weeks.Count < MinHistoryWeeks) continue;
            var r = ForecastModels.Auto(weeks, Horizon);
            rows.AddRange(r.Points.Select((p, i) => new Forecast
            {
                RunDate = runDate, RepId = g.Key.RepId, ProductId = g.Key.ProductId, WeekStart = runDate.AddDays(7 * i), Horizon = i + 1,
                Predicted = Math.Round(p.Predicted, 2), Low80 = Math.Round(p.Low80, 2), High80 = Math.Round(p.High80, 2), Model = r.Model, CreatedAtUtc = now,
            }));
        }
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        await db.Forecasts.Where(f => f.RunDate == runDate).ExecuteDeleteAsync(ct);
        db.Forecasts.AddRange(rows);
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        foreach (var r in rows) db.Entry(r).State = EntityState.Detached;
        log.LogInformation("Dự báo {RunDate}: {Count} dòng", runDate, rows.Count);
        return rows.Count;
    }

    /// <summary>
    /// Chuỗi tuần (thứ Hai) từ tuần đầu có bán tới hết tuần trước tuần chứa <paramref name="before"/>, tuần không bán là 0. Dùng chung cho dự báo và màn Thị trường.
    /// </summary>
    public static List<WeekValue> Weekly(IEnumerable<(DateOnly Date, int Qty)> daily, DateOnly before)
    {
        var byWeek = new SortedDictionary<DateOnly, double>();
        foreach (var (d, q) in daily) { var w = WeekMath.WeekStartOf(d); byWeek[w] = byWeek.GetValueOrDefault(w) + q; }
        var first = byWeek.FirstOrDefault(x => x.Value > 0).Key;
        var list = new List<WeekValue>();
        if (first == default) return list;
        for (var w = first; w < WeekMath.WeekStartOf(before); w = w.AddDays(7)) list.Add(new(w, byWeek.GetValueOrDefault(w)));
        return list;
    }

    /// <summary>Thêm các tuần sổ cũ trước tuần thật đầu tiên: số tháng chia đều cho ngày làm việc của tháng (BR-152a, chỉ làm nền mùa vụ).</summary>
    public static List<WeekValue> PrependLegacy(List<WeekValue> real, IEnumerable<(DateOnly Month, int Qty)> months)
    {
        var firstReal = real.Count > 0 ? real[0].WeekStart : DateOnly.MaxValue;
        var byWeek = new SortedDictionary<DateOnly, double>();
        foreach (var (m, q) in months)
        {
            var days = WorkCalendar.Days(m, m.AddMonths(1).AddDays(-1)).ToList();
            foreach (var d in days) { var w = WeekMath.WeekStartOf(d); byWeek[w] = byWeek.GetValueOrDefault(w) + (double)q / days.Count; }
        }
        var before = byWeek.Where(x => x.Key < firstReal).ToList();
        if (before.Count == 0) return real;
        var list = new List<WeekValue>();
        var stop = real.Count > 0 ? firstReal : before[^1].Key.AddDays(7);
        for (var w = before[0].Key; w < stop; w = w.AddDays(7)) list.Add(new(w, byWeek.GetValueOrDefault(w)));
        list.AddRange(real);
        return list;
    }

    /// <summary>
    /// Đo sai số tuần <paramref name="weekStart"/> (Review Focus 2 của M7b): so số thật với dự báo làm từ thứ Hai tuần trước đó (lần chạy weekStart − 7),
    /// không so với lần chạy lại trong tuần. Từng phạm vi: |Σ thật − Σ dự báo| / Σ thật trên các cặp chuyên viên × sản phẩm có dự báo,
    /// bỏ cặp có số thật bằng 0. Xóa rồi ghi lại các dòng của tuần đó. Trả số phạm vi đã ghi.
    /// </summary>
    public async Task<int> MeasureAsync(DateOnly weekStart, CancellationToken ct = default)
    {
        weekStart = WeekMath.WeekStartOf(weekStart);
        var forecasts = await db.Forecasts.AsNoTracking().Where(f => f.RunDate == weekStart.AddDays(-7) && f.WeekStart == weekStart)
            .Select(f => new { f.RepId, f.ProductId, f.Predicted }).ToListAsync(ct);
        var end = weekStart.AddDays(7);
        var actual = (await db.SalesCubes.AsNoTracking().Where(c => !c.IsLegacy && c.Date >= weekStart && c.Date < end)
            .GroupBy(c => new { c.RepId, c.ProductId }).Select(g => new { g.Key.RepId, g.Key.ProductId, Qty = g.Sum(x => x.Quantity) }).ToListAsync(ct))
            .ToDictionary(x => (x.RepId, x.ProductId), x => x.Qty);
        var repIds = forecasts.Select(f => f.RepId).Distinct().ToList();
        var branches = await db.Users.AsNoTracking().Where(u => repIds.Contains(u.Id)).ToDictionaryAsync(u => u.Id, u => u.BranchId, ct);
        var pairs = forecasts.Select(f => (f.RepId, f.ProductId, Branch: branches.GetValueOrDefault(f.RepId), f.Predicted, Actual: actual.GetValueOrDefault((f.RepId, f.ProductId))))
            .Where(x => x.Actual > 0).ToList();

        var scopes = new Dictionary<string, (double F, double A, int N)>();
        void Add(string key, double f, double a) { var (sf, sa, n) = scopes.GetValueOrDefault(key); scopes[key] = (sf + f, sa + a, n + 1); }
        foreach (var x in pairs)
            foreach (var area in new[] { AllKey, BranchKey(x.Branch), RepKey(x.RepId) })
            {
                Add(area, x.Predicted, x.Actual);
                Add(ScopeKey(area, x.ProductId), x.Predicted, x.Actual);
            }
        var rows = scopes.Select(s => new ForecastAccuracy { WeekStart = weekStart, Scope = s.Key, Mape = Math.Round(100 * Math.Abs(s.Value.A - s.Value.F) / s.Value.A, 2), PointCount = s.Value.N }).ToList();
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        await db.ForecastAccuracies.Where(a => a.WeekStart == weekStart).ExecuteDeleteAsync(ct);
        db.ForecastAccuracies.AddRange(rows);
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        foreach (var r in rows) db.Entry(r).State = EntityState.Detached;
        return rows.Count;
    }

    /// <summary>Sai số trung bình 8 tuần đo gần nhất trước <paramref name="beforeWeek"/> của một phạm vi.</summary>
    public async Task<ForecastAccuracyView> AccuracyAsync(string scopeKey, DateOnly beforeWeek, CancellationToken ct = default)
    {
        var last = await db.ForecastAccuracies.AsNoTracking().Where(a => a.Scope == scopeKey && a.WeekStart < beforeWeek)
            .OrderByDescending(a => a.WeekStart).Take(8).Select(a => a.Mape).ToListAsync(ct);
        return new(last.Count == 0 ? null : Math.Round(last.Average(), 1), last.Count);
    }

    /// <summary>Lần chạy gần nhất còn hiệu lực (trong 7 ngày trước <paramref name="today"/>); null khi chưa có.</summary>
    public async Task<DateOnly?> LatestRunAsync(DateOnly today, CancellationToken ct = default)
    {
        var from = today.AddDays(-7);
        return await db.Forecasts.AsNoTracking().Where(f => f.RunDate <= today && f.RunDate > from).MaxAsync(f => (DateOnly?)f.RunDate, ct);
    }
}
