using FieldSalesDms.Web.Domain;
using FieldSalesDms.Web.Services;
using FieldSalesDms.Web.Services.Authorization;
using FieldSalesDms.Web.Services.Insights;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace FieldSalesDms.Web.Pages.Admin.Analysis;

/// <summary>A39 Phân tích và dẫn chứng (BR-196, BR-197): mở đầu mục Báo cáo của Trưởng phòng. Giám sát không có quyền Thị trường nên không thấy tab này.</summary>
[HasPermission(Perm.MarketView)]
public class IndexModel(AnalysisService analysis, ScopeService scope) : PageModel
{
    public const string Route = "/admin/bao-cao/phan-tich";

    [BindProperty(SupportsGet = true, Name = "ky")] public string? Ky { get; set; }
    [BindProperty(SupportsGet = true, Name = "nhom")] public string? GroupBy { get; set; }
    public AnalysisView View { get; private set; } = null!;

    public async Task OnGetAsync(CancellationToken ct)
    {
        View = await analysis.GetAsync(await scope.CurrentAsync(), Ky, GroupBy, ct);
        ViewData[PageChrome.SubNav] = NavMenu.ReportTabsFor(User);
    }

    public async Task<IActionResult> OnGetExcelAsync(CancellationToken ct)
    {
        var v = await analysis.GetAsync(await scope.CurrentAsync(), Ky, GroupBy, ct);
        var rows = v.Headlines.Select(h => new object?[] { "Số chính", h.Label, $"{h.Value} {h.Unit}".Trim(), h.Delta is { } d ? $"{d:+0.#;-0.#;0}{(h.IsPoints ? " điểm" : "%")} so {h.Versus}" : null })
            .Concat(v.Findings.SelectMany(f => f.Evidence.Select(e => new object?[] { KindName(f.Kind), f.Title, $"{e.Label}: {e.Value}", f.Action })));
        return File(ExcelExportService.Table("Phân tích", ["Loại", "Nội dung", "Con số", "Thay đổi hoặc việc nên làm"], rows), ExcelStyle.ContentType, $"PhanTich_{v.From:yyyy-MM-dd}_{v.Through:yyyy-MM-dd}.xlsx");
    }

    public async Task<IActionResult> OnPostHideAsync(string? khoa, string? ten)
    {
        await analysis.HideAsync(await scope.CurrentAsync(), khoa ?? "", ten ?? "");
        return Redirect(Link());
    }

    public async Task<IActionResult> OnPostShowAsync()
    {
        await analysis.ShowAllAsync(await scope.CurrentAsync());
        return Redirect(Link());
    }

    public string Link(string? ky = null, string? nhom = null, string? handler = null) =>
        $"{Route}?ky={Pick(ky ?? Ky, "thang", "quy", "nam")}&nhom={Pick(nhom ?? GroupBy, "loai", "tinh")}" + (handler is null ? "" : "&handler=" + handler);

    private static string Pick(string? value, params string[] allowed) => allowed.Contains(value) ? value! : allowed[0];

    public static string KindName(FindingKind k) => k switch { FindingKind.Risk => "Rủi ro", FindingKind.Opportunity => "Cơ hội", FindingKind.Trend => "Xu hướng", _ => "Chuỗi hàng" };
}
