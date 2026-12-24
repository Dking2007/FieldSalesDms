using FieldSalesDms.Web.Services;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace FieldSalesDms.Web.Pages.Field.Notices;

/// <summary>F10 Thông báo: thông báo đang hiện của phân hiệu mình, chưa đọc in đậm, lên đầu.</summary>
public class IndexModel(AnnouncementService notices, ScopeService scope) : PageModel
{
    public IReadOnlyList<NoticeForRep> Items { get; private set; } = [];

    public async Task OnGetAsync() => Items = await notices.ListForRepAsync(await scope.CurrentAsync());
}
