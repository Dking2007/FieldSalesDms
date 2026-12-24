using FieldSalesDms.Web.Data;
using FieldSalesDms.Web.Domain;
using Microsoft.EntityFrameworkCore;

namespace FieldSalesDms.Web.Services;

public sealed record OutletHit(int OutletId, string Name, string? Address, int DistanceMeters);

public sealed record DistributorHit(int DistributorId, string Name, int DistanceMeters);

/// <summary>Kết quả "Bạn đang ở gần …": điểm quen gần nhất, các điểm khác gần đây, khu vực, nhà phân phối gần, hay chỗ mới.
/// NearestDoneAtUtc: hôm nay đã lập phiếu ở điểm gần nhất lúc nào (thẻ đổi thành "Đã lập phiếu ở đây lúc …", nút Xem).</summary>
public sealed record NearbyResult(OutletHit? Nearest, IReadOnlyList<OutletHit> Others, string? SalesAreaName, DistributorHit? Distributor, bool OfferNewOutlet, DateTime? NearestDoneAtUtc = null);

/// <summary>
/// Nơi quen (BR-191): từ vị trí lấy một lần khi mở màn (BR-120), tìm điểm bán của chính chuyên viên trong FamiliarPlaceRadiusMeters,
/// các điểm khác trong NearbyOutletRadiusMeters, và nhà phân phối đang hoạt động gần đó. Không lưu vị trí.
/// </summary>
public class FamiliarPlaceService(AppDbContext db, ScopeService scope, SettingService settings, IClock clock)
{
    public async Task<NearbyResult> FindAsync(UserScope s, double lat, double lng)
    {
        var familiar = await settings.GetIntAsync("FamiliarPlaceRadiusMeters", 150);
        var nearby = Math.Max(familiar, await settings.GetIntAsync("NearbyOutletRadiusMeters", 1000));
        var (minLat, maxLat, minLng, maxLng) = Geo.Box(lat, lng, nearby);

        var rows = await scope.Outlets(s).AsNoTracking()
            .Where(o => o.LifecycleStage != LifecycleStage.Closed && o.LifecycleStage != LifecycleStage.Archived)
            .Where(o => o.Latitude != null && o.Longitude != null && o.Latitude >= minLat && o.Latitude <= maxLat && o.Longitude >= minLng && o.Longitude <= maxLng)
            .Select(o => new { o.Id, o.Name, o.Address, o.CommuneId, Lat = o.Latitude!.Value, Lng = o.Longitude!.Value }).ToListAsync();
        var hits = rows.Select(o => (o.CommuneId, Hit: new OutletHit(o.Id, o.Name, o.Address, (int)Math.Round(Geo.DistanceMeters(lat, lng, o.Lat, o.Lng)))))
            .Where(x => x.Hit.DistanceMeters <= nearby).OrderBy(x => x.Hit.DistanceMeters).ThenBy(x => x.Hit.Name).ToList();

        var nearest = hits.Count > 0 && hits[0].Hit.DistanceMeters <= familiar ? hits[0].Hit : null;
        var others = nearest is null ? [] : hits.Skip(1).Take(5).Select(x => x.Hit).ToList();

        string? area = null;
        if (hits.Count > 0)
        {
            var commune = hits[0].CommuneId;
            area = await db.SalesAreaCommunes.Where(x => x.CommuneId == commune && x.SalesArea.IsActive && x.SalesArea.BranchId == s.BranchId)
                .Select(x => x.SalesArea.Name).FirstOrDefaultAsync();
        }

        var dists = await scope.Distributors(s).AsNoTracking().Where(d => d.Status == DistributorStatus.Active)
            .Select(d => new { d.Id, d.Name, d.Lat, d.Lng, Points = d.Warehouses.Where(w => w.IsActive).Select(w => new { w.Lat, w.Lng }).ToList() }).ToListAsync();
        var distributor = dists
            .Select(d => (d.Id, d.Name, Meters: d.Points.Select(p => (p.Lat, p.Lng)).Append((d.Lat, d.Lng))
                .Where(p => p.Lat is not null && p.Lng is not null).Select(p => Geo.DistanceMeters(lat, lng, p.Lat!.Value, p.Lng!.Value)).DefaultIfEmpty(double.MaxValue).Min()))
            .Where(d => d.Meters <= familiar).OrderBy(d => d.Meters).Select(d => new DistributorHit(d.Id, d.Name, (int)Math.Round(d.Meters))).FirstOrDefault();

        DateTime? doneAt = null;
        if (nearest is not null)
        {
            var today = clock.BusinessDate(clock.UtcNow);
            doneAt = await scope.ByRep(s, db.Visits).Where(v => v.RepId == s.UserId && v.OutletId == nearest.OutletId && v.BusinessDate == today && !v.IsCancelled)
                .MaxAsync(v => (DateTime?)v.VisitedAtUtc);
        }

        return new(nearest, others, area, distributor, nearest is null, doneAt);
    }
}
