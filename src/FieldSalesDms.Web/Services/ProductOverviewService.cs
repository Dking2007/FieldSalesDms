using FieldSalesDms.Web.Data;
using FieldSalesDms.Web.Domain;
using Microsoft.EntityFrameworkCore;

namespace FieldSalesDms.Web.Services;

/// <summary>Một thẻ mặt hàng (A18). Index: thứ tự để lấy màu. Pct: so với đúng các ngày này năm trước, null khi năm trước chưa bán.</summary>
public sealed record ProductCard(int Id, string Name, int Index, decimal Price, int Qty, decimal SharePct, decimal? Pct, DateOnly? LaunchDate);

/// <summary>Chi tiết mặt hàng đang chọn. Buyers, RepeatPct tính trong 90 ngày gần nhất; Months là 12 tháng gần nhất, tháng cuối chưa hết.</summary>
public sealed record ProductFocus(ProductCard Card, string? SellingPoints, decimal Revenue, int Buyers, int Outlets, decimal? RepeatPct, int OnHand, decimal? DaysCover,
    IReadOnlyList<(DateOnly Month, int Qty)> Months, IReadOnlyList<(string Area, int Qty)> Areas);

public sealed record ProductOverview(DateOnly AsOf, IReadOnlyList<ProductCard> Cards, ProductFocus? Focus);

/// <summary>Sức bán từng mặt hàng (A18) trong phạm vi người xem: tháng này, so cùng kỳ, độ phủ, mua lại, hàng trên tay.</summary>
public class ProductOverviewService(AppDbContext db, ScopeService scope, ChainFacts chain, StockService stock, ReadCache cache)
{
    public const int MaxCards = 8, RepeatDays = 90;

    public Task<ProductOverview> GetAsync(UserScope s, int? productId, DateOnly today) => cache.GetAsync(s, $"product|{productId}|{today:yyyyMMdd}", () => LoadAsync(s, productId, today));

    private async Task<ProductOverview> LoadAsync(UserScope s, int? productId, DateOnly today)
    {
        var from = new DateOnly(today.Year, today.Month, 1);
        var sales = chain.Sales(s);
        async Task<Dictionary<int, int>> Between(DateOnly a, DateOnly b) =>
            await sales.Where(f => f.Date >= a && f.Date <= b).GroupBy(f => f.ProductId).Select(g => new { g.Key, Qty = g.Sum(x => x.Qty) }).ToDictionaryAsync(x => x.Key, x => x.Qty);
        var (now, before) = (await Between(from, today), await Between(from.AddYears(-1), today.AddYears(-1)));
        var total = now.Values.Sum();
        var products = await db.Products.AsNoTracking().Where(p => p.Status != ProductStatus.Discontinued || p.Id == productId).OrderBy(p => p.SortOrder).ThenBy(p => p.Name).ToListAsync();
        var all = products.Select((p, i) => new ProductCard(p.Id, p.Name, i, p.Price, now.GetValueOrDefault(p.Id), total == 0 ? 0 : Math.Round(100m * now.GetValueOrDefault(p.Id) / total, 1),
            DashboardService.Pct(now.GetValueOrDefault(p.Id), before.GetValueOrDefault(p.Id)), p.LaunchDate)).ToList();
        var cards = all.Where(c => c.Id == productId).Concat(all.Where(c => c.Id != productId).OrderByDescending(c => c.Qty)).Take(MaxCards).OrderBy(c => c.Index).ToList();
        if (all.FirstOrDefault(c => c.Id == productId) is not { } card) return new(today, cards, null);

        var mine = sales.Where(f => f.ProductId == card.Id);
        var revenue = await mine.Where(f => f.Date >= from && f.Date <= today).SumAsync(f => (decimal?)f.Amount) ?? 0;
        var since = today.AddDays(-RepeatDays + 1);
        var buyDays = await mine.Where(f => f.Date >= since && f.Date <= today).Select(f => new { f.OutletId, f.Date }).Distinct().GroupBy(x => x.OutletId).Select(g => g.Count()).ToListAsync();
        var outlets = await scope.Outlets(s).CountAsync(o => o.LifecycleStage != LifecycleStage.Closed && o.LifecycleStage != LifecycleStage.Archived);
        var flow = (await stock.GetFlowAsync(s, today, today)).Where(f => f.ProductId == card.Id).ToList();
        var (held, daily) = (flow.Sum(f => f.Current), flow.Sum(f => f.AvgDaily28));
        var firstMonth = from.AddMonths(-11);
        var months = (await mine.Where(f => f.Date >= firstMonth && f.Date <= today).GroupBy(f => new { f.Date.Year, f.Date.Month }).Select(g => new { g.Key.Year, g.Key.Month, Qty = g.Sum(x => x.Qty) }).ToListAsync())
            .ToDictionary(x => new DateOnly(x.Year, x.Month, 1), x => x.Qty);
        var byCommune = await mine.Where(f => f.Date >= from && f.Date <= today).GroupBy(f => f.CommuneId).Select(g => new { g.Key, Qty = g.Sum(x => x.Qty) }).ToListAsync();
        var communes = byCommune.Select(x => x.Key).ToList();
        var areaOf = (await db.SalesAreaCommunes.AsNoTracking().Where(x => communes.Contains(x.CommuneId) && x.SalesArea.IsActive).Select(x => new { x.CommuneId, Name = x.SalesArea.Name + ", " + x.SalesArea.Branch.Name }).ToListAsync())
            .GroupBy(x => x.CommuneId).ToDictionary(g => g.Key, g => g.First().Name);
        return new(today, cards, new(card, products.First(p => p.Id == card.Id).SellingPoints, revenue, buyDays.Count, outlets,
            buyDays.Count == 0 ? null : Math.Round(100m * buyDays.Count(n => n >= 2) / buyDays.Count, 1), held, daily > 0 ? Math.Round(held / daily, 1) : null,
            [.. Enumerable.Range(0, 12).Select(i => firstMonth.AddMonths(i)).Select(m => (m, months.GetValueOrDefault(m)))],
            [.. byCommune.GroupBy(x => areaOf.GetValueOrDefault(x.Key, "Chưa vào khu vực")).Select(g => (g.Key, g.Sum(x => x.Qty))).OrderByDescending(x => x.Item2).Take(8)]));
    }
}
