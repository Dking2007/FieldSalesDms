using FieldSalesDms.Web.Domain;
using FieldSalesDms.Web.Services;
using FieldSalesDms.Web.Services.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace FieldSalesDms.Web.Pages.Admin;

/// <summary>
/// Lớp nền của mọi trang danh mục: xem cần catalog.view, mọi thao tác ghi cần catalog.edit (BR-54).
/// Razor Pages bỏ qua [Authorize] đặt trên từng handler, nên chặn ở đây cho tất cả handler.
/// </summary>
[HasPermission(Perm.CatalogView)]
public abstract class CatalogPageModel(PermissionService perms) : PageModel
{
    /// <summary>Hiện nút thêm, sửa.</summary>
    public bool CanEdit { get; private set; }

    public override async Task OnPageHandlerExecutionAsync(PageHandlerExecutingContext context, PageHandlerExecutionDelegate next)
    {
        CanEdit = await perms.HasAsync(User, Perm.CatalogEdit);
        if (!CanEdit && !HttpMethods.IsGet(Request.Method) && !HttpMethods.IsHead(Request.Method)) { context.Result = new ForbidResult(); return; }
        await next();
    }
}
