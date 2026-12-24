using FieldSalesDms.Web.Domain;
using FieldSalesDms.Web.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace FieldSalesDms.Web.Pages.Admin.Outlets;

public class IndexModel(OutletService outlets, ExcelExportService export, IClock clock, ScopeService scope, PermissionService perms) : CatalogPageModel(perms)
{
    public OutletFilter F { get; private set; } = new();
    public PagedList<OutletRow> Rows { get; private set; } = null!;
    public (int Unverified, int NoPin) Counts { get; private set; }
    public List<Branch> Branches { get; private set; } = [];
    public List<SalesArea> Areas { get; private set; } = [];
    public List<AppUser> Reps { get; private set; } = [];

    public async Task<IActionResult> OnGetExportAsync([FromQuery] OutletFilter f)
    {
        var s = await scope.CurrentAsync();
        return File(await export.OutletsAsync(s, WithDefaultBranch(f, s)), ExcelStyle.ContentType, $"DanhSachDiemBan_{clock.BusinessDate(clock.UtcNow):yyyy-MM-dd}.xlsx");
    }

    /// <summary>Chưa chọn phân hiệu thì Giám sát mở sẵn phân hiệu được giao (BR-51); đã lọc theo chuyên viên hay khu vực thì thôi.</summary>
    private OutletFilter WithDefaultBranch(OutletFilter f, UserScope s) =>
        f with { BranchId = BranchFilter.Resolve(Request, "BranchId", f.BranchId, s, f.RepId is not null || f.SalesAreaId is not null) };

    public async Task OnGetAsync([FromQuery] OutletFilter f)
    {
        var s = await scope.CurrentAsync();
        F = f = WithDefaultBranch(f, s);
        ViewData[PageChrome.SubNav] = NavMenu.OutletTabsFor(s.Perms);
        Rows = await outlets.SearchAsync(s, f);
        Counts = await outlets.CountsAsync(s, f);
        Branches = await scope.Branches(s).AsNoTracking().OrderBy(b => b.Name).ToListAsync();
        Areas = await scope.SalesAreas(s).AsNoTracking().Where(a => a.IsActive && (f.BranchId == null || a.BranchId == f.BranchId)).OrderBy(a => a.Name).ToListAsync();
        Reps = await scope.Reps(s).AsNoTracking().Where(u => f.BranchId == null || u.BranchId == f.BranchId).OrderBy(u => u.FullName).ToListAsync();
    }
}
