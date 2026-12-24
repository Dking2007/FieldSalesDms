using FieldSalesDms.Web.Data;
using FieldSalesDms.Web.Domain;
using FieldSalesDms.Web.Services.Lifecycle;
using Microsoft.EntityFrameworkCore;

namespace FieldSalesDms.Web.Services.Insights;

/// <summary>
/// Một xã còn dư địa (market-intelligence §2.7). Số bao là trung bình mỗi tháng trong 90 ngày. <see cref="Potential"/> = Σ số bao mỗi tháng của nhóm tương ứng
/// cho từng điểm đang mua, tiềm năng hoặc đã mất; <see cref="Gap"/> = tiềm năng − thực tế. Gợi ý là việc chung của xã, không giao cho ai (BR-219).
/// </summary>
public sealed record CommuneGap(int CommuneId, string Name, string ProvinceName, int ActiveOutlets, int ProspectOrLost, int MonthlyQty, double QtyPerOutlet,
    double PeerQtyPerOutlet, int Potential, int Gap, string SuggestedAction);

/// <summary>Áp lực cạnh tranh của một tỉnh: lượt ghé không bán vì lý do cạnh tranh / tổng lượt ghé 30 ngày.</summary>
public sealed record CompetitionPressure(int ProvinceId, string ProvinceName, int Visits, int CompetitionVisits, decimal Percent);

/// <summary>Cơ hội và khoảng trống theo xã, áp lực cạnh tranh theo tỉnh (market-intelligence §2.7). Đọc trong phạm vi người xem (BR-53).</summary>
public sealed class OpportunityService(AppDbContext db, ScopeService scope, ChainFacts chain, SettingService settings, IClock clock)
{
    public const int WindowDays = 90, PressureDays = 30;
    public const string OpenOutlets = "Mở điểm", VisitMore = "Tăng tần suất ghé";
    public const string DefaultCompetitionReasons = "Dùng hàng đối thủ,Chê giá";

    private static readonly LifecycleStage[] Buying = [LifecycleStage.New, LifecycleStage.Active, LifecycleStage.AtRisk];
    private static readonly LifecycleStage[] Untapped = [LifecycleStage.Prospect, LifecycleStage.Dormant, LifecycleStage.Lost];

