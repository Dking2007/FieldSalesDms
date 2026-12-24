using FieldSalesDms.Web.Data;
using Microsoft.EntityFrameworkCore;

namespace FieldSalesDms.Web.Services;

/// <summary>Dữ liệu cho partial _OperationsMap: một cấp đi sâu, kỳ, ranh giới (nếu có file), nền bản đồ.</summary>
public sealed record OperationsMapModel(DrillView View, Period Period, ColorBy ColorBy, string? Boundary, MapTiles Tiles, string MapUrl, DateOnly WeeksFrom);

/// <summary>Dựng OperationsMapModel cho trang chủ Trưởng phòng (cấp 1) và trang /admin/dieu-hanh/... (cấp 2–5), dùng chung handler bản đồ.</summary>
public class OperationsMap(DrillDownService drill, GeoBoundaryService geo, ScopeService scope, AppDbContext db, IClock clock, IConfiguration config)
{
    public static ColorBy ParseColor(string? to) => to switch { "nguy-co" => ColorBy.AtRiskOutlets, "phu-moi" => ColorBy.NewProductCoverage, _ => ColorBy.PctVsLastYear };

    public static string ColorSlug(ColorBy c) => c switch { ColorBy.AtRiskOutlets => "nguy-co", ColorBy.NewProductCoverage => "phu-moi", _ => "cung-ky" };

    public async Task<OperationsMapModel?> BuildAsync(DrillLevel level, string? id, string? ky, string? ngay, string? to)
    {
        var s = await scope.CurrentAsync();
        var today = clock.BusinessDate(clock.UtcNow);
        var p = Period.Parse(ky, ngay, today);
        var color = ParseColor(to);
        var view = await drill.GetAsync(s, level, id, p, color, today);
        if (view is null) return null;
        string? boundary = null;
        if (level == DrillLevel.Company) boundary = geo.Available(GeoBoundaryService.Provinces);
        else if (level == DrillLevel.Branch && int.TryParse(id, out var b))
        {
            var code = await db.Branches.AsNoTracking().Where(x => x.Id == b).Select(x => x.Province.Code).FirstOrDefaultAsync();
            boundary = code is null ? null : geo.Available(GeoBoundaryService.CommunesOf(code));
        }
        var url = level == DrillLevel.Company ? $"/admin?handler=Map&{p.Query}&to={ColorSlug(color)}" : $"/admin/dieu-hanh/{DrillDownService.Slug(level)}/{id}?handler=Map&{p.Query}";
        return new(view, p, color, boundary, MapTiles.From(config), url, WeekMath.WeekStartOf(today).AddDays(-7 * DrillDownService.SparkWeeks));
    }

    public static object Json(OperationsMapModel m) => new
    {
        level = m.View.Level.ToString().ToLowerInvariant(),
        nodes = m.View.Nodes.Select(n => new { id = n.Id, name = n.Name, lat = n.Lat, lng = n.Lng, value = n.Value, band = n.Band, href = n.Href, kind = n.Kind, seq = n.Seq, size = n.Size, badge = n.Badge,
            weeks = m.View.Side.FirstOrDefault(r => r.Pace is not null && r.Href == n.Href)?.Pace!.Weeks }),
        weeksFrom = m.WeeksFrom,
        boundary = m.Boundary is null ? null : "/geo/" + m.Boundary,
    };
}
