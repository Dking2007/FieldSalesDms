using FieldSalesDms.Web.Data;
using FieldSalesDms.Web.Domain;
using FieldSalesDms.Web.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace FieldSalesDms.Web.Pages.Admin.Catalog;

public class AreasModel(AppDbContext db, SalesAreaService areas, CatalogService catalog, ScopeService scope, SettingService settings, IClock clock, PermissionService perms) : CatalogPageModel(perms)
{
    public record CommuneOption(int Id, string Name, string SearchText, string? TakenBy);

    public List<SalesArea> Areas { get; private set; } = [];
    public List<Branch> Branches { get; private set; } = [];

    /// <summary>Khu vực đang mở bên phải; Id 0 là thêm mới.</summary>
    public SalesArea? Edit { get; private set; }
    public List<CommuneOption> Communes { get; private set; } = [];
    public List<AppUser> Reps { get; private set; } = [];
    public bool CanAssign { get; private set; }
    public bool AllowSecondary { get; private set; }
    public string? AssignError { get; private set; }
    public DateOnly Today => clock.BusinessDate(clock.UtcNow);

    [BindProperty] public SalesAreaInput? Input { get; set; }

    public Task OnGetAsync(int? edit, int? branch) => LoadAsync(edit, branch);

    public async Task<IActionResult> OnPostSaveAsync()
    {
        if (ModelState.IsValid && this.Check(await areas.SaveAsync(await scope.CurrentAsync(), Input!))) return this.Saved("Đã lưu khu vực.");
        await LoadAsync(Input!.Id ?? 0, Input.BranchId);
        return Page();
    }

    public async Task<IActionResult> OnPostAssignAsync(int areaId, Guid repId, AreaRole role, DateOnly? from)
    {
        AssignError = await areas.AssignAsync(await scope.CurrentAsync(), areaId, repId, role, from ?? Today);
        if (AssignError is null) return this.Saved("Đã giao khu vực.");
        ModelState.Clear();
        Input = null;
        await LoadAsync(areaId, null);
        return Page();
    }

    public static SalesAreaAssignment? Primary(SalesArea a, DateOnly today) =>
        a.Assignments.Where(x => x.Role == AreaRole.Primary && (x.ToDate == null || x.ToDate >= today)).MinBy(x => x.FromDate);

    private async Task LoadAsync(int? edit, int? branch)
    {
        var s = await scope.CurrentAsync();
        Areas = await areas.ListAsync(s);
        Branches = await catalog.BranchesAsync(s);
        CanAssign = s.Can(Perm.AreasAssign);
        AllowSecondary = await settings.GetBoolAsync("AllowMultiRepPerArea", false);
        if (!CanEdit || edit is null) return;

        Edit = edit != 0 ? Areas.FirstOrDefault(a => a.Id == edit)
            : (Branches.FirstOrDefault(b => b.Id == branch) ?? Branches.FirstOrDefault()) is { } b0 ? new SalesArea { Branch = b0, BranchId = b0.Id } : null;
        if (Edit is null) return;

        var taken = Areas.Where(a => a.Id != Edit.Id && a.BranchId == Edit.BranchId && a.IsActive)
            .SelectMany(a => a.Communes.Select(c => (c.CommuneId, a.Name))).ToDictionary(x => x.CommuneId, x => x.Name);
        Communes = (await db.Communes.AsNoTracking().Where(c => c.ProvinceId == Edit.Branch.ProvinceId).OrderBy(c => c.Name).ToListAsync())
            .Select(c => new CommuneOption(c.Id, c.Name, c.SearchText, taken.GetValueOrDefault(c.Id))).ToList();
        Reps = await scope.Users(s).AsNoTracking()
            .Where(u => u.BranchId == Edit.BranchId && (u.Status == AccountStatus.Active || u.Status == AccountStatus.PendingHandover)).OrderBy(u => u.FullName).ToListAsync();
    }
}
