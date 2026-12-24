using FieldSalesDms.Web.Domain;
using FieldSalesDms.Web.Services;
using Microsoft.AspNetCore.Mvc;

namespace FieldSalesDms.Web.Pages.Admin.Catalog;

public class ProductsModel(ProductService products, ScopeService scope, PermissionService perms) : CatalogPageModel(perms)
{
    public List<Product> Rows { get; private set; } = [];
    /// <summary>Sản phẩm đang sửa giá ngay trên bảng.</summary>
    public int? PriceOf { get; private set; }
    public decimal? NewPrice { get; private set; }
    public string? PriceReason { get; private set; }

    public Task OnGetAsync(int? gia) => LoadAsync(gia);

    public async Task<IActionResult> OnPostPriceAsync(int id, decimal? price, string? reason)
    {
        if (ModelState.IsValid)
        {
            var error = price is null ? "Nhập giá mới." : await products.UpdatePriceAsync(await scope.CurrentAsync(), id, price.Value, reason);
            if (error is null) return this.Saved("Đã đổi giá.");
            ModelState.AddModelError("price", error);
        }
        (NewPrice, PriceReason) = (price, reason);
        await LoadAsync(id);
        return Page();
    }

    private async Task LoadAsync(int? priceOf)
    {
        PriceOf = CanEdit ? priceOf : null;
        Rows = await products.ListAsync(includeDiscontinued: true);
    }
}
