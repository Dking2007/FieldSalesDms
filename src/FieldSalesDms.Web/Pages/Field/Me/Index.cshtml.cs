using FieldSalesDms.Web.Domain;
using FieldSalesDms.Web.Services;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace FieldSalesDms.Web.Pages.Field.Me;

/// <summary>Mục "Tôi" (navigation.md §2): kế hoạch tuần, chốt ngày, lịch sử, nhập bù, thêm điểm bán, đăng xuất; các mục còn lại làm ở bước sau.</summary>
public class IndexModel(PlanService plans, DayCloseService dayClose, ReportService reports, ScopeService scope, IClock clock) : PageModel
{
    public DateOnly Week { get; private set; }
    public string PlanStatus { get; private set; } = "";
    public bool Edited { get; private set; }
    public DateTime? ClosedAtUtc { get; private set; }
    public MonthSoFar Month { get; private set; } = null!;

    public static readonly (string Title, string Intro)[] Soon =
    [
        ("Số liệu theo ngày", "Từng ngày đã bán ở đâu, bao nhiêu."),
    ];

    public async Task OnGetAsync()
    {
        var s = await scope.CurrentAsync();
        Week = WeekMath.DefaultPlanningWeek(clock.BusinessDate(clock.UtcNow));
        var plan = await plans.MineAsync(s, Week);
        PlanStatus = PlanService.StatusLabel(plan?.Status, plan?.IsLate ?? false);
        Edited = plan is { RevisionNo: > 0 };
        ClosedAtUtc = (await dayClose.FindAsync(s.UserId, clock.BusinessDate(clock.UtcNow)))?.ClosedAtUtc;
        Month = await reports.RepMonthSoFarAsync(s, clock.BusinessDate(clock.UtcNow));
    }
}
