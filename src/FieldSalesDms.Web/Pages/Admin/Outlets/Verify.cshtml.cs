using FieldSalesDms.Web.Domain;
using FieldSalesDms.Web.Services;
using FieldSalesDms.Web.Services.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;

namespace FieldSalesDms.Web.Pages.Admin.Outlets;

/// <summary>A19 Chờ xác minh (BR-57): ảnh và vị trí điểm mới cạnh điểm có thể trùng; Xác minh hoặc Gộp hai điểm.</summary>
[HasPermission(Perm.OutletsVerify)]
public class VerifyModel(OutletVerificationService verify, ScopeService scope) : PageModel
{
    public IReadOnlyList<UnverifiedOutlet> Rows { get; private set; } = [];
    public UnverifiedOutlet? Current { get; private set; }
    public IReadOnlyList<NavMenu.Item> Tabs { get; private set; } = [];
    public string? Error { get; private set; }
    public string? Done { get; private set; }
    /// <summary>Lọc phân hiệu: chưa chọn thì phân hiệu được giao của Giám sát (BR-51).</summary>
    [BindProperty(SupportsGet = true, Name = "phanHieu")] public int? BranchId { get; set; }
    public List<(int Id, string Name)> Branches { get; private set; } = [];

    public async Task OnGetAsync(int? id) => await LoadAsync(await scope.CurrentAsync(), id);

    public async Task<IActionResult> OnPostVerifyAsync(int id)
    {
        var s = await scope.CurrentAsync();
        return await After(s, await verify.VerifyAsync(s, id), "Đã xác minh điểm bán.", id);
    }

    public async Task<IActionResult> OnPostMergeAsync(int sourceId, int targetId, string? reason)
    {
        var s = await scope.CurrentAsync();
        return await After(s, await verify.MergeAsync(s, sourceId, targetId, reason), "Đã gộp hai điểm bán. Phiếu đơn và kế hoạch chuyển sang điểm giữ lại.", sourceId);
    }

    private async Task<IActionResult> After(UserScope s, string? error, string message, int id)
    {
        if (error is null && Request.Headers["HX-Request"] != "true") return this.Saved(message);
        await LoadAsync(s, error is null ? null : id);
        (Error, Done) = (error, error is null ? message : null);
        return Page();
    }

    private async Task LoadAsync(UserScope s, int? id)
    {
        Tabs = NavMenu.OutletTabsFor(s.Perms);
        BranchId = BranchFilter.Resolve(Request, "phanHieu", BranchId, s);
        Branches = (await scope.Branches(s).AsNoTracking().Where(b => b.IsActive).OrderBy(b => b.Name).Select(b => new { b.Id, b.Name }).ToListAsync()).Select(b => (b.Id, b.Name)).ToList();
        Rows = await verify.ListUnverifiedAsync(s.OnlyBranch(BranchId));
        Current = (id is { } i ? Rows.FirstOrDefault(r => r.Id == i) : null) ?? Rows.FirstOrDefault();
    }
}
