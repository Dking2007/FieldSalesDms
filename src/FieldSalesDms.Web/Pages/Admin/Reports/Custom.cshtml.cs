using System.Globalization;
using FieldSalesDms.Web.Domain;
using FieldSalesDms.Web.Services;
using FieldSalesDms.Web.Services.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace FieldSalesDms.Web.Pages.Admin.Reports;

/// <summary>
/// A37 Báo cáo tùy chọn (BR-192): chọn từ ngày nào đến ngày nào (nút nhanh), xem theo, cột; xem trước (htmx), xuất Excel, lưu mẫu của tôi.
/// Ngày bắt đầu sau ngày kết thúc thì báo lỗi ngay dưới ô và không cho xuất (Export trả 400).
/// </summary>
[HasPermission(Perm.ReportsView)]
public class CustomModel(CustomReportService reports, ScopeService scope, IClock clock) : PageModel
{
    public const int PreviewRows = 200;

    [BindProperty(SupportsGet = true, Name = "tu")] public DateOnly? From { get; set; }
    [BindProperty(SupportsGet = true, Name = "den")] public DateOnly? To { get; set; }
    [BindProperty(SupportsGet = true, Name = "nhanh")] public QuickRange? Quick { get; set; }
    [BindProperty(SupportsGet = true, Name = "nhom")] public ReportGroupBy GroupBy { get; set; } = ReportGroupBy.Distributor;
    [BindProperty(SupportsGet = true, Name = "cot")] public List<ReportColumns> Cols { get; set; } = [];
    [BindProperty(SupportsGet = true, Name = "mau")] public int? TemplateId { get; set; }
    [BindProperty(SupportsGet = true, Name = "xem")] public bool Show { get; set; }

    public CustomReportResult? Result { get; private set; }
    public string? Error { get; private set; }
    public List<SavedReport> Templates { get; private set; } = [];
    public string? TemplateName { get; private set; }

    public static readonly ReportColumns[] DefaultColumns = [ReportColumns.CompanyShipped, ReportColumns.DistributorSold, ReportColumns.RepReceived, ReportColumns.RepSold];

    public async Task<IActionResult> OnGetAsync()
    {
        var s = await scope.CurrentAsync();
        Templates = await reports.ListTemplatesAsync(s);
        if (TemplateId is { } id && await reports.FindTemplateAsync(s, id) is { } t && CustomReportService.ReadDefinition(t) is { } d)
        {
            (Quick, From, To, GroupBy, Cols, TemplateName, Show) = (d.Quick, d.From, d.To, d.GroupBy, CustomReportService.AllColumns.Where(c => d.Columns.HasFlag(c)).ToList(), t.Name, true);
        }
        var request = Normalize();
        Show |= Quick is not null;
        if (Show) await RunAsync(s, request);
        else Error = CustomReportService.Validate(request) == DateRanges.StartAfterEnd ? DateRanges.StartAfterEnd : null;
        return Page();
    }

    /// <summary>Xem trước bằng htmx: chỉ trả phần bảng.</summary>
    public async Task<IActionResult> OnGetPreviewAsync()
    {
        var s = await scope.CurrentAsync();
        await RunAsync(s, Normalize());
        return Partial("_CustomPreview", this);
    }

    /// <summary>Xuất Excel đúng bảng đang chọn. Kiểm tra lại phía máy chủ: sai thì 400 kèm câu báo, không sinh file.</summary>
    public async Task<IActionResult> OnGetExportAsync()
    {
        var s = await scope.CurrentAsync();
        var request = Normalize();
        var (result, error) = await reports.RunAsync(s, request);
        if (result is null) return BadRequest(error ?? DateRanges.StartAfterEnd);
        return File(ExcelExportService.CustomReport(result), ExcelStyle.ContentType, $"BaoCaoTuyChon_{request.From:yyyyMMdd}_{request.To:yyyyMMdd}.xlsx");
    }

    public async Task<IActionResult> OnPostSaveTemplateAsync(string? name)
    {
        var s = await scope.CurrentAsync();
        var request = Normalize();
        if (CustomReportService.Validate(request) is { } invalid) { TempData["Error"] = invalid; return Redirect(Link()); }
        var def = new SavedReportDefinition(Quick, Quick is null ? request.From : null, Quick is null ? request.To : null, request.GroupBy, request.Columns);
        if (await reports.SaveTemplateAsync(s, name, def) is { } error) { TempData["Error"] = error; return Redirect(Link()); }
        TempData["Ok"] = $"Đã lưu mẫu \"{name!.Trim()}\".";
        return Redirect(Link());
    }

    private async Task RunAsync(UserScope s, CustomReportRequest request)
    {
        (Result, Error) = await reports.RunAsync(s, request);
    }

    /// <summary>Nút nhanh thắng ô ngày (cùng kỳ năm trước lùi đúng khoảng đang có trong ô); thiếu ngày thì lấy tháng này; thiếu cột thì lấy bốn số chuỗi hàng.</summary>
    private CustomReportRequest Normalize()
    {
        var today = clock.BusinessDate(clock.UtcNow);
        if (Quick is { } q) (From, To) = DateRanges.Resolve(q, today, From, To);
        From ??= new DateOnly(today.Year, today.Month, 1);
        To ??= today;
        if (Cols.Count == 0 && !Request.Query.ContainsKey("cot") && !Request.HasFormContentType) Cols = [.. DefaultColumns];
        return new CustomReportRequest(From.Value, To.Value, GroupBy, Cols.Aggregate(ReportColumns.None, (a, c) => a | c));
    }

    /// <summary>Đường dẫn giữ đủ lựa chọn hiện tại (không gồm nút nhanh vì ngày đã được tính ra).</summary>
    public string Link(bool show = true)
    {
        var q = new List<string> { $"tu={From:yyyy-MM-dd}", $"den={To:yyyy-MM-dd}", "nhom=" + GroupBy };
        q.AddRange(Cols.Where(c => c != ReportColumns.None).Select(c => "cot=" + c));
        if (show) q.Add("xem=true");
        return "/admin/bao-cao/tuy-chon?" + string.Join("&", q);
    }

    public string Describe(SavedReport t) => CustomReportService.ReadDefinition(t) is { } d
        ? $"{CustomReportService.GroupLabel(d.GroupBy)}, {(d.Quick is { } q ? CustomReportService.QuickLabel(q).ToLower(Vi) : $"{d.From:dd/MM/yyyy} – {d.To:dd/MM/yyyy}")}"
        : "";

    public static string Cell(decimal? v) => v is { } x ? x.ToString("N0", Vi) : "—";

    private static readonly CultureInfo Vi = CultureInfo.GetCultureInfo("vi-VN");
}
