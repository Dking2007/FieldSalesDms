using FieldSalesDms.Web.Domain;
using FieldSalesDms.Web.Services;
using FieldSalesDms.Web.Services.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;

namespace FieldSalesDms.Web.Pages.Admin.Outlets;

/// <summary>A27 danh sách vòng đời: phễu (bấm = lọc), bảng 25 dòng, bấm dòng mở bảng xem nhanh bên phải.</summary>
[HasPermission(Perm.CatalogView)]
public class ListModel(OutletProfileService profiles, ScopeService scope) : PageModel
{
    public OutletListFilter F { get; private set; } = new();
    public IReadOnlyDictionary<LifecycleStage, int> Funnel { get; private set; } = null!;
    public PagedList<OutletListRow> Rows { get; private set; } = null!;
    public List<AppUser> Reps { get; private set; } = [];
    public List<SalesArea> Areas { get; private set; } = [];
    public IReadOnlyList<NavMenu.Item> Tabs { get; private set; } = [];

    public async Task OnGetAsync([FromQuery] OutletListFilter f)
    {
        var s = await scope.CurrentAsync();
        F = f;
        Tabs = NavMenu.OutletTabsFor(s.Perms);
        Funnel = await profiles.FunnelAsync(s, f);
        Rows = await profiles.ListAsync(s, f);
        Reps = await scope.Reps(s).AsNoTracking().OrderBy(u => u.FullName).ToListAsync();
        Areas = await scope.SalesAreas(s).AsNoTracking().Where(a => a.IsActive).OrderBy(a => a.Name).ToListAsync();
    }

    public async Task<IActionResult> OnGetPeekAsync(int id) =>
        await profiles.GetAsync(await scope.CurrentAsync(), id) is { } p ? Partial("_Peek", p) : NotFound();

    /// <summary>Địa chỉ danh sách với bộ lọc hiện tại, đổi giai đoạn (về trang 1).</summary>
    public string StageUrl(LifecycleStage? stage)
    {
        var q = Request.Query.Where(x => x.Key is not ("Stage" or "P" or "p")).ToDictionary(x => x.Key, x => (string?)x.Value.ToString());
        if (stage is { } st) q["Stage"] = st.ToString();
        return Microsoft.AspNetCore.WebUtilities.QueryHelpers.AddQueryString("/admin/diem-ban/danh-sach", q);
    }
}
