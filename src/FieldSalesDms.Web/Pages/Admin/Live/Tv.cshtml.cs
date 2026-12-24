using System.Text.Json;
using FieldSalesDms.Web.Domain;
using FieldSalesDms.Web.Services;
using FieldSalesDms.Web.Services.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace FieldSalesDms.Web.Pages.Admin.Live;

/// <summary>
/// Trình chiếu TV (BR-198): bản đồ là phần chính, 6 số bên trái, 5 bảng bên phải bấm chọn (không tự xoay vòng), làm mới theo LiveRefreshSeconds, có Tạm dừng.
/// Không hiện số tiền của từng người. Quyền như màn trực tiếp (map.live, phạm vi phân hiệu).
/// </summary>
[HasPermission(Perm.MapLive)]
public class TvModel(LiveFeedService live, ScopeService scope, ReportService reports, TravelService travel, IClock clock, IConfiguration config) : PageModel
{
    public static readonly (string Key, string Title)[] Panels = [("feed", "Vừa xảy ra"), ("reps", "Chuyên viên"), ("prov", "Theo tỉnh"), ("chain", "Chuỗi hàng"), ("prod", "Sản phẩm")];

    [BindProperty(SupportsGet = true, Name = "ph")] public int? BranchId { get; set; }

    public LiveSnapshot Live { get; private set; } = null!;
    public IReadOnlyList<SalesRow> Provinces { get; private set; } = [];
    public IReadOnlyList<SalesRow> Products { get; private set; } = [];
    public IReadOnlyList<DistributorToday> Distributors { get; private set; } = [];
    public IReadOnlyList<BranchMarker> BranchMarkers { get; private set; } = [];
    public IReadOnlyList<(int Id, string Name)> Branches { get; private set; } = [];
    public MapTiles Tiles => MapTiles.From(config);
    public IClock Clock => clock;
    public string Query => "ph=" + BranchFilter.Arg(Live.Scope.BranchId);

    public async Task<IActionResult> OnGetAsync()
    {
        await LoadAsync();
        return Page();
    }

    /// <summary>Số, bảng và lớp bản đồ cho một lần làm mới (thay cả khối).</summary>
    public async Task<IActionResult> OnGetPanelAsync()
    {
        await LoadAsync();
        return Partial("_TvData", this);
    }

    public async Task<IActionResult> OnGetJourneyAsync(Guid rep)
    {
        var s = await scope.CurrentAsync();
        var j = await travel.GetDayAsync(s, rep, clock.BusinessDate(clock.UtcNow));
        return j is null ? Forbid() : new JsonResult(Team.RepModel.JourneyJson(j, clock, withAmount: false));
    }

    private async Task LoadAsync()
    {
        var s = await scope.CurrentAsync();
        BranchId = BranchFilter.Resolve(Request, "ph", BranchId, s);
        Live = await live.SnapshotAsync(s, new LiveScope(BranchId, null, null), 0);
        var (day, f) = (Live.Day, Live.Scope);
        Provinces = (await reports.SalesSummaryAsync(s, day, day, SalesGroupBy.Province, f.BranchId)).OrderByDescending(r => r.Quantity).ToList();
        Products = (await reports.SalesSummaryAsync(s, day, day, SalesGroupBy.Product, f.BranchId)).OrderByDescending(r => r.Quantity).ToList();
        Distributors = await live.DistributorsTodayAsync(s, day, f);
        BranchMarkers = await live.BranchMarkersAsync(s, f);
        Branches = await live.BranchesAsync(s);
    }

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    /// <summary>Lớp bản đồ: chuyên viên (số bao đã bán, không tiền), việc hôm nay, nhà phân phối (số bao nhập hôm nay), phân hiệu.</summary>
    public string MapJson() => JsonSerializer.Serialize(new
    {
        reps = Live.Positions.Where(p => p.Lat != null).Select(p => new
        {
            id = p.RepId, name = p.Name, lat = p.Lat, lng = p.Lng, fresh = LiveLabels.Css(p.Freshness), state = LiveLabels.State(p.State), qty = p.SoldQuantity, visits = p.Visits,
            ago = p.LastAtUtc is { } t ? LiveLabels.Ago(clock.UtcNow - t) : null,
        }),
        events = Live.Batch.Events.Where(e => e.Lat != null && e.Kind is LiveEventKind.VisitSold or LiveEventKind.VisitNotSold or LiveEventKind.NewOutlet).Select(e => new
        {
            key = e.Key, kind = LiveLabels.Css(e.Kind), text = LiveLabels.Text(e), at = clock.ToLocal(e.AtUtc).ToString("HH:mm"), rep = e.RepName, repId = e.RepId,
            outlet = e.OutletName, lat = e.Lat, lng = e.Lng, photo = e.PhotoUrl,
        }),
        feed = Live.Batch.Events.Select(e => new { key = e.Key, kind = LiveLabels.Css(e.Kind), rep = e.RepName, text = LiveLabels.Text(e), outlet = e.OutletName, lat = e.Lat, lng = e.Lng }),
        distributors = Distributors.Where(d => d.Lat != null).Select(d => new { name = d.Name, lat = d.Lat, lng = d.Lng, qty = d.Quantity, n = d.Receipts }),
        branches = BranchMarkers.Select(b => new { name = b.Name, lat = b.Lat, lng = b.Lng, outlets = b.Outlets }),
    }, Json);
}
