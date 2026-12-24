using System.Globalization;
using FieldSalesDms.Web.Data;
using FieldSalesDms.Web.Domain;
using FieldSalesDms.Web.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;

namespace FieldSalesDms.Web.Pages.Admin.Team;

/// <summary>
/// A23 Hồ sơ chuyên viên: tab Tổng quan, Lịch &amp; hành trình, Địa điểm, Hàng hóa, Hồ sơ. Mở được khi có quyền xem điểm hoặc hành trình và người đó trong phạm vi;
/// khối điểm chỉ với kpi.view (BR-118), hành trình và địa điểm chỉ với travel.view (BR-126). Handler JSON/htmx kiểm quyền như trang.
/// Không có nhận xét (BR-220), không có nút giao việc (BR-219).
/// </summary>
public class RepModel(RepProfileService profiles, KpiReadService kpi, TravelService travel, StockService stock, ScopeService scope, AppDbContext db, IClock clock, IConfiguration config) : PageModel
{
    public static readonly (string Slug, string Title)[] Tabs = [("", "Tổng quan"), ("hanh-trinh", "Lịch & hành trình"), ("dia-diem", "Địa điểm"), ("hang-hoa", "Hàng hóa"), ("ho-so", "Hồ sơ")];

    [FromRoute] public Guid RepId { get; set; }
    [FromRoute] public string? Tab { get; set; }
    [BindProperty(SupportsGet = true, Name = "thang")] public string? MonthQuery { get; set; }
    [BindProperty(SupportsGet = true, Name = "ngay")] public string? DayQuery { get; set; }

    public RepHeader Rep { get; private set; } = null!;
    public DateOnly Month { get; private set; }
    public DateOnly MonthEnd => Month.AddMonths(1).AddDays(-1);
    public DateOnly Today { get; private set; }
    public RepMonthKpi? Kpi { get; private set; }
    public IReadOnlyList<(int Year, int Month, decimal? Total)> Trend { get; private set; } = [];
    public IReadOnlyList<CalendarDay>? Calendar { get; private set; }
    public DateOnly Day { get; private set; }
    public DayJourney? Journey { get; private set; }
    public IReadOnlyList<(string Product, int Qty)> OnHandEndOfDay { get; private set; } = [];
    public IReadOnlyList<PlaceRow>? Places { get; private set; }
    public IReadOnlyList<FlowRow> Flow { get; private set; } = [];
    public MapTiles Tiles => MapTiles.From(config);

    public string TabUrl(string? tab = null, string? day = null)
    {
        var path = $"/admin/doi-ngu/{RepId}" + (string.IsNullOrEmpty(tab) ? "" : "/" + tab);
        var q = $"?thang={Month:yyyy-MM}" + (day is null ? "" : "&ngay=" + day);
        return path + q;
    }

    public async Task<IActionResult> OnGetAsync()
    {
        var s = await scope.CurrentAsync();
        if (!await LoadAsync(s)) return Forbid();
        if (!Tabs.Any(t => t.Slug == (Tab ?? ""))) return NotFound();
        if (Tab is "hanh-trinh" or "dia-diem" && !Rep.CanTravel) return Forbid();

        ViewData[PageChrome.Crumbs] = new List<(string Title, string? Href)>
        {
            ("Đội ngũ", s.Role == AppRoles.Admin ? "/admin/doi-ngu" : Rep.CanScores ? "/admin/doi-ngu/kpi" : null), (Rep.Name, null),
        };
        if (Rep.CanScores)
        {
            Kpi = await kpi.RepMonthAsync(s, RepId, Month.Year, Month.Month);
            Trend = await kpi.TrendAsync(s, RepId, Month, 6);
        }
        switch (Tab ?? "")
        {
            case "":
                if (Rep.CanTravel) Calendar = await travel.GetMonthCalendarAsync(s, RepId, Month.Year, Month.Month);
                break;
            case "hanh-trinh":
                Calendar = await travel.GetMonthCalendarAsync(s, RepId, Month.Year, Month.Month);
                Day = DateOnly.TryParseExact(DayQuery, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var d) && d >= Month && d <= MonthEnd ? d
                    : Calendar!.LastOrDefault(c => c.VisitCount > 0)?.Date ?? (Today >= Month && Today <= MonthEnd ? Today : Month);
                Journey = await travel.GetDayAsync(s, RepId, Day);
                var onHand = await stock.GetOnHandAsync(RepId, clock.StartOfDayUtc(Day.AddDays(1)));
                var names = await db.Products.AsNoTracking().Where(p => onHand.Keys.Contains(p.Id)).OrderBy(p => p.SortOrder).Select(p => new { p.Id, p.Name }).ToListAsync();
                OnHandEndOfDay = names.Select(p => (p.Name, onHand[p.Id])).Where(x => x.Item2 != 0).ToList();
                break;
            case "dia-diem":
                Places = await travel.GetPlacesAsync(s, RepId, Month, MonthEnd);
                break;
            case "hang-hoa":
                Flow = (await stock.GetFlowAsync(s, Month, MonthEnd < Today ? MonthEnd : Today, Rep.BranchId)).Where(f => f.RepId == RepId).ToList();
                break;
        }
        return Page();
    }

