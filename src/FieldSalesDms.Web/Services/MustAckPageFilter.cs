using FieldSalesDms.Web.Domain;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;

namespace FieldSalesDms.Web.Services;

/// <summary>
/// Còn thông báo bắt buộc chưa bấm "Đã hiểu" thì mọi trang khu /field mở thẳng (GET, không phải htmx) chuyển sang màn xác nhận (BR-81).
/// POST, htmx và API /field/api (gửi phiếu chờ, BR-185) đi qua bình thường; màn xác nhận và màn giải thích vị trí không bị chuyển, để không vòng lặp.
/// </summary>
public sealed class MustAckPageFilter(AnnouncementService notices, ScopeService scope) : IAsyncPageFilter
{
    public const string Path = "/field/thong-bao/bat-buoc";

    public Task OnPageHandlerSelectionAsync(PageHandlerSelectedContext context) => Task.CompletedTask;

    public async Task OnPageHandlerExecutionAsync(PageHandlerExecutingContext context, PageHandlerExecutionDelegate next)
    {
        var req = context.HttpContext.Request;
        if (context.HttpContext.User.IsInRole(AppRoles.Rep) && HttpMethods.IsGet(req.Method) && !req.Headers.ContainsKey("HX-Request")
            && !req.Path.StartsWithSegments(Path) && !req.Path.StartsWithSegments(LocationNoticeFilter.Path)
            && await notices.HasPendingAckAsync(await scope.CurrentAsync()))
        {
            context.Result = new RedirectResult(Path);
            return;
        }
        await next();
    }
}