    public async Task<IReadOnlyList<CommuneGap>> GetCommuneGapsAsync(UserScope s, int top, DateOnly? asOf = null, CancellationToken ct = default)
    {
        var today = asOf ?? clock.BusinessDate(clock.UtcNow);
        var from = today.AddDays(-WindowDays);
        var outlets = await scope.Outlets(s).AsNoTracking().Where(o => Buying.Contains(o.LifecycleStage) || Untapped.Contains(o.LifecycleStage))
            .Select(o => new { o.Id, o.CommuneId, o.Type, o.LifecycleStage, Commune = o.Commune.Name, o.Commune.ProvinceId, Province = o.Commune.Province.Name }).ToListAsync(ct);
        var ids = outlets.Select(o => o.Id).ToList();
        var qty = await chain.Sales(UserScope.System).Where(f => f.Date > from && f.Date <= today && ids.Contains(f.OutletId))
            .GroupBy(f => f.OutletId).Select(g => new { g.Key, Qty = g.Sum(f => f.Qty) }).ToDictionaryAsync(x => x.Key, x => x.Qty * 30.0 / WindowDays, ct);

        // Số bao mỗi tháng theo nhóm điểm bán (lần phân nhóm gần nhất); điểm chưa có nhóm lấy trung bình điểm đang mua cùng loại
        var lastSeg = await db.OutletSegments.AsNoTracking().OrderByDescending(x => x.Year).ThenByDescending(x => x.Month).Select(x => new { x.Year, x.Month }).FirstOrDefaultAsync(ct);
        var segOf = lastSeg is null ? [] : await db.OutletSegments.AsNoTracking().Where(x => x.Year == lastSeg.Year && x.Month == lastSeg.Month && ids.Contains(x.OutletId))
            .ToDictionaryAsync(x => x.OutletId, x => x.SegmentId, ct);
        var segAvg = segOf.GroupBy(x => x.Value).ToDictionary(g => g.Key, g => g.Average(x => qty.GetValueOrDefault(x.Key)));
        var typeAvg = outlets.Where(o => qty.ContainsKey(o.Id)).GroupBy(o => o.Type).ToDictionary(g => g.Key, g => g.Average(o => qty[o.Id]));
        double Expected(int id, OutletType type) => segOf.TryGetValue(id, out var sg) ? segAvg[sg] : typeAvg.GetValueOrDefault(type);

        var communes = outlets.GroupBy(o => (o.CommuneId, o.Commune, o.ProvinceId, o.Province)).Select(g =>
        {
            var active = g.Count(o => qty.ContainsKey(o.Id));
            var untapped = g.Count(o => !qty.ContainsKey(o.Id));
            var actual = g.Sum(o => qty.GetValueOrDefault(o.Id));
            return new { g.Key, active, untapped, actual, potential = g.Sum(o => Math.Max(Expected(o.Id, o.Type), qty.GetValueOrDefault(o.Id))) };
        }).ToList();
        var peer = communes.Where(c => c.active > 0).GroupBy(c => c.Key.ProvinceId).ToDictionary(g => g.Key, g => g.Sum(c => c.actual) / g.Sum(c => c.active));
        return communes.Select(c => new CommuneGap(c.Key.CommuneId, c.Key.Commune, c.Key.Province, c.active, c.untapped, (int)Math.Round(c.actual),
                c.active == 0 ? 0 : Math.Round(c.actual / c.active, 1), Math.Round(peer.GetValueOrDefault(c.Key.ProvinceId), 1),
                (int)Math.Round(c.potential), (int)Math.Round(c.potential - c.actual), c.untapped > c.active ? OpenOutlets : VisitMore))
            .Where(c => c.Gap > 0).OrderByDescending(c => c.Gap).ThenBy(c => c.Name).Take(top).ToList();
    }

    /// <summary>Lý do không bán tính là cạnh tranh, theo cấu hình <c>CompetitionReasonNames</c> (tên cách nhau dấu phẩy, so không phân biệt dấu).</summary>
    public async Task<HashSet<string>> CompetitionReasonsAsync()
    {
        var raw = await settings.GetAsync("CompetitionReasonNames") ?? DefaultCompetitionReasons;
        return raw.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Select(TextSearch.Fold).ToHashSet();
    }

    public async Task<IReadOnlyList<CompetitionPressure>> GetCompetitionPressureAsync(UserScope s, DateOnly? asOf = null, CancellationToken ct = default)
    {
        var today = asOf ?? clock.BusinessDate(clock.UtcNow);
        var from = today.AddDays(-PressureDays);
        var names = await CompetitionReasonsAsync();
        var reasonIds = (await db.NoSaleReasons.AsNoTracking().ToListAsync(ct)).Where(r => names.Contains(TextSearch.Fold(r.Name))).Select(r => (int?)r.Id).ToList();
        var outlets = scope.Outlets(s);
        var rows = await SalesQuery.ValidVisits(db.Visits.AsNoTracking()).Where(v => v.BusinessDate > from && v.BusinessDate <= today)
            .Join(outlets, v => v.OutletId, o => o.Id, (v, o) => new { o.Commune.ProvinceId, Province = o.Commune.Province.Name, v.Result, v.NoSaleReasonId })
            .GroupBy(x => new { x.ProvinceId, x.Province })
            .Select(g => new { g.Key.ProvinceId, g.Key.Province, All = g.Count(), Comp = g.Count(x => x.Result == VisitResult.NotSold && reasonIds.Contains(x.NoSaleReasonId)) })
            .ToListAsync(ct);
        return rows.Select(r => new CompetitionPressure(r.ProvinceId, r.Province, r.All, r.Comp, r.All == 0 ? 0 : Math.Round(100m * r.Comp / r.All, 1)))
            .OrderByDescending(r => r.Percent).ToList();
    }
}
