using FieldSalesDms.Web.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace FieldSalesDms.Web.Pages.Photos;

/// <summary>Mở ảnh nghiệp vụ sau khi kiểm phạm vi. Không thấy hoặc không được xem đều là 404, để không lộ ảnh có tồn tại hay không.</summary>
public class ShowModel(PhotoService photos, ScopeService scope) : PageModel
{
    public async Task<IActionResult> OnGetAsync(Guid id)
    {
        if (await photos.OpenAsync(await scope.CurrentAsync(), id) is not { } found) return NotFound();
        Response.Headers.CacheControl = "private, max-age=86400";
        Response.Headers.XContentTypeOptions = "nosniff";
        return PhysicalFile(found.FullPath, found.Photo.ContentType);
    }

    /// <summary>/photos/{id}/thumb: ảnh nhỏ cho danh sách, cùng cách kiểm phạm vi.</summary>
    public async Task<IActionResult> OnGetThumbAsync(Guid id)
    {
        if (await photos.OpenThumbAsync(await scope.CurrentAsync(), id) is not { } found) return NotFound();
        Response.Headers.CacheControl = "private, max-age=86400";
        Response.Headers.XContentTypeOptions = "nosniff";
        return PhysicalFile(found.FullPath, found.ContentType);
    }
}
