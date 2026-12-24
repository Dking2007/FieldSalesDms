using FieldSalesDms.Web.Services;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace FieldSalesDms.Web.Pages.Field.Products;

/// <summary>F11 Sản phẩm: sản phẩm đang bán, MỚI lên đầu, ảnh, giá, điểm nổi bật khi chào hàng (BR-84).</summary>
public class IndexModel(ProductService products, IClock clock) : PageModel
{
    public IReadOnlyList<FieldProduct> Items { get; private set; } = [];

    public async Task OnGetAsync() => Items = await products.ListForFieldAsync(clock.BusinessDate(clock.UtcNow));
}
