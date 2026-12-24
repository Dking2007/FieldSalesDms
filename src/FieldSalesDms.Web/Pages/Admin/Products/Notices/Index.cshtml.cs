using FieldSalesDms.Web.Domain;
using FieldSalesDms.Web.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace FieldSalesDms.Web.Pages.Admin.Products.Notices;

/// <summary>A17 Thông báo: danh sách thẻ (nháp, đang hiện, hết hạn) với số người đã xem / đã xác nhận. Người có quyền gửi thông báo mới thấy nút soạn; người có quyền xem báo cáo chỉ xem.</summary>
public class IndexModel(AnnouncementService notices, ScopeService scope) : PageModel
{
    [BindProperty(SupportsGet = true, Name = "luuTru")] public bool Archived { get; set; }
    public IReadOnlyList<AnnouncementRow> Rows { get; private set; } = [];
    public bool CanSend { get; private set; }
    /// <summary>Ai đã đọc / xác nhận, cho hàng ô chữ viết tắt trên thẻ (từ bảng đã xem của thông báo, chỉ vài thẻ đầu đang hiện).</summary>
    public Dictionary<int, IReadOnlyList<TrackRow>> Who { get; } = [];
    public const int WhoCards = 6;

    public async Task<IActionResult> OnGetAsync()
    {
        var s = await scope.CurrentAsync();
        if (!s.Can(Perm.AnnouncementsSend) && !s.Can(Perm.ReportsView)) return Forbid();
        CanSend = s.Can(Perm.AnnouncementsSend);
        Rows = await notices.ListForOfficeAsync(s, Archived);
        foreach (var n in Rows.Where(n => n.State != NoticeState.Draft).Take(WhoCards))
            if (await notices.GetTrackingAsync(s, n.Id) is { } t) Who[n.Id] = t.Rows;
        return Page();
    }

    public static string StateLabel(NoticeState st) => st switch
    {
        NoticeState.Draft => "Nháp",
        NoticeState.Scheduled => "Chờ đến giờ hiện",
        NoticeState.Live => "Đang hiện",
        NoticeState.Expired => "Hết hạn",
        _ => "Lưu trữ",
    };
}