    /// <summary>Hành trình một ngày dạng JSON cho bản đồ và thanh phát lại (BR-121..123). Không có quyền hành trình thì bị chặn như trang.</summary>
    public async Task<IActionResult> OnGetJourneyAsync()
    {
        var s = await scope.CurrentAsync();
        if (!DateOnly.TryParseExact(DayQuery, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var day)) return BadRequest();
        var j = await travel.GetDayAsync(s, RepId, day);
        if (j is null) return Forbid();
        return new JsonResult(JourneyJson(j, clock));
    }

    /// <summary>Hành trình một ngày dạng JSON cho journey.js (dùng chung với màn trực tiếp).</summary>
    public static object JourneyJson(DayJourney j, IClock clock, bool withAmount = true) => new
    {
        date = j.Date, firstAtUtc = j.FirstAtUtc, lastAtUtc = j.LastAtUtc, placesCount = j.PlacesCount, estimatedMeters = j.EstimatedMeters,
        stops = j.Stops.Select(x => new
        {
            seq = x.Seq, atUtc = x.AtUtc, at = clock.ToLocal(x.AtUtc).ToString("HH:mm"), kind = x.Kind.ToString(), kindText = StopText(x), lat = x.Lat, lng = x.Lng,
            outletId = x.OutletId, outletName = x.OutletName, sold = x.Result == VisitResult.Sold, quantity = x.Quantity, amount = withAmount ? x.Amount : (decimal?)null, dwellMinutes = x.DwellMinutes,
            fromPrevMeters = x.FromPrevMeters, backfilled = x.Backfilled, photoUrl = x.PhotoUrl,
        }),
        gaps = j.Gaps.Select(g => new { fromUtc = g.FromUtc, toUtc = g.ToUtc, minutes = g.Minutes }),
    };

    /// <summary>Mọi lần có mặt ở một xã hoặc một điểm bán trong tháng (BR-124), partial cho bảng bên phải.</summary>
    public async Task<IActionResult> OnGetPresencesAsync(string? kind, int id)
    {
        var s = await scope.CurrentAsync();
        if (!await LoadAsync(s)) return Forbid();
        var k = kind == "Commune" ? PlaceKind.Commune : PlaceKind.Outlet;
        var rows = await travel.GetPresencesAsync(s, RepId, k, id, Month, MonthEnd);
        if (rows is null) return Forbid();
        return Partial("_RepPresences", (rows, (Func<DateTime, DateTime>)clock.ToLocal));
    }

    public static string StopText(JourneyStop x) => x.Kind switch
    {
        StopKind.AppOpen => "Mở phần mềm",
        StopKind.Receipt => x.Quantity > 0 ? $"Nhận hàng {x.Quantity:N0} bao" : "Nhận hàng",
        StopKind.DayClose => "Chốt ngày",
        _ => (x.Result == VisitResult.Sold ? $"Bán {x.Quantity:N0} bao" : "Không bán") + (x.Backfilled ? ", nhập bù" : ""),
    };

    private async Task<bool> LoadAsync(UserScope s)
    {
        var rep = await profiles.GetAsync(s, RepId);
        if (rep is null) return false;
        Rep = rep;
        Today = clock.BusinessDate(clock.UtcNow);
        Month = DateOnly.TryParseExact(MonthQuery, "yyyy-MM", CultureInfo.InvariantCulture, DateTimeStyles.None, out var m) ? m : new DateOnly(Today.Year, Today.Month, 1);
        return true;
    }
}
