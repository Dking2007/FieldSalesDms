using FieldSalesDms.Web.Data;
using Microsoft.EntityFrameworkCore;

namespace FieldSalesDms.Web.Services.Insights;

/// <summary>Cặp sản phẩm hay được cùng một điểm lấy (market-intelligence §2.5). <see cref="Both"/> là số điểm lấy cả hai trong 90 ngày.</summary>
public sealed record AffinityPair(int ProductA, string NameA, int ProductB, string NameB, int Both, int OutletsA, int OutletsB, int Outlets, double Lift);

public sealed class AffinityService(AppDbContext db, ChainFacts chain, SettingService settings, IClock clock, ReadCache cache)
{
    public const double MinLift = 1.3;
    public const int WindowDays = 90;

    /// <summary>Lift = P(A∩B) / (P(A)·P(B)) trên tập điểm có lấy hàng trong 90 ngày, trong phạm vi người xem; giữ cặp lift &gt; 1,3 và ≥ <c>PreferenceMinOutlets</c> điểm lấy cả hai.</summary>
    public Task<IReadOnlyList<AffinityPair>> GetPairsAsync(UserScope s, DateOnly? asOf = null, CancellationToken ct = default)
    {
        var today = asOf ?? clock.BusinessDate(clock.UtcNow);
        return cache.GetAsync(s, $"pairs|{today:yyyyMMdd}", () => LoadAsync(s, today, ct));
    }

    private async Task<IReadOnlyList<AffinityPair>> LoadAsync(UserScope s, DateOnly today, CancellationToken ct)
    {
        var rows = await chain.Sales(s).Where(f => f.Date > today.AddDays(-WindowDays) && f.Date <= today && f.Qty > 0)
            .Select(f => new { f.OutletId, f.ProductId }).Distinct().ToListAsync(ct);
        var names = await db.Products.AsNoTracking().ToDictionaryAsync(p => p.Id, p => p.Name, ct);
        var min = await settings.GetIntAsync("PreferenceMinOutlets", 20);
        return Pairs(rows.GroupBy(r => r.OutletId).Select(g => (IReadOnlySet<int>)g.Select(r => r.ProductId).ToHashSet()).ToList(), min)
            .Select(p => p with { NameA = names.GetValueOrDefault(p.ProductA, ""), NameB = names.GetValueOrDefault(p.ProductB, "") }).ToList();
    }

    /// <summary>Phần tính thuần: mỗi phần tử là tập sản phẩm của một điểm.</summary>
    public static IReadOnlyList<AffinityPair> Pairs(IReadOnlyList<IReadOnlySet<int>> baskets, int minSupport)
    {
        var n = baskets.Count;
        var single = baskets.SelectMany(b => b).GroupBy(x => x).ToDictionary(g => g.Key, g => g.Count());
        var pairs = new Dictionary<(int, int), int>();
        foreach (var b in baskets)
        {
            var items = b.Order().ToList();
            for (var i = 0; i < items.Count; i++)
                for (var j = i + 1; j < items.Count; j++) pairs[(items[i], items[j])] = pairs.GetValueOrDefault((items[i], items[j])) + 1;
        }
        return pairs.Select(kv =>
            {
                var (a, b) = kv.Key;
                var lift = (double)kv.Value * n / ((double)single[a] * single[b]);
                return new AffinityPair(a, "", b, "", kv.Value, single[a], single[b], n, Math.Round(lift, 2));
            })
            .Where(p => p.Lift > MinLift && p.Both >= minSupport).OrderByDescending(p => p.Lift).ToList();
    }
}
