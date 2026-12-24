using System.Security.Claims;
using FieldSalesDms.Web.Data;
using FieldSalesDms.Web.Domain;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.EntityFrameworkCore;

namespace FieldSalesDms.Web.Services;

/// <summary>
/// Chuyên viên chưa bấm "Tôi đã hiểu" ở màn giải thích vị trí (hoặc nội dung đã đổi phiên bản) thì chưa vào được trang nào của khu /field (BR-208).
/// API /field/api không qua bộ lọc này (không phải trang).
/// </summary>
public sealed class LocationNoticeFilter(AppDbContext db, SettingService settings) : IAsyncPageFilter
{
    public const string Path = "/field/vi-tri";

    public Task OnPageHandlerSelectionAsync(PageHandlerSelectedContext context) => Task.CompletedTask;

    public async Task OnPageHandlerExecutionAsync(PageHandlerExecutingContext context, PageHandlerExecutionDelegate next)
    {
        var http = context.HttpContext;
        if (!http.User.IsInRole(AppRoles.Rep) || http.Request.Path.StartsWithSegments(Path)
            || !Guid.TryParse(http.User.FindFirstValue(ClaimTypes.NameIdentifier), out var userId))
        {
            await next();
            return;
        }
        var version = await settings.GetAsync("LocationNoticeVersion") ?? "1";
        var acked = await db.Users.Where(u => u.Id == userId).Select(u => u.LocationNoticeAckVersion).SingleOrDefaultAsync();
        if (acked == version)
        {
            await next();
            return;
        }
        var target = $"{Path}?return={Uri.EscapeDataString(http.Request.Path + http.Request.QueryString)}";
        if (http.Request.Headers.ContainsKey("HX-Request"))
        {
            http.Response.Headers["HX-Redirect"] = target;
            context.Result = new NoContentResult();
        }
        else context.Result = new RedirectResult(target);
    }
}
