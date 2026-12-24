using FieldSalesDms.Web.Domain;
using FieldSalesDms.Web.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace FieldSalesDms.Web.Pages.Admin.CuoiThang;

/// <summary>
/// Một bản đối chiếu tháng (A22, BR-73): bảng sản phẩm, giải trình, nút theo bước (lập điều chỉnh, yêu cầu giải trình, gửi ký, duyệt), xuất Excel.
/// Mở ra thì số được tính lại từ chứng từ (trừ khi đã duyệt hoặc tháng đã chốt sổ). Ghi cần quyền đối chiếu tháng; Giám sát chỉ xem.
/// </summary>
public class DoiChieuModel(SettlementService settlement, ScopeService scope, MonthCloseService months, SettingService settings) : PageModel
{
    public MonthlySettlement St { get; private set; } = null!;
    public MonthEndNav Nav { get; private set; } = null!;
    public IReadOnlyList<SettlementRow> Rows { get; private set; } = [];
    public bool CanManage { get; private set; }
    public bool MonthClosed { get; private set; }
    public bool? StillValid { get; private set; }
    public string? Error { get; private set; }

    public async Task<IActionResult> OnGetAsync(int id)
    {
        var s = await scope.CurrentAsync();
        if (!MonthEndNav.CanView(s)) return Forbid();
        return await LoadAsync(s, id, refresh: true) ? Page() : NotFound();
    }

    public async Task<IActionResult> OnGetExcelAsync(int id)
    {
        var s = await scope.CurrentAsync();
        if (!MonthEndNav.CanView(s)) return Forbid();
        if (await settlement.GetSettlementAsync(s, id) is not { } st) return NotFound();
        var company = await settings.GetAsync("CompanyName") ?? ExcelExportService.CompanyName;
        var bytes = ExcelExportService.Settlement(st, st.Rep.FullName, st.Rep.Branch?.Name ?? "", company);
        return File(bytes, ExcelStyle.ContentType, $"DoiChieu_{st.Rep.PhoneNumber}_{st.Year:0000}-{st.Month:00}.xlsx");
    }

    public Task<IActionResult> OnPostCorrectAsync(int id) => ActAsync(id, async s =>
    {
        var (_, error) = await settlement.CreateCorrectionAsync(s, id);
        return (error, "Đã lập phiếu điều chỉnh theo kiểm kê, ghi ngày cuối tháng.");
    });

    public Task<IActionResult> OnPostRequestAsync(int id, string? loiNhan) => ActAsync(id, async s =>
        (await settlement.RequestExplanationAsync(s, id, loiNhan), "Đã gửi yêu cầu giải trình cho chuyên viên."));

    public Task<IActionResult> OnPostExplainAsync(int id, string? giaiTrinh) => ActAsync(id, async s =>
        (await settlement.SaveExplanationAsync(s, id, giaiTrinh), "Đã lưu giải trình."));

    public Task<IActionResult> OnPostSendAsync(int id) => ActAsync(id, async s =>
        (await settlement.SendToRepAsync(s, id), "Đã gửi chuyên viên ký trên điện thoại."));

    public Task<IActionResult> OnPostApproveAsync(int id) => ActAsync(id, async s =>
        (await settlement.ApproveAsync(s, id), "Đã duyệt đối chiếu tháng."));

    private async Task<IActionResult> ActAsync(int id, Func<UserScope, Task<(string? Error, string Done)>> act)
    {
        var s = await scope.CurrentAsync();
        if (!s.Can(Perm.SettlementManage)) return Forbid();
        try
        {
            var (error, done) = await act(s);
            if (error is null) return this.Saved(done, null, new { id });
            Error = error;
        }
        catch (MonthLockedException e) { Error = e.Message; }
        return await LoadAsync(s, id, refresh: false) ? Page() : NotFound();
    }

    private async Task<bool> LoadAsync(UserScope s, int id, bool refresh)
    {
        if (await settlement.GetSettlementAsync(s, id) is not { } st) return false;
        MonthClosed = await months.IsClosedAsync(new DateOnly(st.Year, st.Month, 1));
        if (refresh && !MonthClosed && st.Status != SettlementStatus.Approved)
        {
            await settlement.CreateOrRefreshDraftAsync(st.RepId, st.Year, st.Month);
            st = (await settlement.GetSettlementAsync(s, id))!;
        }
        if (st.Status == SettlementStatus.Approved) StillValid = await settlement.IsStillValidAsync(st.Id);
        St = st;
        Nav = new MonthEndNav(2, st.Year, st.Month);
        Rows = await settlement.ListMonthAsync(s, st.Year, st.Month, null);
        CanManage = s.Can(Perm.SettlementManage) && !MonthClosed;
        return true;
    }
}
