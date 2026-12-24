using FieldSalesDms.Web.Domain;
using FieldSalesDms.Web.Services;
using FieldSalesDms.Web.Services.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;

namespace FieldSalesDms.Web.Pages.Admin.Sessions;

/// <summary>
/// Màn Phiên tháng (screens.md mục E, BR-171..177): cây Năm → Quý → Tháng → Tuần bên trái. Tháng: vòng đời 4 bước, 4 ô số, hướng xử lý,
/// "Vừa nhận hàng" tự cập nhật, bảng hàng theo chuyên viên; tháng đã chốt thêm Tổng kết phiên. Năm: từng tháng so cùng kỳ.
/// Xem: Trưởng phòng, Giám sát (phân hiệu mình), Tổng hợp. Chuẩn bị, phát hành: quyền session.manage (mặc định Trưởng phòng).
/// </summary>
[HasPermission(Perm.ReportsView)]
public class IndexModel(MonthSessionService sessions, SessionStockService stock, SessionViewService views, ScopeService scope, LiveFeedService live, IClock clock) : PageModel
{
    public const int PageSize = 25;
    [BindProperty(SupportsGet = true)] public int? Year { get; set; }
    [BindProperty(SupportsGet = true)] public int? Month { get; set; }
    [BindProperty(SupportsGet = true, Name = "p")] public int PageNo { get; set; } = 1;
    [BindProperty(SupportsGet = true)] public string? Q { get; set; }

    public UserScope Scope { get; private set; } = null!;
    public DateOnly Today { get; private set; }
    public IReadOnlyList<SessionTreeYear> Tree { get; private set; } = [];
    public bool CanManage => Scope.Can(Perm.SessionManage);

    // Màn năm
    public SessionPeriodView? YearView { get; private set; }

    // Màn tháng
    public MonthSession? Session { get; private set; }
    public SessionSummary Summary { get; private set; } = null!;
    public IReadOnlyList<SessionLedgerRow> Ledger { get; private set; } = [];
    public int LedgerTotal { get; private set; }
    public int LedgerPages { get; private set; }
    public SessionReview? Review { get; private set; }
    public SessionReceiptBatch Receipts { get; private set; } = new([], 0);
    public Dictionary<int, string> BranchNames { get; private set; } = [];
    public Dictionary<int, string> ProductNames { get; private set; } = [];
    public bool OpeningProvisional { get; private set; }
    public int RefreshSeconds { get; private set; }
    public (int Year, int Month)? NextToPrepare { get; private set; }
    public IReadOnlyList<(int Week, DateOnly From, DateOnly To)> Weeks { get; private set; } = [];

    public bool IsYear => Year is not null && Month is null;
    public int Y => Year ?? Today.Year;
    public int M => Month ?? Today.Month;

    public async Task<IActionResult> OnGetAsync()
    {
        Scope = await scope.CurrentAsync();
        if (Scope.IsRep) return Forbid();
        Today = clock.BusinessDate(clock.UtcNow);
        var current = await sessions.EnsureCurrentAsync();
        if (Year is null) (Year, Month) = (current.Year, current.Month);
        if (Year is < 2000 or > 2100 || Month is < 1 or > 12) return NotFound();
        Tree = await views.TreeAsync(Scope, Y, IsYear ? null : M);
        if (IsYear)
        {
            YearView = await views.YearAsync(Scope, Y);
            return Page();
        }

        Session = await sessions.GetAsync(Y, M);
        var asOf = Today > MonthClose.LastDay(Y, M) ? MonthClose.LastDay(Y, M) : Today;
        Summary = await stock.SummaryAsync(Scope, Y, M, asOf);
        OpeningProvisional = await stock.OpeningIsProvisionalAsync(Y, M);
        Weeks = SessionViewService.WeeksOf(Y, M);
        if (Session is not null)
        {
            Review = MonthSessionService.ReadReview(Session);
            var branchIds = Session.Directives.Where(d => d.OwnerBranchId != null).Select(d => d.OwnerBranchId!.Value).ToList();
            BranchNames = await scope.Branches(UserScope.System).Where(b => branchIds.Contains(b.Id)).ToDictionaryAsync(b => b.Id, b => b.Name);
            ProductNames = await sessions.ProductNamesAsync(Session.Directives);
            if (Today >= Session.FirstDay)
            {
                var all = await stock.LedgerAsync(Scope, Session.Id, asOf);
                if (!string.IsNullOrWhiteSpace(Q))
                {
                    var key = TextSearch.Fold(Q);
                    all = all.Where(r => TextSearch.Fold(r.RepName).Contains(key) || TextSearch.Fold(r.Branch).Contains(key)).ToList();
                }
                LedgerTotal = all.Count;
                LedgerPages = Math.Max(1, (all.Count + PageSize - 1) / PageSize);
                PageNo = Math.Clamp(PageNo, 1, LedgerPages);
                Ledger = all.Skip((PageNo - 1) * PageSize).Take(PageSize).ToList();
            }
        }
        Receipts = await stock.ReceiptsAsync(Scope, Y, M, 0);
        RefreshSeconds = await live.RefreshSecondsAsync();
        if (CanManage && (Y, M) == (current.Year, current.Month)) NextToPrepare = MonthSessionService.Next(Y, M);
        return Page();
    }

    /// <summary>"Vừa nhận hàng" cho htmx: phiếu nhận của tháng sau con trỏ after (ticks giờ máy chủ nhận), mới nhất trước.</summary>
    public async Task<IActionResult> OnGetReceiptsAsync(long after = 0)
    {
        var s = await scope.CurrentAsync();
        if (s.IsRep || Year is null || Month is null) return Forbid();
        RefreshSeconds = await live.RefreshSecondsAsync();
        return Partial("_SessionReceipts", (Year.Value, Month.Value, await stock.ReceiptsAsync(s, Year.Value, Month.Value, after), RefreshSeconds));
    }

    /// <summary>Tạo phiên tháng kế tiếp ở Chuẩn bị rồi mở trình chuẩn bị (BR-178).</summary>
    public async Task<IActionResult> OnPostPrepareAsync()
    {
        var s = await scope.CurrentAsync();
        if (!s.Can(Perm.SessionManage)) return Forbid();
        var next = await sessions.CreateNextAsync(s);
        return Redirect($"/admin/phien-thang/{next.Year}/{next.Month}/chuan-bi");
    }

    public string OwnerOf(SessionDirective d) => MonthSessionService.OwnerLabel(d.OwnerRole, d.OwnerBranchId is { } b ? BranchNames.GetValueOrDefault(b) : null);

    public string MetricOf(SessionDirective d) =>
        DirectiveMetrics.Label(d.Metric, DirectiveMetrics.Parse(d.Metric)?.ProductId is { } p ? ProductNames.GetValueOrDefault(p) : null);
}
