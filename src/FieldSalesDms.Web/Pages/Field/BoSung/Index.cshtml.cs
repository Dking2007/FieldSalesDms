using FieldSalesDms.Web.Services;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace FieldSalesDms.Web.Pages.Field.BoSung;

/// <summary>F13 Cần bổ sung (BR-71): yêu cầu Bộ phận tổng hợp gửi cho chính chuyên viên, quá hạn lên đầu.</summary>
public class IndexModel(ComplianceService compliance, ScopeService scope, IClock clock) : PageModel
{
    public IReadOnlyList<SupplementRow> Rows { get; private set; } = [];
    public DateOnly Today { get; private set; }

    public async Task OnGetAsync()
    {
        var s = await scope.CurrentAsync();
        Today = clock.BusinessDate(clock.UtcNow);
        Rows = await compliance.ForRepAsync(s);
    }
}
