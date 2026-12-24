using FieldSalesDms.Web.Domain;
using FieldSalesDms.Web.Services;
using Microsoft.AspNetCore.Mvc;

namespace FieldSalesDms.Web.Pages.Admin;

public class CustomFieldsModel(CustomFieldService fields, ScopeService scope, PermissionService perms) : CatalogPageModel(perms)
{
    /// <summary>Đối tượng đang xem; trên địa chỉ dùng chữ tiếng Việt, không dùng tên trong mã.</summary>
    [BindProperty(SupportsGet = true, Name = "cho")] public string For { get; set; } = "diem-ban";
    public CustomFieldEntity Entity => For == "san-pham" ? CustomFieldEntity.Product : CustomFieldEntity.Outlet;

    public List<CustomFieldDefinition> Fields { get; private set; } = [];
    public IReadOnlyDictionary<string, int> Filled { get; private set; } = new Dictionary<string, int>();
    public CustomFieldDefinition? Edit { get; private set; }
    [BindProperty] public CustomFieldInput? Input { get; set; }

    public Task OnGetAsync(int? edit) => LoadAsync(edit);

    public async Task<IActionResult> OnPostSaveAsync()
    {
        if (ModelState.IsValid && this.Check(await fields.SaveAsync(await scope.CurrentAsync(), Input! with { EntityType = Entity })))
            return this.Saved("Đã lưu câu hỏi.", routeValues: new { cho = For });
        await LoadAsync(Input!.Id ?? 0);
        return Page();
    }

    private async Task LoadAsync(int? edit)
    {
        Fields = await fields.ListAsync(Entity);
        Filled = await fields.FillPercentAsync(Entity);
        if (CanEdit) Edit = edit == 0 ? new CustomFieldDefinition { EntityType = Entity, SortOrder = Fields.Count + 1 } : Fields.FirstOrDefault(f => f.Id == edit);
    }
}
