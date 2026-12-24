using FieldSalesDms.Web.Data.Seed;
using FieldSalesDms.Web.Domain;
using FieldSalesDms.Web.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace FieldSalesDms.Web.Pages.Admin.CuoiThang;

/// <summary>
/// Báo cáo theo mẫu giấy (A28, BR-150, 151, 154, 155): chọn chuyên viên × tháng, xem trước hai mẫu, sửa tối đa 3 dòng nhận xét, xuất Excel hoặc in,
/// tải ảnh bản có dấu. Tổng hợp, Trưởng phòng, Giám sát (phân hiệu mình) làm được; chuyên viên không vào.
/// </summary>
public class MauGiayModel(ReportService reports, ScopeService scope, IClock clock) : PageModel
{
    [BindProperty(SupportsGet = true, Name = "thang")] public string? MonthText { get; set; }
    [BindProperty(SupportsGet = true, Name = "nguoi")] public Guid? RepId { get; set; }

    public MonthEndNav Nav { get; private set; } = null!;
    public IReadOnlyList<SignedStatusRow> Reps { get; private set; } = [];
    public SignedStatusRow? Current { get; private set; }
    public PaperSalesReport? Sales { get; private set; }
    public PaperCustomerList? Customers { get; private set; }
    /// <summary>Đầu trang, tiêu đề, ô ký của hai mẫu (Mẫu báo cáo), để bản xem trên màn giống bản in và file Excel.</summary>
    public ReportTemplateDefinition SalesTemplate { get; private set; } = DefaultReportTemplates.MonthlySales;
    public ReportTemplateDefinition CustomersTemplate { get; private set; } = DefaultReportTemplates.CustomerList;
    public string? Error { get; private set; }

    private static bool CanUse(UserScope s) => !s.IsRep && s.Can(Perm.ReportsView);

    public async Task<IActionResult> OnGetAsync()
    {
        var s = await scope.CurrentAsync();
        if (!CanUse(s)) return Forbid();
        return await LoadAsync(s) ? Page() : NotFound();
    }

    /// <summary>Xuất Excel: loai = ban-hang (Báo cáo bán hàng tháng) hoặc khach-hang (Danh sách khách hàng tháng).</summary>
    public async Task<IActionResult> OnGetExcelAsync(string? loai)
    {
        var s = await scope.CurrentAsync();
        if (!CanUse(s) || RepId is not { } rep) return Forbid();
        var (y, m) = MonthEndNav.Parse(MonthText, clock.BusinessDate(clock.UtcNow));
        if (loai == "khach-hang")
        {
            if (await reports.GetCustomerListAsync(s, rep, y, m) is not { } list) return NotFound();
            return File(ExcelExportService.CustomerList(list, await reports.GetTemplateAsync("CustomerList")), ExcelStyle.ContentType, $"DanhSachKhachHang_{list.Rep.Code}_{y:0000}-{m:00}.xlsx");
        }
        if (await reports.GetMonthlySalesReportAsync(s, rep, y, m) is not { } sales) return NotFound();
        return File(ExcelExportService.MonthlySales(sales, await reports.GetTemplateAsync("MonthlySales")), ExcelStyle.ContentType, $"BaoCaoBanHang_{sales.Rep.Code}_{y:0000}-{m:00}.xlsx");
    }

    /// <summary>Ảnh bản có dấu, chỉ người thấy được chuyên viên đó mới mở được.</summary>
    public async Task<IActionResult> OnGetScanAsync(int id)
    {
        var s = await scope.CurrentAsync();
        if (!CanUse(s)) return Forbid();
        return await reports.SignedScanFileAsync(s, id) is { } path ? PhysicalFile(path, UploadService.ContentType(path)) : NotFound();
    }

    public async Task<IActionResult> OnPostNotesAsync(string?[] nhanXet) => await ActAsync(async (s, rep, y, m) =>
        (await reports.SaveMarketNotesAsync(s, rep, y, m, nhanXet), "Đã lưu nhận xét thị trường."));

    public async Task<IActionResult> OnPostUploadAsync(IFormFile? anh, SignedReportKind loai) => await ActAsync(async (s, rep, y, m) =>
    {
        if (anh is null) return (ReportService.BadScan, "");
        await using var stream = anh.OpenReadStream();
        return (await reports.UploadSignedAsync(s, rep, y, m, loai, stream, anh.Length), "Đã tải ảnh bản có dấu.");
    });

    private async Task<IActionResult> ActAsync(Func<UserScope, Guid, int, int, Task<(string? Error, string Done)>> act)
    {
        var s = await scope.CurrentAsync();
        if (!CanUse(s) || RepId is not { } rep) return Forbid();
        if (!await reports.CanUsePaperAsync(s, rep)) return NotFound();
        var (y, m) = MonthEndNav.Parse(MonthText, clock.BusinessDate(clock.UtcNow));
        try
        {
            var (error, done) = await act(s, rep, y, m);
            if (error is null) return this.Saved(done, null, new { thang = $"{y:0000}-{m:00}", nguoi = rep });
            Error = error;
        }
        catch (MonthLockedException e) { Error = e.Message; }
        return await LoadAsync(s) ? Page() : NotFound();
    }

    private async Task<bool> LoadAsync(UserScope s)
    {
        var (y, m) = MonthEndNav.Parse(MonthText, clock.BusinessDate(clock.UtcNow));
        Nav = new MonthEndNav(3, y, m);
        Reps = await reports.SignedStatusAsync(s, y, m);
        if (RepId is { } id && !await reports.CanUsePaperAsync(s, id)) return false;
        Current = Reps.FirstOrDefault(r => r.RepId == RepId) ?? (RepId is null ? Reps.FirstOrDefault() : null);
        if (Current is null && RepId is { } other)
        {
            // Chuyên viên đã nghỉ trước tháng này nhưng vẫn trong phạm vi: vẫn xem được
            Current = new SignedStatusRow(other, "", "", null, null);
        }
        if (Current is not null)
        {
            RepId = Current.RepId;
            Sales = await reports.GetMonthlySalesReportAsync(s, Current.RepId, y, m);
            Customers = await reports.GetCustomerListAsync(s, Current.RepId, y, m);
            SalesTemplate = await reports.GetTemplateAsync("MonthlySales");
            CustomersTemplate = await reports.GetTemplateAsync("CustomerList");
        }
        return true;
    }
}
