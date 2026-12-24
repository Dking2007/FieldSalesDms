using FieldSalesDms.Web.Domain;
using FieldSalesDms.Web.Services;
using Microsoft.AspNetCore.Mvc;

namespace FieldSalesDms.Web.Pages.Admin.Catalog;

public class ProductEditModel(ProductService products, CustomFieldService fields, ScopeService scope, PermissionService perms) : CatalogPageModel(perms)
{
    public Product? Product { get; private set; }
    public CustomFieldForm Extra { get; private set; } = null!;
    [BindProperty] public ProductInput? Input { get; set; }

    public async Task<IActionResult> OnGetAsync(int? id)
    {
        if (!CanEdit) return Forbid();
        if (!await LoadAsync(id)) return NotFound();
        var p = Product;
        Input = p is null
            ? new(null, "", "", "", "", "bao", 10, 0, null, false, null, null, null, null, (await products.ListAsync(true)).Count + 1, null)
            : new(p.Id, p.Code, p.Name, p.ShortName, string.Join("\n", p.Aliases), p.Unit, p.PackSize, p.Price, null, p.ShowInReportAlways, p.LaunchDate, p.Description, p.SellingPoints,
                p.Status is ProductStatus.StopReceiving or ProductStatus.Discontinued ? p.Status : null, p.SortOrder, CustomFieldService.Parse(p.CustomFields));
        Extra = Extra with { Values = Input.CustomFields ?? [] };
        return Page();
    }

    public async Task<IActionResult> OnPostAsync(int? id, IFormFile? image)
    {
        var s = await scope.CurrentAsync();
        if (ModelState.IsValid)
        {
            var r = await products.SaveAsync(s, Input! with { Id = id });
            if (this.Check(r))
            {
                var error = image is null ? null : await products.SetImageAsync(s, r.Value, image.OpenReadStream());
                if (error is null) return this.Saved("Đã lưu sản phẩm.", "/Admin/Catalog/Products");
                // Thông tin đã lưu, chỉ ảnh hỏng: mở lại đúng sản phẩm đó để chọn ảnh khác
                id = r.Value;
                Input = Input with { Id = id };
                ModelState.AddModelError("image", error);
            }
        }
        if (!await LoadAsync(id)) return NotFound();
        Extra = Extra with { Values = Input!.CustomFields ?? [] };
        return Page();
    }

    private async Task<bool> LoadAsync(int? id)
    {
        Extra = new(await fields.ActiveAsync(CustomFieldEntity.Product), new Dictionary<string, string?>());
        if (id is null) return true;
        Product = await products.FindAsync(id.Value);
        return Product is not null;
    }
}
