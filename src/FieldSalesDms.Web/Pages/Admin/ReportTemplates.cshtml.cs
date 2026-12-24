using FieldSalesDms.Web.Domain;
using FieldSalesDms.Web.Services;
using FieldSalesDms.Web.Services.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace FieldSalesDms.Web.Pages.Admin;

/// <summary>Tab "Mẫu báo cáo" của A13: Trưởng phòng và Tổng hợp sửa chữ đầu trang, ô ký, cột tùy chọn (câu hỏi mở 6 của M8).</summary>
[HasPermission(Perm.ReportTemplatesEdit)]
public class ReportTemplatesModel(ReportTemplateService templates) : PageModel
{
    public List<ReportTemplateDefinition> Items { get; private set; } = [];
    public string? Saved { get; private set; }
    public string? Error { get; private set; }
    public string? ErrorKind { get; private set; }

    public async Task OnGetAsync() => Items = await templates.ListAsync();

    public async Task<IActionResult> OnPostSaveAsync(string kind, string title, string orientation, string? left, string? right, string? signatures,
        bool showVisitCount, bool showOffDays, bool showAmount, string? reason)
    {
        var current = (await templates.ListAsync()).FirstOrDefault(t => t.Kind == kind);
        if (current is null) return NotFound();
        var err = await templates.SaveAsync(current with
        {
            Title = title?.Trim() ?? "", Orientation = orientation, LeftHeader = Lines(left), RightHeader = Lines(right), Signatures = Lines(signatures),
            ShowVisitCount = showVisitCount, ShowOffDays = showOffDays, ShowAmount = showAmount,
        }, reason);
        return await Done(kind, err);
    }

    public async Task<IActionResult> OnPostResetAsync(string kind) => await Done(kind, await templates.ResetAsync(kind));

    private async Task<IActionResult> Done(string kind, string? err)
    {
        Error = err; ErrorKind = err is null ? null : kind; Saved = err is null ? kind : null;
        Items = await templates.ListAsync();
        return Page();
    }

    private static List<string> Lines(string? text) =>
        (text ?? "").Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries).ToList();
}
