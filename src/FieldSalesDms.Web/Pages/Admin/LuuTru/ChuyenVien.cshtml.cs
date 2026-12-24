using FieldSalesDms.Web.Domain;
using FieldSalesDms.Web.Services;
using FieldSalesDms.Web.Services.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace FieldSalesDms.Web.Pages.Admin.LuuTru;

/// <summary>Hồ sơ đóng góp của một chuyên viên trong một kỳ (A29, mở riêng một trang). Ngoài phạm vi thì 404.</summary>
[HasPermission(Perm.ArchiveOpen)]
public class ChuyenVienModel(PeriodArchiveService archive, ScopeService scope) : PageModel
{
    public RepContribution Contribution { get; private set; } = null!;

    public async Task<IActionResult> OnGetAsync(string ky, Guid repId)
    {
        var s = await scope.CurrentAsync();
        if (s.IsRep) return Forbid();
        if (PeriodKey.Parse(ky) is not { } key) return NotFound();
        if (await archive.GetContributionAsync(s, key, repId) is not { } c) return NotFound();
        Contribution = c;
        return Page();
    }
}
