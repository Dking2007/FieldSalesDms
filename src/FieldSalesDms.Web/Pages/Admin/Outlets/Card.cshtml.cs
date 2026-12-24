using FieldSalesDms.Web.Domain;
using FieldSalesDms.Web.Services;
using FieldSalesDms.Web.Services.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace FieldSalesDms.Web.Pages.Admin.Outlets;

/// <summary>Thẻ điểm bán (BR-105) dạng partial: nhỏ khi rê chuột, đầy đủ (full=true) khi bấm, có "Mở hồ sơ" và "Gọi". Ngoài phạm vi → 404.</summary>
[HasPermission(Perm.CatalogView)]
public class CardModel(OutletMapService map, ScopeService scope) : PageModel
{
    public OutletCard Card { get; private set; } = null!;
    public bool Full { get; private set; }

    public async Task<IActionResult> OnGetAsync(int id, bool full = false)
    {
        if (await map.GetCardAsync(await scope.CurrentAsync(), id) is not { } c) return NotFound();
        (Card, Full) = (c, full);
        return Partial("_Card", this);
    }
}
