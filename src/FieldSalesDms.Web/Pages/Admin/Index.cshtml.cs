using FieldSalesDms.Web.Data;
using FieldSalesDms.Web.Domain;
using FieldSalesDms.Web.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;

namespace FieldSalesDms.Web.Pages.Admin;

/// <summary>Trang chủ văn phòng: Trưởng phòng thấy Điều hành cấp 1 (bản đồ Toàn phòng); Giám sát thấy "Việc cần làm hôm nay"; Bộ phận tổng hợp chuyển sang Hồ sơ cần xử lý.</summary>
public class IndexModel(PermissionService perms, ScopeService scope, TodoService todo, AppDbContext db, OperationsMap operations, DashboardService dashboard, IClock clock) : PageModel
{
    public IReadOnlyList<NavMenu.Item> Menu { get; private set; } = [];
    public IReadOnlyList<TodoGroup>? Todo { get; private set; }
    public string BranchText { get; private set; } = "";
    public WeekPlans? Plans { get; private set; }
    public bool CanVerify { get; private set; }
    public sealed record Shot(int VisitId, Guid PhotoId, string Outlet, string Rep, DateTime AtUtc, int Qty);
    /// <summary>Trưởng phòng: việc đáng chú ý và ảnh phiếu đơn mới nhất, dưới bản đồ.</summary>
    public IReadOnlyList<Alert> Alerts { get; private set; } = [];
    public IReadOnlyList<Shot> Shots { get; private set; } = [];
    /// <summary>Trưởng phòng: Điều hành cấp 1 (Toàn phòng).</summary>
    public OperationsMapModel? Map { get; private set; }
    [BindProperty(SupportsGet = true, Name = "ky")] public string? Ky { get; set; }
    [BindProperty(SupportsGet = true, Name = "ngay")] public string? Ngay { get; set; }
    [BindProperty(SupportsGet = true, Name = "to")] public string? ColorBy { get; set; }
    /// <summary>Lọc phân hiệu cho Việc cần làm: chưa chọn thì phân hiệu được giao, "Tất cả phân hiệu" là cả phòng (BR-51).</summary>
    [BindProperty(SupportsGet = true, Name = "ph")] public int? BranchId { get; set; }
    public List<(int Id, string Name)> Branches { get; private set; } = [];

    public async Task<IActionResult> OnGetMapAsync()
    {
        var s = await scope.CurrentAsync();
        if (s.Role != AppRoles.Admin) return NotFound();
        var m = await operations.BuildAsync(DrillLevel.Company, null, Ky, Ngay, ColorBy);
        return m is null ? NotFound() : new JsonResult(OperationsMap.Json(m));
    }

    public async Task<IActionResult> OnGetAsync()
    {
        var s = await scope.CurrentAsync();
        // Bộ phận tổng hợp vào thẳng Hồ sơ cần xử lý (navigation.md mục 2)
        if (s.Role == AppRoles.Analyst) return Redirect("/admin/ho-so");
        Menu = await perms.MenuAsync(User);
        if (s.Role == AppRoles.Admin)
        {
            Map = await operations.BuildAsync(DrillLevel.Company, null, Ky, Ngay, ColorBy);
            ViewData[PageChrome.Period] = Map!.Period;
            ViewData[PageChrome.SubNav] = DashboardModel.OperationsTabs(s);
            ViewData[PageChrome.Actions] = new List<(string Title, string Icon, string Href)> { ("Số liệu ngày", "cal", "/admin/so-lieu-ngay"), ("Trình chiếu TV", "tv", "/admin/truc-tiep/trinh-chieu") };
            Alerts = await dashboard.TopAlertsAsync(s, clock.BusinessDate(clock.UtcNow), 3);
            Shots = (await SalesQuery.ValidVisits(scope.ByRep(s, db.Visits)).AsNoTracking().Where(v => v.PhotoId != null).OrderByDescending(v => v.VisitedAtUtc).Take(6)
                .Select(v => new { v.Id, v.PhotoId, Outlet = v.Outlet.Name, Rep = v.Rep.FullName, v.VisitedAtUtc, Qty = v.Lines.Sum(l => l.Quantity) }).ToListAsync())
                .Select(v => new Shot(v.Id, v.PhotoId!.Value, v.Outlet, v.Rep, v.VisitedAtUtc, v.Qty)).ToList();
            return Page();
        }
        if (s.Role != AppRoles.Supervisor) return Page();
        BranchId = BranchFilter.Resolve(Request, "ph", BranchId, s);
        Branches = (await scope.Branches(s).AsNoTracking().Where(b => b.IsActive).OrderBy(b => b.Name).Select(b => new { b.Id, b.Name }).ToListAsync()).Select(b => (b.Id, b.Name)).ToList();
        if (BranchId is { } bid && Branches.All(b => b.Id != bid)) BranchId = null;
        Todo = await todo.ForSupervisorAsync(BranchId);
        CanVerify = s.Can(Perm.OutletsVerify);
        Plans = await todo.WeekPlansAsync(BranchId);
        // Giám sát có quyền bản đồ trực tiếp: lối vào màn Trực tiếp (BR-144)
        if (s.Can(Perm.MapLive)) ViewData[PageChrome.Actions] = new List<(string Title, string Icon, string Href)> { ("Bản đồ trực tiếp", "map", "/admin/truc-tiep") };
        // Giám sát xem cả phòng; phân hiệu được giao chỉ ghi kèm để biết bộ lọc chọn sẵn (BR-51)
        BranchText = s.AssignedBranchIds is { Count: > 0 } own
            ? "Toàn phòng, phụ trách phân hiệu " + string.Join(", ", await db.Branches.AsNoTracking().Where(b => own.Contains(b.Id)).OrderBy(b => b.Name).Select(b => b.Name).ToListAsync())
            : "Toàn phòng";
        int N(TodoKind k) => Todo.FirstOrDefault(g => g.Kind == k)?.Count ?? 0;
        string[] counts = [.. new[] { (N(TodoKind.AtRiskOutlets), "điểm sắp mất"), (N(TodoKind.UnverifiedOutlets), "điểm mới chờ xác minh"), (N(TodoKind.PlansNotSubmitted), "kế hoạch chưa trình") }
            .Where(x => x.Item1 > 0).Select(x => $"{x.Item1:N0} {x.Item2}")];
        BranchText += counts.Length > 0 ? $". Có {string.Join(", ", counts)}." : "";
        return Page();
    }
}
