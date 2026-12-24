using FieldSalesDms.Web.Domain;
using FieldSalesDms.Web.Services;
using FieldSalesDms.Web.Services.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace FieldSalesDms.Web.Pages.Admin.Outlets;

/// <summary>Bảng tin "Điểm mới" (BR-106), htmx hỏi mỗi 60 giây với con trỏ after (ticks giờ máy chủ). Không có gì mới → 204, htmx không thay gì.</summary>
[HasPermission(Perm.CatalogView)]
public class FeedModel(OutletMapService map, ScopeService scope) : PageModel
{
    public FeedPage Items { get; private set; } = null!;

    public async Task<IActionResult> OnGetAsync(long after)
    {
        Items = await map.GetFeedAsync(await scope.CurrentAsync(), after);
        if (after > 0 && Items.Items.Count == 0) return new NoContentResult();
        return Partial("_FeedPoll", this);
    }
}
