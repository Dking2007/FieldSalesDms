using System.Globalization;
using System.Text.Json;
using FieldSalesDms.Web.Domain;
using FieldSalesDms.Web.Services.Lifecycle;
using Microsoft.EntityFrameworkCore;

namespace FieldSalesDms.Web.Services;

/// <summary>Gợi ý ghé (BR-134) cho F2 Hôm nay, F7 kế hoạch ngày; M6 A23 dùng lại.</summary>
public partial class OutletLifecycleService
{
    private static readonly CultureInfo Vi = CultureInfo.GetCultureInfo("vi-VN");

    /// <summary>
    /// Điểm nên ghé của chuyên viên repId vào ngày date, theo thứ tự BR-134, trong phạm vi người gọi (chuyên viên chỉ chính mình).
    /// communeIds: chỉ các xã này (F2: xã trong kế hoạch hôm nay; F7: xã đang chọn); null = mọi xã.
    /// Dùng chỉ số job đêm đã ghi (giai đoạn, hạng, ngày dự kiến mua) và lần ghé gần nhất.
    /// </summary>
    public async Task<IReadOnlyList<VisitSuggestion>> SuggestVisitsAsync(UserScope s, Guid repId, DateOnly date, IReadOnlyCollection<int>? communeIds = null, int take = 20)
    {
        var q = scope.Outlets(s).AsNoTracking().Where(o => o.AssignedRepId == repId
            && o.LifecycleStage != LifecycleStage.Lost && o.LifecycleStage != LifecycleStage.Closed && o.LifecycleStage != LifecycleStage.Archived);
        if (communeIds is not null)
        {
            var ids = communeIds.ToList();
            q = q.Where(o => ids.Contains(o.CommuneId));
        }
        var rows = await q.Select(o => new
        {
            o.Id, o.Name, o.LifecycleStage, o.Tier, o.Revenue90d, o.LastVisitAtUtc, o.NextExpectedSaleAt, o.Regularity, o.UnsoldVisitCount, o.CommuneId, o.HasCurrentNewProduct,
        }).ToListAsync();
        if (rows.Count == 0) return [];

        var settingsNow = await LoadSettingsAsync();
        var outletIds = rows.Select(r => r.Id).ToList();
        var usual = await db.OutletHabits.AsNoTracking().Where(h => outletIds.Contains(h.OutletId)).ToDictionaryAsync(h => h.OutletId, h => h.UsualQuantities);
        var dropped = (await db.HabitSignals.AsNoTracking()
            .Where(x => outletIds.Contains(x.OutletId) && x.ClosedOn == null && x.Kind == HabitSignalKind.ProductDropped && x.ProductId != null)
            .Select(x => new { x.OutletId, ProductId = x.ProductId!.Value }).ToListAsync()).ToLookup(x => x.OutletId, x => x.ProductId);
        var products = await db.Products.AsNoTracking().ToListAsync();
        var names = products.ToDictionary(p => p.Id);
        var newest = products.Where(p => ProductRules.IsNew(p, date, settingsNow.NewProductDays)).OrderByDescending(p => p.LaunchDate).ThenBy(p => p.SortOrder).FirstOrDefault();

        var candidates = rows.Select(r => new SuggestionCandidate(r.Id, r.Name, r.LifecycleStage, r.Tier, r.Revenue90d,
            r.LastVisitAtUtc is { } v ? clock.BusinessDate(v) : null, r.NextExpectedSaleAt, r.Regularity, r.UnsoldVisitCount, r.CommuneId,
            usual.TryGetValue(r.Id, out var u) ? UsualHint(u, names) : null,
            dropped[r.Id].Select(id => names.GetValueOrDefault(id)?.Name).FirstOrDefault(n => n is not null),
            !r.HasCurrentNewProduct ? newest?.Name : null));
        return VisitSuggestionRanker.Rank(candidates, date, settingsNow).Take(take).ToList();
    }

    private sealed record UsualJson(int ProductId, int Qty);

    /// <summary>"Sản phẩm B 30 bao, Sản phẩm A 20 bao": tối đa 2 sản phẩm có số lượng quen lớn nhất.</summary>
    private static string? UsualHint(string json, IReadOnlyDictionary<int, Product> products)
    {
        List<UsualJson>? items;
        try { items = JsonSerializer.Deserialize<List<UsualJson>>(json, Json); }
        catch (JsonException) { return null; }
        var parts = (items ?? []).Where(x => x.Qty > 0 && products.ContainsKey(x.ProductId)).OrderByDescending(x => x.Qty).Take(2)
            .Select(x => $"{products[x.ProductId].Name} {x.Qty.ToString("N0", Vi)} {products[x.ProductId].Unit}").ToList();
        return parts.Count > 0 ? string.Join(", ", parts) : null;
    }
}
