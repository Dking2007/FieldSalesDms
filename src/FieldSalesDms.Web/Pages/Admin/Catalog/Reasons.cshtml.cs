using FieldSalesDms.Web.Domain;
using FieldSalesDms.Web.Services;
using Microsoft.AspNetCore.Mvc;

namespace FieldSalesDms.Web.Pages.Admin.Catalog;

public class ReasonsModel(CatalogService catalog, ScopeService scope, PermissionService perms) : CatalogPageModel(perms)
{
    public List<NoSaleReason> Rows { get; private set; } = [];
    /// <summary>Dòng đang sửa; 0 là dòng thêm mới.</summary>
    public int? Edit { get; private set; }
    [BindProperty] public ReasonInput? Input { get; set; }

    public Task OnGetAsync(int? edit) => LoadAsync(edit);

    public async Task<IActionResult> OnPostSaveAsync()
    {
        if (ModelState.IsValid && this.Check(await catalog.SaveReasonAsync(await scope.CurrentAsync(), Input!))) return this.Saved("Đã lưu lý do.");
        await LoadAsync(Input!.Id ?? 0);
        return Page();
    }

    private async Task LoadAsync(int? edit)
    {
        Edit = CanEdit ? edit : null;
        Rows = await catalog.ReasonsAsync();
    }
}
