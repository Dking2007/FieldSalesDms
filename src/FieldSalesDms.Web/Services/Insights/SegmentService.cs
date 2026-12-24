using FieldSalesDms.Web.Data;
using FieldSalesDms.Web.Domain;
using Microsoft.EntityFrameworkCore;

namespace FieldSalesDms.Web.Services.Insights;

public sealed record SegmentRow(int SegmentId, string Name, string Description, int Outlets, int MonthlyQty, double? CycleDays, decimal Share);

/// <summary>Bảng nhóm điểm bán của tháng tính gần nhất; <see cref="Year"/> null là chưa có lần tính nào (chưa đủ dữ liệu, BR-183).</summary>
public sealed record SegmentView(int? Year, int? Month, int Total, IReadOnlyList<SegmentRow> Rows);

/// <summary>
/// Phân nhóm điểm bán hằng tháng (market-intelligence §2.3, chạy trong InsightMonthlyJob ngày 1). Điểm đang mua = có bán trong 90 ngày tới hết tháng.
/// Dưới <see cref="MinOutlets"/> điểm thì không chia (BR-183). Chạy lại cùng tháng ra cùng kết quả (xóa rồi ghi lại).
/// </summary>
public sealed class SegmentService(AppDbContext db, ChainFacts chain, ScopeService scope, SettingService settings, IClock clock, ILogger<SegmentService> log)
{
    public const int MinOutlets = 30, WindowDays = 90;

    public async Task<int> RunMonthlyAsync(int year, int month, CancellationToken ct = default)
    {
        var segments = await EnsureSegmentsAsync(ct);
        var asOf = new DateOnly(year, month, 1).AddMonths(1).AddDays(-1);
        var features = await FeaturesAsync(asOf, ct);
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        await db.OutletSegments.Where(x => x.Year == year && x.Month == month).ExecuteDeleteAsync(ct);
        if (features.Count < MinOutlets)
        {
            await tx.CommitAsync(ct);
            log.LogInformation("Nhóm điểm bán {Month}/{Year}: {Count} điểm đang mua, chưa đủ để chia", month, year, features.Count);
            return 0;
        }
        var x = SegmentModel.Normalize(features.Select(SegmentModel.Raw).ToList());
        var previous = segments.All(s => s.Centroid.Length > 0) ? segments.Select(s => s.Centroid).ToArray() : null;
        var (labels, centroids) = SegmentModel.Run(x, previous);
        for (var i = 0; i < segments.Count; i++) segments[i].Centroid = centroids[i];
        db.OutletSegments.AddRange(features.Select((f, i) => new OutletSegment
        {
            OutletId = f.OutletId, Year = year, Month = month, SegmentId = segments[labels[i]].Id,
            MonthlyQty = (int)Math.Round(f.MonthlyQty), CycleDays = f.SaleDays >= 3 ? Math.Round(f.CycleDays, 1) : null,
        }));
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        db.ChangeTracker.Entries<OutletSegment>().ToList().ForEach(e => e.State = EntityState.Detached);
        return features.Count;
    }

    /// <summary>Năm nhóm theo thứ tự cố định; chưa có thì tạo.</summary>
    private async Task<List<Segment>> EnsureSegmentsAsync(CancellationToken ct)
    {
        var list = await db.Segments.OrderBy(s => s.SortOrder).ToListAsync(ct);
        for (var i = 0; i < SegmentModel.Groups.Length; i++)
        {
            var (name, desc) = SegmentModel.Groups[i];
            if (list.Any(s => s.Name == name)) continue;
            var s = new Segment { Name = name, Description = desc, SortOrder = i + 1 };
            db.Segments.Add(s);
            list.Add(s);
        }
        if (db.ChangeTracker.HasChanges()) await db.SaveChangesAsync(ct);
        return [.. list.OrderBy(s => s.SortOrder)];
    }

