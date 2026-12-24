using FieldSalesDms.Web.Data;
using FieldSalesDms.Web.Domain;
using Microsoft.EntityFrameworkCore;

namespace FieldSalesDms.Web.Services.Insights;

public sealed record AdoptionPoint(int Day, double Coverage);

/// <summary>
/// Sản phẩm mới có "sống" không (market-intelligence §2.6). Độ phủ = % điểm đang hoạt động đã lấy thử (BR-85); mua lại = % điểm đã thử mà lấy lần 2 (ngày khác).
/// <see cref="Insufficient"/> khi dưới <c>PreferenceMinOutlets</c> điểm đã thử (BR-196): không hiện đánh giá. Nhận xét chỉ mô tả, không đề xuất khuyến mại (BR-169).
/// </summary>
public sealed record AdoptionView(int ProductId, string ProductName, DateOnly Launch, int DaysSinceLaunch, int ActiveOutlets, int Tried, int Repeated,
    double Coverage, double RepurchaseRate, double QtyPerOutlet, double? Coverage90, string? Verdict, bool Insufficient, IReadOnlyList<AdoptionPoint> Curve);

public sealed class AdoptionService(AppDbContext db, ScopeService scope, ChainFacts chain, SettingService settings, IClock clock, ReadCache cache)
{
    public const string TriedThenLeft = "Khách thử rồi bỏ", GoodNeedsReach = "Sản phẩm tốt, cần phủ rộng hơn";
    public const int JudgeAfterDays = 45;
    public const double LowRepurchase = 0.30, LowCoverage = 0.20, HighRepurchase = 0.50;

    /// <summary>Theo dõi sản phẩm <paramref name="productId"/> tới hôm nay, trong phạm vi người xem (BR-53); null khi sản phẩm chưa có ngày ra mắt hoặc chưa ra mắt.</summary>
    public Task<AdoptionView?> GetAsync(UserScope s, int productId, DateOnly? asOf = null, CancellationToken ct = default)
    {
        var today = asOf ?? clock.BusinessDate(clock.UtcNow);
        return cache.GetAsync(s, $"adoption|{productId}|{today:yyyyMMdd}", () => LoadAsync(s, productId, today, ct));
    }

    private async Task<AdoptionView?> LoadAsync(UserScope s, int productId, DateOnly today, CancellationToken ct)
    {
        var p = await db.Products.AsNoTracking().FirstOrDefaultAsync(x => x.Id == productId, ct);
        if (p?.LaunchDate is not { } launch || launch > today) return null;
        // Cùng mẫu số với độ phủ BR-85: điểm chưa đóng cửa, chưa lưu trữ
        var open = scope.Outlets(s).Where(o => o.LifecycleStage != LifecycleStage.Closed && o.LifecycleStage != LifecycleStage.Archived).Select(o => o.Id);
        var sales = await chain.Sales(s).Where(f => f.Date >= launch && f.Date <= today && f.ProductId == productId && open.Contains(f.OutletId))
            .Select(f => new { f.OutletId, f.Date, f.Qty }).ToListAsync(ct);
        var active = await open.CountAsync(ct);
        var min = await settings.GetIntAsync("PreferenceMinOutlets", 20);
        var byOutlet = sales.GroupBy(x => x.OutletId).Select(g => (Days: g.Select(x => x.Date).Distinct().Order().ToList(), Qty: g.Sum(x => x.Qty))).ToList();
        return Evaluate(p.Id, p.Name, launch, today, active, byOutlet.Select(x => (x.Days, x.Qty)).ToList(), min);
    }

    /// <summary>Phần tính thuần: mỗi điểm đã thử là (các ngày mua, tổng số bao).</summary>
    public static AdoptionView Evaluate(int productId, string name, DateOnly launch, DateOnly today, int activeOutlets, IReadOnlyList<(List<DateOnly> Days, int Qty)> outlets, int minOutlets)
    {
        var days = today.DayNumber - launch.DayNumber;
        var tried = outlets.Count;
        var repeated = outlets.Count(o => o.Days.Count >= 2);
        var denom = Math.Max(activeOutlets, tried);
        var coverage = denom == 0 ? 0 : (double)tried / denom;
        var repurchase = tried == 0 ? 0 : (double)repeated / tried;
        var firsts = outlets.Select(o => o.Days[0].DayNumber - launch.DayNumber).Order().ToList();
        var curve = new List<AdoptionPoint>();
        for (int d = 0, i = 0; d <= days; d++)
        {
            while (i < firsts.Count && firsts[i] <= d) i++;
            curve.Add(new(d, denom == 0 ? 0 : (double)i / denom));
        }
        var insufficient = tried < minOutlets;
        string? verdict = null;
        if (!insufficient && days >= JudgeAfterDays && repurchase < LowRepurchase) verdict = TriedThenLeft;
        else if (!insufficient && coverage < LowCoverage && repurchase >= HighRepurchase) verdict = GoodNeedsReach;
        double? c90 = insufficient || curve.Count < 14 ? null : days >= 90 ? curve[90].Coverage : Math.Round(Logistic.Predict(Logistic.Fit(curve), 90), 3);
        return new(productId, name, launch, days, activeOutlets, tried, repeated, Math.Round(coverage, 3), Math.Round(repurchase, 3),
            tried == 0 ? 0 : Math.Round((double)outlets.Sum(o => o.Qty) / tried, 1), c90, verdict, insufficient, curve);
    }

    /// <summary>Đường cong chữ S <c>K / (1 + e^{−r(t − t0)})</c> khớp bằng tìm lưới r ∈ [0,01; 0,3], t0 ∈ [0; 120], K ∈ [phủ hiện tại, 1] tính thẳng.</summary>
    public static class Logistic
    {
        public static double Predict((double K, double R, double T0) m, double t) => m.K / (1 + Math.Exp(-m.R * (t - m.T0)));

        public static (double K, double R, double T0) Fit(IReadOnlyList<AdoptionPoint> pts)
        {
            var min = Math.Clamp(pts[^1].Coverage, 0.01, 1);
            (double K, double R, double T0) best = (min, 0.1, 0);
            var bestSse = double.MaxValue;
            for (var r = 0.01; r <= 0.3001; r += 0.01)
                for (var t0 = 0.0; t0 <= 120; t0 += 2)
                {
                    // Cố định r, t0 thì K tốt nhất tính thẳng được (bình phương nhỏ nhất), không phải dò
                    double gg = 0, gc = 0, cc = 0;
                    foreach (var p in pts) { var g = Predict((1, r, t0), p.Day); gg += g * g; gc += g * p.Coverage; cc += p.Coverage * p.Coverage; }
                    var k = Math.Clamp(gc / gg, min, 1);
                    var sse = cc - 2 * k * gc + k * k * gg;
                    if (sse < bestSse) (bestSse, best) = (sse, (k, r, t0));
                }
            return best;
        }
    }
}
