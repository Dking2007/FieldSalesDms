using FieldSalesDms.Web.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace FieldSalesDms.Web.Pages.Admin;

/// <summary>Kết quả ô tìm nhanh ở thanh trên (Ctrl K). htmx gọi khi gõ; trả về đoạn danh sách, không phải trang riêng.</summary>
public class SearchModel(QuickSearchService search, ScopeService scope, PermissionService perms, BellService bell) : PageModel
{
    [BindProperty(SupportsGet = true, Name = "q")] public string? Q { get; set; }
    public IReadOnlyList<QuickGroup> Groups { get; private set; } = [];

    public async Task<IActionResult> OnGetAsync()
    {
        var s = await scope.CurrentAsync();
        Groups = await search.SearchAsync(s, Q, await perms.MenuAsync(User));
        return Partial("_SearchResults", this);
    }

    /// <summary>Danh sách trong chuông thanh trên (BellService, giữ 60 giây).</summary>
    public async Task<IActionResult> OnGetBellAsync() => Partial("_BellList", await bell.ForCurrentUserAsync());
}
