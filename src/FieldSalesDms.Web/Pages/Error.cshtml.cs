using System.Diagnostics;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace FieldSalesDms.Web.Pages;

/// <summary>Trang lỗi chung (security.md): không hiện chi tiết lỗi, chỉ mã tra cứu để đối chiếu với log.</summary>
[ResponseCache(Duration = 0, Location = ResponseCacheLocation.None, NoStore = true)]
[IgnoreAntiforgeryToken]
public class ErrorModel : PageModel
{
    public string? RequestId { get; set; }
    public string Title { get; private set; } = "Có lỗi xảy ra";
    public string Hint { get; private set; } = "Thử lại sau ít phút. Nếu vẫn lỗi, báo Trưởng phòng kèm mã dưới đây.";

    public bool ShowRequestId => !string.IsNullOrEmpty(RequestId);

    public void OnGet() => Fill();

    /// <summary>Lỗi của một lần gửi form cũng chạy lại trang này bằng POST.</summary>
    public void OnPost() => Fill();

    private void Fill()
    {
        switch (Response.StatusCode)
        {
            case StatusCodes.Status404NotFound:
                (Title, Hint) = ("Không tìm thấy trang", "Đường dẫn không đúng hoặc nội dung đã bị xóa.");
                return;
            case StatusCodes.Status403Forbidden:
                (Title, Hint) = ("Không có quyền", "Tài khoản của bạn không được mở trang này.");
                return;
            case StatusCodes.Status429TooManyRequests:
                (Title, Hint) = ("Thao tác quá nhanh", "Chờ một phút rồi thử lại.");
                return;
            case StatusCodes.Status400BadRequest:
                (Title, Hint) = ("Yêu cầu không hợp lệ", "Tải lại trang rồi thử lại.");
                return;
        }
        RequestId = Activity.Current?.Id ?? HttpContext.TraceIdentifier;
    }
}
