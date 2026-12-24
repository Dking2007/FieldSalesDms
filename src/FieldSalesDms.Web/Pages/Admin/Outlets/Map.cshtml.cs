using FieldSalesDms.Web.Domain;
using FieldSalesDms.Web.Services;
using FieldSalesDms.Web.Services.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;

namespace FieldSalesDms.Web.Pages.Admin.Outlets;

/// <summary>
/// A2 Bản đồ điểm bán kiểu quản lý game (BR-100..107). Trang chỉ dựng khung; dữ liệu bản đồ lấy bằng ?handler=Data (mảng số, ETag),
/// thẻ điểm bán và bảng tin là partial Razor. Tổng hợp chỉ xem (không có nút giao việc, BR-219).
/// </summary>
[HasPermission(Perm.CatalogView)]
public class MapModel(OutletMapService map, ScopeService scope, IConfiguration config, IClock clock) : PageModel
{
    public IReadOnlyList<BranchNode> Tree { get; private set; } = [];
    public List<AppUser> Reps { get; private set; } = [];
    public FeedPage Feed { get; private set; } = null!;
    public IReadOnlyList<NavMenu.Item> Tabs { get; private set; } = [];
    public (double Lat, double Lng) Center { get; private set; } = (21.85, 106.76);
    public DateOnly Today { get; private set; }
    public bool CanRoute { get; private set; }
    public bool CanVerify { get; private set; }
    /// <summary>Phân hiệu chọn sẵn trên cây khu vực: phân hiệu được giao của Giám sát (BR-51); null là tất cả.</summary>
    public int? DefaultBranch { get; private set; }
    public string StreetUrl => config["Map:StreetUrl"] ?? "https://tile.openstreetmap.org/{z}/{x}/{y}.png";
    public string StreetAttribution => config["Map:StreetAttribution"] ?? "© OpenStreetMap";
    public string SatelliteUrl => config["Map:SatelliteUrl"] ?? "";
    public string SatelliteAttribution => config["Map:SatelliteAttribution"] ?? "";

    public async Task OnGetAsync()
    {
        var s = await scope.CurrentAsync();
        Tabs = NavMenu.OutletTabsFor(s.Perms);
        (CanRoute, CanVerify) = (s.Can(Perm.TravelView), s.Can(Perm.OutletsVerify));
        Tree = await map.AreaTreeAsync(s);
        Reps = await scope.Reps(s).AsNoTracking().OrderBy(u => u.FullName).ToListAsync();
        Feed = await map.GetFeedAsync(s, 0);
        Today = clock.BusinessDate(clock.UtcNow);
        DefaultBranch = s.DefaultBranchId is { } d && Tree.Any(x => x.Id == d) ? d : null;
        var bounds = (DefaultBranch is { } db ? await map.BoundsAsync(s, new MapQuery(BranchId: db)) : null) ?? await map.BoundsAsync(s, new MapQuery());
        if (bounds is { } b) Center = ((b.South + b.North) / 2, (b.West + b.East) / 2);
    }

    /// <summary>{"c":[[lat,lng,count]],"p":[[id,lat,lng,type,tier,health,labels,stage]]}: chỉ số, không có chuỗi người dùng nhập.</summary>
    public async Task<IActionResult> OnGetDataAsync([FromQuery] MapQuery q)
    {
        var s = await scope.CurrentAsync();
        var etag = await map.VersionAsync(s);
        Response.Headers.CacheControl = "private, no-cache";
        if (Request.Headers.IfNoneMatch.ToString() == etag) return StatusCode(StatusCodes.Status304NotModified);
        Response.Headers.ETag = etag;
        var d = await map.GetDataAsync(s, q);
        return new JsonResult(new
        {
            c = d.Clusters.Select(c => new object[] { Math.Round(c.Lat, 6), Math.Round(c.Lng, 6), c.Count }),
            p = d.Points.Select(p => new object?[] { p.Id, p.Lat, p.Lng, (int)p.Type, (int)p.Tier, p.Health, (int)p.Labels, (int)p.Stage }),
        });
    }

    /// <summary>Số đếm cho chip lọc và số liệu nhanh, theo thứ tự giá trị enum.</summary>
    public async Task<IActionResult> OnGetSummaryAsync([FromQuery] MapQuery q)
    {
        var m = await map.GetSummaryAsync(await scope.CurrentAsync(), q);
        return new JsonResult(new
        {
            t = m.Total, stale = m.StalePercent,
            tier = Enum.GetValues<OutletTier>().Select(x => m.ByTier[x]),
            type = Enum.GetValues<OutletType>().Select(x => m.ByType[x]),
            stage = Enum.GetValues<LifecycleStage>().Select(x => m.ByStage[x]),
            lbl = m.ByLabel.ToDictionary(x => ((int)x.Key).ToString(), x => x.Value),
        });
    }

    /// <summary>Khung bao [nam, tây, bắc, đông] của vùng chọn, để phóng tới.</summary>
    public async Task<IActionResult> OnGetBoundsAsync([FromQuery] MapQuery q) =>
        new JsonResult(await map.BoundsAsync(await scope.CurrentAsync(), q) is { } b ? new[] { b.South, b.West, b.North, b.East } : null);

    public async Task<IActionResult> OnGetInViewAsync([FromQuery] MapQuery q, int p = 1) =>
        Partial("_InView", await map.InViewAsync(await scope.CurrentAsync(), q, p));

    public async Task<IActionResult> OnGetHeatAsync([FromQuery] MapQuery q) =>
        new JsonResult((await map.GetHeatAsync(await scope.CurrentAsync(), q)).Select(c => new object[] { c.South, c.West, c.North, c.East, c.Revenue, c.Outlets }));

    /// <summary>Lộ trình ngày: danh sách các điểm theo giờ (partial, tên điểm mã hóa HTML), tọa độ nằm trong data-lat, data-lng.</summary>
    public async Task<IActionResult> OnGetRouteAsync(Guid rep, DateOnly date)
    {
        var s = await scope.CurrentAsync();
        if (!s.Can(Perm.TravelView)) return Forbid(); // vị trí là dữ liệu cá nhân (BR-126)
        return Partial("_Route", await map.GetRepDayAsync(s, rep, date));
    }
}
