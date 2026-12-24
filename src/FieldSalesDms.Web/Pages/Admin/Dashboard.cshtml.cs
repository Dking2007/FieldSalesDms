using FieldSalesDms.Web.Domain;
using FieldSalesDms.Web.Services;
using FieldSalesDms.Web.Services.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;

namespace FieldSalesDms.Web.Pages.Admin;

/// <summary>A1 Tổng quan (tab của Điều hành): ô số, nhịp tháng, bảng phân hiệu, xu hướng 12 tuần, cảnh báo, khối KPI khi được xem điểm.</summary>
[HasPermission(Perm.ReportsView)]
public class DashboardModel(DashboardService dashboard, ScopeService scope, IClock clock) : PageModel
{
    [BindProperty(SupportsGet = true, Name = "ky")] public string? Ky { get; set; }
    [BindProperty(SupportsGet = true, Name = "ngay")] public string? Ngay { get; set; }
    /// <summary>Lọc phân hiệu: chưa chọn thì phân hiệu được giao của Giám sát (BR-51).</summary>
    [BindProperty(SupportsGet = true, Name = "ph")] public int? BranchId { get; set; }
    public List<(int Id, string Name)> Branches { get; private set; } = [];

    public DashboardView View { get; private set; } = null!;
    public bool CanTrend { get; private set; }

    public async Task OnGetAsync()
    {
        var s = await scope.CurrentAsync();
        var today = clock.BusinessDate(clock.UtcNow);
        var p = Period.Parse(Ky, Ngay, today);
        BranchId = BranchFilter.Resolve(Request, "ph", BranchId, s);
        Branches = (await scope.Branches(s).AsNoTracking().Where(b => b.IsActive).OrderBy(b => b.Name).Select(b => new { b.Id, b.Name }).ToListAsync()).Select(b => (b.Id, b.Name)).ToList();
        View = await dashboard.GetAsync(s.OnlyBranch(BranchId), p, today);
        CanTrend = s.Can(Perm.TrendView);
        ViewData[PageChrome.Period] = p;
        ViewData[PageChrome.SubNav] = OperationsTabs(s);
    }

    /// <summary>Tab Điều hành: Bản đồ (chỉ Trưởng phòng có ở trang chủ), Tổng quan, Trực tiếp (quyền map.live).</summary>
    public static IReadOnlyList<NavMenu.Item> OperationsTabs(UserScope s) =>
        NavMenu.OperationsTabs.Where(i => (i.Href != "/admin" || s.Role == AppRoles.Admin) && (i.Perm is null || s.Can(i.Perm))).ToList();
}
