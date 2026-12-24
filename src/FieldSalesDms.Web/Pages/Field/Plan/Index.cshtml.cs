using System.Globalization;
using FieldSalesDms.Web.Domain;
using FieldSalesDms.Web.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;

namespace FieldSalesDms.Web.Pages.Field.Plan;

/// <summary>
/// Kế hoạch tuần trên điện thoại (BR-10..14): 6 thẻ ngày, chép tuần trước, trình, danh sách "Nên ghé" của tuần (gợi ý ghé BR-134, cùng hàm với kế hoạch ngày,
/// trong các xã đã chọn của tuần; chưa chọn xã thì mọi điểm của mình). Chỉ kế hoạch của chính chuyên viên.
/// </summary>
public class IndexModel(PlanService plans, OutletLifecycleService lifecycle, ScopeService scope, IClock clock) : PageModel
{
    public const int SuggestShown = 5;
    public sealed record Suggestion(int OutletId, string Name, string Commune, string Action, LifecycleStage Stage);

    public DateOnly Week { get; private set; }
    public DateOnly Today { get; private set; }
    public DateOnly ThisWeek => WeekMath.WeekStartOf(Today);
    public PlanComparison? Plan { get; private set; }
    public IReadOnlyList<DayCompare> Days { get; private set; } = [];
    public string? Error { get; private set; }
    public string? Done { get; private set; }
    public IReadOnlyList<Suggestion> Suggested { get; private set; } = [];
    public int SuggestedCount { get; private set; }

    public bool AnyEditable => WeekMath.WorkDays(Week).Any(d => PlanService.IsEditable(d, Today));
    public bool CanCopy => Plan?.Status != PlanStatus.Submitted && AnyEditable;
    public bool CanSubmit => Plan?.Status != PlanStatus.Submitted && AnyEditable;
    public string StatusLabel => PlanService.StatusLabel(Plan?.Status, Plan?.IsLate ?? false);

    public async Task OnGetAsync([FromQuery(Name = "tuan")] string? tuan, [FromQuery(Name = "da")] string? done)
    {
        await LoadAsync(tuan);
        Done = done switch
        {
            "trinh" => "Đã trình kế hoạch. Các ngày chưa tới vẫn sửa được.",
            "chep" => "Đã chép kế hoạch tuần trước vào các ngày chưa tới.",
            "luu" => "Đã lưu ngày.",
            _ => null,
        };
    }

    public async Task<IActionResult> OnPostSubmitAsync([FromQuery(Name = "tuan")] string? tuan)
    {
        var s = await scope.CurrentAsync();
        Pick(tuan);
        Error = await plans.SubmitAsync(s, Week);
        if (Error is null) return Go("trinh");
        await LoadAsync(tuan);
        return Page();
    }

    public async Task<IActionResult> OnPostCopyAsync([FromQuery(Name = "tuan")] string? tuan)
    {
        var s = await scope.CurrentAsync();
        Pick(tuan);
        var r = await plans.CopyPreviousWeekAsync(s, Week);
        if (r.Ok) return Go("chep");
        Error = r.Error;
        await LoadAsync(tuan);
        return Page();
    }

    private IActionResult Go(string done)
    {
        Response.Headers.Location = $"/field/ke-hoach?tuan={Week:yyyy-MM-dd}&da={done}";
        return StatusCode(StatusCodes.Status303SeeOther);
    }

    /// <summary>Tuần đang xem: tuần này hoặc tuần sau; sai hoặc thiếu thì mở tuần mặc định (Thứ Sáu trở đi là tuần sau).</summary>
    private void Pick(string? tuan)
    {
        Today = clock.BusinessDate(clock.UtcNow);
        Week = WeekMath.DefaultPlanningWeek(Today);
        if (DateOnly.TryParseExact(tuan, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var w)
            && WeekMath.WeekStartOf(w) is var ws && (ws == ThisWeek || ws == ThisWeek.AddDays(7)))
            Week = ws;
    }

    private async Task LoadAsync(string? tuan)
    {
        var s = await scope.CurrentAsync();
        Pick(tuan);
        var mine = await plans.MineAsync(s, Week);
        Plan = mine is null ? null : await plans.CompareAsync(s, mine.Id);
        Days = Plan?.Days ?? WeekMath.WorkDays(Week).Select(d => new DayCompare(d, null, new PlanDayView(PlanDayType.Field, [], [], [], []), false)).ToList();

        var communes = Days.SelectMany(d => d.Current.CommuneIds).Distinct().ToList();
        var ranked = await lifecycle.SuggestVisitsAsync(s, s.UserId, Week > Today ? Week : Today, communes.Count > 0 ? communes : null, int.MaxValue);
        SuggestedCount = ranked.Count;
        var top = ranked.Take(SuggestShown).ToList();
        var ids = top.Select(x => x.OutletId).ToList();
        var info = await scope.Outlets(s).AsNoTracking().Where(o => ids.Contains(o.Id)).Select(o => new { o.Id, Commune = o.Commune.Name, o.LifecycleStage }).ToDictionaryAsync(o => o.Id);
        Suggested = top.Where(x => info.ContainsKey(x.OutletId)).Select(x => new Suggestion(x.OutletId, x.Name, info[x.OutletId].Commune, x.ActionText, info[x.OutletId].LifecycleStage)).ToList();
    }

    public string When(DateTime utc) => PlanService.When(clock, utc);
}
