using System.Text.Json;
using FieldSalesDms.Web.Domain;
using FieldSalesDms.Web.Services;
using FieldSalesDms.Web.Services.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace FieldSalesDms.Web.Pages.Admin.Live;

/// <summary>
/// A26 Bản đồ trực tiếp (BR-142..144): vị trí lần cuối chuyên viên dùng phần mềm, bảng tin sự kiện hỏi máy chủ mỗi LiveRefreshSeconds bằng htmx,
/// bấm một người xem hành trình hôm nay. Quyền map.live; Giám sát chỉ thấy phân hiệu được giao (ScopeService). Handler Events, Journey kiểm quyền như trang.
/// </summary>
[HasPermission(Perm.MapLive)]
public class IndexModel(LiveFeedService live, ScopeService scope, TravelService travel, IClock clock, IConfiguration config) : PageModel
{
    [BindProperty(SupportsGet = true, Name = "ph")] public int? BranchId { get; set; }
    [BindProperty(SupportsGet = true, Name = "after")] public long After { get; set; }

    public LiveSnapshot Live { get; private set; } = null!;
    public IReadOnlyList<(int Id, string Name)> Branches { get; private set; } = [];
    public MapTiles Tiles => MapTiles.From(config);
    public IClock Clock => clock;

    public string Query => "ph=" + BranchFilter.Arg(Live.Scope.BranchId);
    public string PollUrl => $"/admin/truc-tiep?handler=Events&after={Live.Batch.NextTicks}" + (Query == "" ? "" : "&" + Query);

    public async Task<IActionResult> OnGetAsync()
    {
        var s = await scope.CurrentAsync();
        BranchId = BranchFilter.Resolve(Request, "ph", BranchId, s);
        Live = await live.SnapshotAsync(s, new LiveScope(BranchId, null, null), 0);
        Branches = await live.BranchesAsync(s);
        ViewData[PageChrome.SubNav] = DashboardModel.OperationsTabs(s);
        return Page();
    }

    /// <summary>Sự kiện mới sau con trỏ, kèm vị trí, dải số, danh sách chuyên viên thay tại chỗ (hx-swap-oob).</summary>
    public async Task<IActionResult> OnGetEventsAsync()
    {
        var s = await scope.CurrentAsync();
        BranchId = BranchFilter.Resolve(Request, "ph", BranchId, s);
        Live = await live.SnapshotAsync(s, new LiveScope(BranchId, null, null), After);
        return Partial("_LiveEvents", this);
    }

    /// <summary>Dòng sự kiện gọn cho bản đồ Điều hành, lọc theo cấp đang xem (phân hiệu, khu vực, chuyên viên).</summary>
    public async Task<IActionResult> OnGetFeedAsync(int? khu, Guid? cv)
    {
        var s = await scope.CurrentAsync();
        if (BranchId is { } b && !scope.CanSeeBranch(s, b)) BranchId = null;
        var f = new LiveScope(BranchId, khu, cv);
        var batch = await live.GetEventsAsync(s, 0, f, max: 8);
        return Partial("_LiveFeedMini", (this, batch, $"/admin/truc-tiep?handler=Feed&ph={BranchId}&khu={khu}&cv={cv}", await live.RefreshSecondsAsync()));
    }

    /// <summary>Hành trình hôm nay của một chuyên viên (BR-142, 121): cần thêm quyền xem hành trình và người đó trong phạm vi.</summary>
    public async Task<IActionResult> OnGetJourneyAsync(Guid rep)
    {
        var s = await scope.CurrentAsync();
        var j = await travel.GetDayAsync(s, rep, clock.BusinessDate(clock.UtcNow));
        return j is null ? Forbid() : new JsonResult(Team.RepModel.JourneyJson(j, clock));
    }

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    /// <summary>Dữ liệu một sự kiện cho live.js (thẻ thông báo tại điểm bán).</summary>
    public string EventJson(LiveEvent e) => JsonSerializer.Serialize(new
    {
        key = e.Key, kind = LiveLabels.Css(e.Kind), text = LiveLabels.Text(e), at = clock.ToLocal(e.AtUtc).ToString("HH:mm"), rep = e.RepName, repId = e.RepId,
        outlet = e.OutletName, lat = e.Lat, lng = e.Lng, photo = e.PhotoUrl, qty = e.Quantity, dist = e.DistanceMeters, onSite = e.OnSite,
    }, Json);

    /// <summary>Vị trí chuyên viên cho live.js.</summary>
    public string PositionsJson() => JsonSerializer.Serialize(Live.Positions.Select(p => new
    {
        id = p.RepId, name = p.Name, lat = p.Lat, lng = p.Lng, fresh = LiveLabels.Css(p.Freshness), state = LiveLabels.State(p.State),
        ago = p.LastAtUtc is { } t ? LiveLabels.Ago(clock.UtcNow - t) : null, visits = p.Visits, qty = p.SoldQuantity,
    }), Json);
}
