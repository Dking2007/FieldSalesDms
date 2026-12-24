using FieldSalesDms.Web.Domain;
using FieldSalesDms.Web.Services;
using FieldSalesDms.Web.Services.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;

namespace FieldSalesDms.Web.Pages.Admin.Sessions;

/// <summary>
/// Trình chuẩn bị phiên 4 bước (BR-172): Nhìn lại · Hướng xử lý · Tham khảo (chỉ để tham khảo, không giao xuống, BR-114) · Phát hành.
/// Chỉ người có quyền session.manage (mặc định Trưởng phòng); Giám sát, Tổng hợp gửi form thì bị từ chối.
/// </summary>
[HasPermission(Perm.SessionManage)]
public class PrepareModel(MonthSessionService sessions, SessionViewService views, CoverageService coverage, ScopeService scope, IClock clock) : PageModel
{
    public static readonly string[] Steps = ["Nhìn lại", "Hướng xử lý", "Tham khảo", "Phát hành"];

    [BindProperty(SupportsGet = true)] public int Year { get; set; }
    [BindProperty(SupportsGet = true)] public int Month { get; set; }
    [BindProperty(SupportsGet = true, Name = "buoc")] public int Step { get; set; } = 1;

    public MonthSession Session { get; private set; } = null!;
    public PrepareLookBack? LookBack { get; private set; }
    public IReadOnlyList<PrepareReference> Reference { get; private set; } = [];
    public IReadOnlyList<(string Value, string Label)> MetricChoices { get; private set; } = [];
    public IReadOnlyList<(int Id, string Name)> Branches { get; private set; } = [];
    public Dictionary<int, string> ProductNames { get; private set; } = [];
    public string? Error { get; private set; }
    public bool Locked => Session.Status == SessionStatus.Closed;

    public async Task<IActionResult> OnGetAsync()
    {
        var s = await scope.CurrentAsync();
        if (!await LoadAsync(s)) return Redirect($"/admin/phien-thang/{Year}/{Month}");
        return Page();
    }

    private async Task<bool> LoadAsync(UserScope s)
    {
        Step = Math.Clamp(Step, 1, 4);
        var session = await sessions.GetAsync(Year, Month);
        if (session is null) return false;
        Session = session;
        ProductNames = await sessions.ProductNamesAsync(session.Directives);
        Branches = (await scope.Branches(s).AsNoTracking().OrderBy(b => b.Name).Select(b => new { b.Id, b.Name }).ToListAsync()).Select(b => (b.Id, b.Name)).ToList();
        if (Step == 1) LookBack = await views.LookBackAsync(s, Year, Month);
        if (Step == 2)
        {
            var news = await coverage.NewProductsAsync(clock.BusinessDate(clock.UtcNow));
            MetricChoices =
            [
                .. DirectiveMetrics.Kinds.Where(k => k.Kind != DirectiveMetric.NewProductCoveragePct).Select(k => (k.Kind.ToString(), k.Label)),
                .. news.Select(p => (DirectiveMetrics.Format(DirectiveMetric.NewProductCoveragePct, p.Id), $"Độ phủ {p.Name} (%)")),
                .. session.Directives.Select(d => d.Metric).Where(m => DirectiveMetrics.Parse(m)?.ProductId is { } pid && news.All(n => n.Id != pid))
                    .Select(m => (m, DirectiveMetrics.Label(m, ProductNames.GetValueOrDefault(DirectiveMetrics.Parse(m)!.Value.ProductId!.Value)))),
            ];
        }
        if (Step == 3) Reference = await views.ReferenceAsync(s, Year, Month);
        return true;
    }

    public async Task<IActionResult> OnPostDirectiveAsync(int? id, string? text, string? ownerRole, int? ownerBranchId, string? metric, string? targetValue, string? actualValue)
    {
        var s = await scope.CurrentAsync();
        var session = await sessions.GetAsync(Year, Month);
        if (session is null) return NotFound();
        var error = await sessions.SaveDirectiveAsync(s, session.Id, new DirectiveInput(id, text ?? "", ownerRole, ownerBranchId, metric ?? "", Number(targetValue), Number(actualValue)));
        if (error is null) return this.Saved("Đã lưu hướng xử lý.", null, new { year = Year, month = Month, buoc = 2 });
        Error = error;
        Step = 2;
        await LoadAsync(s);
        return Page();
    }

    public async Task<IActionResult> OnPostDeleteDirectiveAsync(int id)
    {
        var s = await scope.CurrentAsync();
        var error = await sessions.DeleteDirectiveAsync(s, id);
        if (error is null) return this.Saved("Đã bỏ hướng xử lý.", null, new { year = Year, month = Month, buoc = 2 });
        Error = error;
        Step = 2;
        if (!await LoadAsync(s)) return NotFound();
        return Page();
    }

    public async Task<IActionResult> OnPostPublishAsync()
    {
        var s = await scope.CurrentAsync();
        var session = await sessions.GetAsync(Year, Month);
        if (session is null) return NotFound();
        var error = await sessions.PublishAsync(s, session.Id);
        if (error is null) return this.Saved($"Đã phát hành phiên tháng {Month}/{Year}.", "/Admin/Sessions/Index", new { year = Year, month = Month });
        Error = error;
        Step = 4;
        await LoadAsync(s);
        return Page();
    }

    /// <summary>Ô số gửi từ input type=number luôn dùng dấu chấm thập phân; chấp nhận cả dấu phẩy. Không đọc theo kiểu số Việt Nam (dấu chấm là hàng nghìn).</summary>
    public static decimal? Number(string? text) =>
        decimal.TryParse(text?.Trim().Replace(',', '.'), System.Globalization.NumberStyles.Number, System.Globalization.CultureInfo.InvariantCulture, out var v) ? v : null;

    public string OwnerOf(SessionDirective d) =>
        MonthSessionService.OwnerLabel(d.OwnerRole, d.OwnerBranchId is { } b ? Branches.FirstOrDefault(x => x.Id == b).Name : null);

    public string MetricOf(SessionDirective d) =>
        DirectiveMetrics.Label(d.Metric, DirectiveMetrics.Parse(d.Metric)?.ProductId is { } p ? ProductNames.GetValueOrDefault(p) : null);
}
