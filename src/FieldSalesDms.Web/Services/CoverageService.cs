using FieldSalesDms.Web.Data;
using FieldSalesDms.Web.Domain;
using Microsoft.EntityFrameworkCore;

namespace FieldSalesDms.Web.Services;

public enum CoverageGroup { Total, Branch, Rep }

public sealed record CoverageRow(string Key, string Label, int Bought, int ActiveOutlets, decimal Percent);

/// <summary>Total: trong phạm vi người xem; Department: toàn phòng, để so (BR-85 bỏ mức phủ mong muốn, so với trung bình toàn phòng).</summary>
public sealed record CoverageResult(int ProductId, string ProductName, DateOnly LaunchDate, int? DaysLeftAsNew, CoverageRow Total, CoverageRow Department,
    int PacksSinceLaunch, int RepeatOutlets, IReadOnlyList<CoverageRow> Rows);

public sealed record FeedbackShare(ProductFeedback Kind, int Count, decimal Percent);

public sealed record OutletBrief(int Id, string Code, string Name, string? Commune, string? RepName, LifecycleStage Stage, decimal Revenue90d);

public sealed record NewProductChoice(int Id, string Name, DateOnly LaunchDate);

/// <summary>
/// Độ phủ sản phẩm mới (BR-85): số điểm đã mua ít nhất một lần từ ngày ra mắt / số điểm bán còn hoạt động.
/// Mẫu số = điểm trong phạm vi, chưa gộp, không Đóng cửa, không Lưu trữ (câu hỏi mở 7, BR-138). Tử số = trong mẫu số, có dòng hàng sản phẩm đó
/// trong phiếu có bán, đã vào sổ, chưa hủy, ngày nghiệp vụ từ ngày ra mắt đến asOf. M6 K03 dùng ForRepAsync, M7 dùng ForProductAsync.
/// </summary>
public class CoverageService(AppDbContext db, ScopeService scope, SettingService settings, IClock clock)
{
    public const string Unassigned = "Chưa phân công";

    /// <summary>Phần trăm làm tròn một chữ số; không có điểm nào thì 0.</summary>
    public static decimal Percent(int bought, int active) => active == 0 ? 0 : Math.Round(100m * bought / active, 1, MidpointRounding.AwayFromZero);

    private IQueryable<Outlet> Denominator(UserScope s) =>
        scope.Outlets(s).Where(o => o.LifecycleStage != LifecycleStage.Closed && o.LifecycleStage != LifecycleStage.Archived);

    private IQueryable<VisitLine> SoldLines(int productId, DateOnly launch, DateOnly asOf) => db.VisitLines.Where(l => l.ProductId == productId
        && l.Visit.Result == VisitResult.Sold && l.Visit.Status == VisitStatus.Saved && !l.Visit.IsCancelled
        && l.Visit.BusinessDate >= launch && l.Visit.BusinessDate <= asOf);

    private sealed record Point(int Id, Guid? RepId, string? RepName, int? BranchId, bool Bought);

    private async Task<List<Point>> PointsAsync(UserScope s, int productId, DateOnly launch, DateOnly asOf)
    {
        var sold = SoldLines(productId, launch, asOf);
        return await Denominator(s).AsNoTracking()
            .Select(o => new Point(o.Id, o.AssignedRepId, o.AssignedRep != null ? o.AssignedRep.FullName : null, o.AssignedRep != null ? o.AssignedRep.BranchId : null,
                sold.Any(l => l.Visit.OutletId == o.Id)))
            .ToListAsync();
    }

    private static CoverageRow Row(string key, string label, IReadOnlyCollection<Point> pts)
    {
        var bought = pts.Count(p => p.Bought);
        return new(key, label, bought, pts.Count, Percent(bought, pts.Count));
    }

    public async Task<CoverageResult?> ForProductAsync(UserScope s, int productId, CoverageGroup by, DateOnly? asOf = null)
    {
        var p = await db.Products.AsNoTracking().FirstOrDefaultAsync(x => x.Id == productId);
        if (p?.LaunchDate is not { } launch) return null;
        var day = asOf ?? clock.BusinessDate(clock.UtcNow);
        var days = await settings.GetIntAsync("NewProductDays", 90);

        var pts = await PointsAsync(s, productId, launch, day);
        var total = Row("", "Tổng", pts);
        var department = s.AllBranches ? total : Row("", "Toàn phòng", await PointsAsync(UserScope.System, productId, launch, day));

        var rows = new List<CoverageRow>();
        if (by == CoverageGroup.Branch)
        {
            var names = await db.Branches.AsNoTracking().ToDictionaryAsync(b => b.Id, b => b.Name);
            rows.AddRange(pts.GroupBy(x => x.BranchId)
                .Select(g => Row(g.Key?.ToString() ?? "", g.Key is { } b ? names.GetValueOrDefault(b, "") : Unassigned, g.ToList())));
        }
        else if (by == CoverageGroup.Rep)
            rows.AddRange(pts.GroupBy(x => (x.RepId, x.RepName)).Select(g => Row(g.Key.RepId?.ToString() ?? "", g.Key.RepName ?? Unassigned, g.ToList())));
        rows = rows.OrderBy(r => r.Label == Unassigned).ThenByDescending(r => r.Percent).ThenBy(r => r.Label).ToList();

        var ids = pts.Where(x => x.Bought).Select(x => x.Id).ToList();
        var lines = SoldLines(productId, launch, day).Where(l => ids.Contains(l.Visit.OutletId));
        var packs = await lines.SumAsync(l => (int?)l.Quantity) ?? 0;
        var repeat = await lines.Select(l => new { l.Visit.OutletId, l.Visit.BusinessDate }).Distinct().GroupBy(x => x.OutletId).Where(g => g.Count() >= 2).CountAsync();

        return new(p.Id, p.Name, launch, ProductRules.DaysLeftAsNew(p, day, days), total, department, packs, repeat, rows);
    }

