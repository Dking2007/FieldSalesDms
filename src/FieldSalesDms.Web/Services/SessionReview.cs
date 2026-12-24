using System.Text.Json;
using FieldSalesDms.Web.Domain;
using Microsoft.EntityFrameworkCore;

namespace FieldSalesDms.Web.Services;

/// <summary>Kết quả một hướng xử lý lúc đóng phiên.</summary>
public sealed record DirectiveResult(int Order, string Text, string Owner, string Metric, decimal? Target, decimal? Actual, bool? Achieved);

/// <summary>
/// Tổng kết phiên (BR-177), chụp lúc chốt sổ và lưu vào MonthSession.ReviewJson: số bán cả phòng (cùng nguồn với báo cáo) so cùng kỳ năm trước và tháng trước,
/// điểm có đơn, chuyên viên có phiếu, tồn chuyển sang tháng sau, từng hướng xử lý đạt hay không. Chứng từ đổi sau đó không làm đổi bản chụp.
/// </summary>
public sealed record SessionReview(int Quantity, decimal Revenue, int? QuantityLastYear, int QuantityPrevMonth, decimal? PctVsLastYear, decimal? PctVsPrevMonth,
    int OutletsWithOrder, int ActiveReps, int CarriedOverQty, IReadOnlyList<DirectiveResult> Directives, DateTime GeneratedAtUtc)
{
    public int AchievedCount => Directives.Count(d => d.Achieved == true);
}

public partial class MonthSessionService
{
    private static readonly JsonSerializerOptions ReviewJson = new(JsonSerializerDefaults.Web);

    public static SessionReview? ReadReview(MonthSession s) =>
        string.IsNullOrEmpty(s.ReviewJson) ? null : JsonSerializer.Deserialize<SessionReview>(s.ReviewJson, ReviewJson);

    private static decimal? Pct(int now, int? before) => before is > 0 and var b ? Math.Round(100m * (now - b) / b, 2, MidpointRounding.AwayFromZero) : null;

    /// <summary>Dựng Tổng kết phiên; gọi sau khi đã tính tồn đầu phiên tháng sau (tồn chuyển sang).</summary>
    private async Task<string> BuildReviewJsonAsync(MonthSession session, CancellationToken ct)
    {
        var (first, last) = (session.FirstDay, session.LastDay);
        var totals = await reports.TotalsAsync(UserScope.System, first, last);
        var lastYear = (await reports.TotalsAsync(UserScope.System, first.AddYears(-1), last.AddYears(-1))).Quantity;
        var prevFirst = first.AddMonths(-1);
        var prev = (await reports.TotalsAsync(UserScope.System, prevFirst, first.AddDays(-1))).Quantity;
        var reps = await SalesQuery.ValidVisits(db.Visits).Where(v => v.BusinessDate >= first && v.BusinessDate <= last).Select(v => v.RepId).Distinct().CountAsync(ct);
        var (ny, nm) = Next(session.Year, session.Month);
        var carried = await db.SessionOpeningStocks.Where(o => o.Qty > 0 && db.MonthSessions.Any(s => s.Id == o.SessionId && s.Year == ny && s.Month == nm))
            .SumAsync(o => (int?)o.Qty, ct) ?? 0;
        var branchIds = session.Directives.Where(d => d.OwnerBranchId != null).Select(d => d.OwnerBranchId!.Value).ToList();
        var branches = await db.Branches.AsNoTracking().Where(b => branchIds.Contains(b.Id)).ToDictionaryAsync(b => b.Id, b => b.Name, ct);
        var productNames = await ProductNamesAsync(session.Directives, ct);
        var directives = session.Directives.OrderBy(d => d.Order).Select(d => new DirectiveResult(d.Order, d.Text,
            OwnerLabel(d.OwnerRole, d.OwnerBranchId is { } b ? branches.GetValueOrDefault(b) : null),
            DirectiveMetrics.Label(d.Metric, DirectiveMetrics.Parse(d.Metric)?.ProductId is { } pid ? productNames.GetValueOrDefault(pid) : null),
            d.TargetValue, d.ActualValue, DirectiveMetrics.IsAchieved(d))).ToList();
        var review = new SessionReview(totals.Quantity, totals.Revenue, lastYear > 0 ? lastYear : null, prev, Pct(totals.Quantity, lastYear > 0 ? lastYear : null),
            Pct(totals.Quantity, prev), totals.OutletsWithOrder, reps, carried, directives, clock.UtcNow);
        return JsonSerializer.Serialize(review, ReviewJson);
    }

    /// <summary>Tên sản phẩm của các cách đo độ phủ sản phẩm mới.</summary>
    public async Task<Dictionary<int, string>> ProductNamesAsync(IEnumerable<SessionDirective> directives, CancellationToken ct = default)
    {
        var ids = directives.Select(d => DirectiveMetrics.Parse(d.Metric)?.ProductId).Where(x => x is not null).Select(x => x!.Value).Distinct().ToList();
        return ids.Count == 0 ? [] : await db.Products.AsNoTracking().Where(p => ids.Contains(p.Id)).ToDictionaryAsync(p => p.Id, p => p.Name, ct);
    }
}