    /// <summary>Đặc trưng của mọi điểm đang mua (bán trong 90 ngày tới hết <paramref name="asOf"/>), điểm chưa đóng cửa, chưa gộp.</summary>
    public async Task<List<OutletFeatures>> FeaturesAsync(DateOnly asOf, CancellationToken ct = default)
    {
        var from = asOf.AddDays(-(WindowDays - 1));
        var newDays = await settings.GetIntAsync("NewProductDays", 90);
        var newProducts = (await db.Products.AsNoTracking().ToListAsync(ct)).Where(p => ProductRules.IsNew(p, asOf, newDays)).Select(p => p.Id).ToHashSet();
        var sales = await chain.Sales(UserScope.System).Where(f => f.Date >= from && f.Date <= asOf)
            .Select(f => new { f.OutletId, f.VisitId, f.ProductId, f.Date, f.Qty }).ToListAsync(ct);
        var visits = await SalesQuery.ValidVisits(db.Visits.AsNoTracking()).Where(v => v.BusinessDate >= from && v.BusinessDate <= asOf)
            .GroupBy(v => v.OutletId).Select(g => new { g.Key, All = g.Count(), Sold = g.Count(v => v.Result == VisitResult.Sold) }).ToDictionaryAsync(x => x.Key, ct);
        var ids = sales.Select(s => s.OutletId).Distinct().ToList();
        var outlets = await db.Outlets.AsNoTracking()
            .Where(o => ids.Contains(o.Id) && o.MergedIntoId == null && o.LifecycleStage != LifecycleStage.Closed && o.LifecycleStage != LifecycleStage.Archived)
            .Select(o => new { o.Id, o.Type, o.FirstSaleAtUtc }).ToListAsync(ct);
        var byOutlet = sales.GroupBy(s => s.OutletId).ToDictionary(g => g.Key);
        var list = new List<OutletFeatures>();
        foreach (var o in outlets.OrderBy(o => o.Id))
        {
            var rows = byOutlet[o.Id];
            var qty = rows.Sum(r => r.Qty);
            if (qty <= 0) continue;
            var days = rows.Select(r => r.Date).Distinct().Order().ToList();
            var cycle = days.Count >= 2 ? (double)(days[^1].DayNumber - days[0].DayNumber) / (days.Count - 1) : WindowDays;
            var perOrder = rows.GroupBy(r => r.VisitId).Select(g => (double)g.Sum(r => r.Qty)).ToList();
            var mean = perOrder.Average();
            var cv = perOrder.Count > 1 && mean > 0 ? Math.Sqrt(perOrder.Sum(v => (v - mean) * (v - mean)) / perOrder.Count) / mean : 0;
            var v = visits.GetValueOrDefault(o.Id);
            var first = o.FirstSaleAtUtc is { } f ? clock.BusinessDate(f) : days[0];
            list.Add(new OutletFeatures(o.Id, qty * 30.0 / WindowDays, cycle, cv, rows.Select(r => r.ProductId).Distinct().Count(),
                (double)rows.Where(r => newProducts.Contains(r.ProductId)).Sum(r => r.Qty) / qty, v is null || v.All == 0 ? 1 : (double)v.Sold / v.All,
                o.Type, first >= from, days.Count));
        }
        return list;
    }

    /// <summary>Bảng nhóm của tháng tính gần nhất, trong phạm vi người xem (BR-53).</summary>
    public async Task<SegmentView> GetAsync(UserScope s, CancellationToken ct = default)
    {
        var last = await db.OutletSegments.AsNoTracking().OrderByDescending(x => x.Year).ThenByDescending(x => x.Month).Select(x => new { x.Year, x.Month }).FirstOrDefaultAsync(ct);
        if (last is null) return new(null, null, 0, []);
        var outlets = scope.Outlets(s).Select(o => o.Id);
        var rows = await db.OutletSegments.AsNoTracking().Where(x => x.Year == last.Year && x.Month == last.Month && outlets.Contains(x.OutletId))
            .Select(x => new { x.SegmentId, x.MonthlyQty, x.CycleDays }).ToListAsync(ct);
        var segments = await db.Segments.AsNoTracking().OrderBy(x => x.SortOrder).ToListAsync(ct);
        var total = rows.Count;
        var list = segments.Select(seg =>
        {
            var mine = rows.Where(r => r.SegmentId == seg.Id).ToList();
            var cycles = mine.Where(r => r.CycleDays is not null).Select(r => r.CycleDays!.Value).Order().ToList();
            return new SegmentRow(seg.Id, seg.Name, seg.Description, mine.Count, mine.Count == 0 ? 0 : (int)Math.Round(mine.Average(r => r.MonthlyQty)),
                cycles.Count == 0 ? null : cycles[cycles.Count / 2], total == 0 ? 0 : Math.Round(100m * mine.Count / total, 1));
        }).OrderByDescending(r => r.Outlets).ToList();
        return new(last.Year, last.Month, total, list);
    }
}
