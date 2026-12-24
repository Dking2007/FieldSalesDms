using FieldSalesDms.Web.Data;
using FieldSalesDms.Web.Domain;
using FieldSalesDms.Web.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace FieldSalesDms.Web.Pages.Admin.Catalog;

public class BranchesModel(AppDbContext db, CatalogService catalog, ScopeService scope, PermissionService perms) : CatalogPageModel(perms)
{
    public List<BranchRow> Rows { get; private set; } = [];
    public List<Province> Provinces { get; private set; } = [];
    /// <summary>Dòng đang sửa; 0 là dòng thêm mới.</summary>
    public int? Edit { get; private set; }
    [BindProperty] public BranchInput? Input { get; set; }

    public Task OnGetAsync(int? edit) => LoadAsync(edit);

    public async Task<IActionResult> OnPostSaveAsync()
    {
        if (ModelState.IsValid && this.Check(await catalog.SaveBranchAsync(await scope.CurrentAsync(), Input!))) return this.Saved("Đã lưu phân hiệu.");
        await LoadAsync(Input!.Id ?? 0);
        return Page();
    }

    private async Task LoadAsync(int? edit)
    {
        Edit = CanEdit ? edit : null;
        Rows = await catalog.BranchRowsAsync(await scope.CurrentAsync());
        Provinces = await db.Provinces.AsNoTracking().OrderBy(p => p.Name).ToListAsync();
    }
}
