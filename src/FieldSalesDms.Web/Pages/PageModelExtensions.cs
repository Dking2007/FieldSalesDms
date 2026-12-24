using FieldSalesDms.Web.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace FieldSalesDms.Web.Pages;

public static class PageModelExtensions
{
    /// <summary>Đưa lỗi của service vào đúng ô (BR-97). Lỗi chung (khóa rỗng) hiện ở asp-validation-summary.</summary>
    public static bool Check<T>(this PageModel page, ServiceResult<T> result, string prefix = "Input")
    {
        foreach (var (field, message) in result.Errors)
            page.ModelState.AddModelError(field == "" || prefix == "" ? field : $"{prefix}.{field}", message);
        return result.Ok;
    }

    /// <summary>Quay lại trang (GET) kèm câu báo đã lưu, để tải lại không gửi form lần nữa.</summary>
    public static RedirectToPageResult Saved(this PageModel page, string message, string? pageName = null, object? routeValues = null)
    {
        page.TempData["Ok"] = message;
        return page.RedirectToPage(pageName, routeValues);
    }

    /// <summary>Trả lời htmx kèm thông báo nhỏ góc dưới phải (site.js nghe sự kiện bs-toast). JSON mặc định mã hóa chữ có dấu thành \uXXXX nên header chỉ có ký tự ASCII.</summary>
    public static void Toast(this PageModel page, string message) =>
        page.Response.Headers["HX-Trigger"] = System.Text.Json.JsonSerializer.Serialize(new Dictionary<string, string> { ["bs-toast"] = message });
}