    /// <summary>Độ phủ trong các điểm chuyên viên phụ trách (K03 của M6). Gọi với UserScope.System từ job.</summary>
    public async Task<CoverageRow> ForRepAsync(UserScope s, int productId, Guid repId, DateOnly asOf)
    {
        var launch = await db.Products.Where(x => x.Id == productId).Select(x => x.LaunchDate).SingleOrDefaultAsync() ?? DateOnly.MinValue;
        var pts = (await PointsAsync(s, productId, launch, asOf)).Where(x => x.RepId == repId).ToList();
        return Row(repId.ToString(), pts.FirstOrDefault()?.RepName ?? "", pts);
    }

    /// <summary>Phản hồi thị trường về sản phẩm (BR-86) từ ngày ra mắt, trong phạm vi người xem: số lần và phần trăm theo 4 loại.</summary>
    public async Task<IReadOnlyList<FeedbackShare>> FeedbackAsync(UserScope s, int productId)
    {
        var launch = await db.Products.Where(x => x.Id == productId).Select(x => x.LaunchDate).SingleOrDefaultAsync() ?? DateOnly.MinValue;
        var visits = scope.ByRep(s, db.Visits).Where(v => !v.IsCancelled && v.Status == VisitStatus.Saved && v.BusinessDate >= launch);
        var counts = await db.VisitFeedback.Where(f => f.ProductId == productId && visits.Any(v => v.Id == f.VisitId))
            .GroupBy(f => f.Feedback).Select(g => new { g.Key, N = g.Count() }).ToDictionaryAsync(x => x.Key, x => x.N);
        var total = counts.Values.Sum();
        return Enum.GetValues<ProductFeedback>().Select(k => new FeedbackShare(k, counts.GetValueOrDefault(k), Percent(counts.GetValueOrDefault(k), total))).ToList();
    }

    /// <summary>Điểm còn hoạt động chưa mua sản phẩm, doanh thu 90 ngày cao trước, 25 điểm một trang. branchId: phân hiệu của chuyên viên phụ trách.</summary>
    /// <param name="chance">Khả năng lấy của từng điểm (BR-223): có thì điểm khả năng cao đứng trước, không thì xếp theo doanh thu.</param>
    public async Task<PagedList<OutletBrief>> NotYetBoughtAsync(UserScope s, int productId, int? branchId, int page, IReadOnlyDictionary<int, double>? chance = null)
    {
        var launch = await db.Products.Where(x => x.Id == productId).Select(x => x.LaunchDate).SingleOrDefaultAsync() ?? DateOnly.MinValue;
        var sold = SoldLines(productId, launch, clock.BusinessDate(clock.UtcNow));
        var q = Denominator(s).AsNoTracking().Where(o => !sold.Any(l => l.Visit.OutletId == o.Id));
        if (branchId is { } b) q = q.Where(o => o.AssignedRep != null && o.AssignedRep.BranchId == b);
        var ordered = q.OrderByDescending(o => o.Revenue90d).ThenBy(o => o.Name);
        if (chance is null) return await Brief(ordered).ToPagedAsync(page);

        var ids = (await ordered.Select(o => o.Id).ToListAsync()).OrderByDescending(x => chance.GetValueOrDefault(x)).ToList();
        const int size = 25;
        page = Math.Clamp(page, 1, Math.Max(1, (ids.Count + size - 1) / size));
        var take = ids.Skip((page - 1) * size).Take(size).ToList();
        return new((await Brief(q.Where(o => take.Contains(o.Id))).ToListAsync()).OrderBy(o => take.IndexOf(o.Id)).ToList(), ids.Count, page, size);
    }

    private static IQueryable<OutletBrief> Brief(IQueryable<Outlet> q) =>
        q.Select(o => new OutletBrief(o.Id, o.Code, o.Name, o.Commune.Name, o.AssignedRep != null ? o.AssignedRep.FullName : null, o.LifecycleStage, o.Revenue90d));

    /// <summary>Sản phẩm đang MỚI, ra mắt gần nhất trước (chọn trên A18).</summary>
    public async Task<IReadOnlyList<NewProductChoice>> NewProductsAsync(DateOnly today)
    {
        var days = await settings.GetIntAsync("NewProductDays", 90);
        var from = today.AddDays(-days + 1);
        var list = await db.Products.AsNoTracking().Where(p => p.LaunchDate != null && p.LaunchDate >= from && p.LaunchDate <= today && p.Status != ProductStatus.Discontinued)
            .ToListAsync();
        return list.Where(p => ProductRules.IsNew(p, today, days)).OrderByDescending(p => p.LaunchDate).ThenBy(p => p.Name)
            .Select(p => new NewProductChoice(p.Id, p.Name, p.LaunchDate!.Value)).ToList();
    }
}
