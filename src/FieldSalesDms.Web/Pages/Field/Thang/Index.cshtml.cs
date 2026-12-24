using FieldSalesDms.Web.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace FieldSalesDms.Web.Pages.Field.Thang;

/// <summary>Chuyên viên xem các tháng đã chốt sổ của chính mình: số liệu lúc chốt, đối chiếu tháng, bản có dấu. Không có điểm hay xếp loại (BR-118).</summary>
public class IndexModel(PeriodArchiveService archive, ScopeService scope) : PageModel
{
    [BindProperty(SupportsGet = true, Name = "thang")] public string? MonthText { get; set; }
    public IReadOnlyList<(int Year, int Month, RepMonthRow Row)> Months { get; private set; } = [];
    public RepContribution? Selected { get; private set; }

    public async Task<IActionResult> OnGetAsync()
    {
        var s = await scope.CurrentAsync();
        if (!s.IsRep) return Redirect("/admin/luu-tru");
        Months = await archive.RepClosedMonthsAsync(s);
        var pick = PeriodKey.Parse(MonthText) is { Level: PeriodLevel.Month } k && Months.Any(m => m.Year == k.Year && m.Month == k.Month) ? k
            : Months.Count > 0 ? PeriodKey.OfMonth(Months[0].Year, Months[0].Month) : null;
        if (pick is not null) Selected = await archive.GetContributionAsync(s, pick, s.UserId);
        return Page();
    }
}
