using FieldSalesDms.Web.Domain;
using FieldSalesDms.Web.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;

namespace FieldSalesDms.Web.Pages.Field.BoSung;

/// <summary>
/// Bổ sung một yêu cầu (F13, BR-71): trang chỉ hiện đúng một việc theo loại yêu cầu (chụp ảnh, ký tay, ghi giải trình, sửa thông tin điểm bán,
/// hoặc mở màn của phần mềm rồi bấm Đã bổ sung). Yêu cầu của người khác thì không thấy (404).
/// </summary>
public class DetailModel(ComplianceService compliance, ScopeService scope) : PageModel
{
    public SupplementRow Row { get; private set; } = null!;
    public string? Error { get; private set; }
    public string? OutletName { get; private set; }
    [BindProperty] public Guid? PhotoId { get; set; }
    [BindProperty] public string? Signature { get; set; }
    [BindProperty] public string? Explanation { get; set; }
    [BindProperty] public string? Note { get; set; }
    [BindProperty] public string? Name { get; set; }
    [BindProperty] public string? OwnerName { get; set; }
    [BindProperty] public string? Phone { get; set; }
    [BindProperty] public string? Address { get; set; }

    public bool Waiting => Row.Status is SupplementStatus.Open or SupplementStatus.Returned;

    /// <summary>Màn làm việc cho loại "làm trên phần mềm".</summary>
    public (string Href, string Text)? AppLink => Row.Issue switch
    {
        ComplianceIssue.PlanNotSubmitted => ($"/field/ke-hoach?tuan={Row.EntityId}", "Mở kế hoạch tuần"),
        ComplianceIssue.StockCountMissing => ($"/field/kiem-ke?thang={Row.EntityId}", "Mở kiểm kê cuối tháng"),
        ComplianceIssue.SettlementOpen => ($"/field/kiem-ke?thang={Row.EntityId}", "Mở đối chiếu tháng"),
        _ => null,
    };

    public async Task<IActionResult> OnGetAsync(int id)
    {
        var s = await scope.CurrentAsync();
        if (!await LoadAsync(s, id)) return NotFound();
        if (Row.Kind == SupplementKind.OutletInfo && await OutletAsync(s) is { } o) (Name, OwnerName, Phone, Address) = (o.Name, o.OwnerName, o.Phone, o.Address);
        return Page();
    }

    public async Task<IActionResult> OnPostAsync(int id)
    {
        var s = await scope.CurrentAsync();
        if (!await LoadAsync(s, id)) return NotFound();
        var outlet = Row.Kind == SupplementKind.OutletInfo
            ? new Dictionary<string, string?> { ["Name"] = Name, ["OwnerName"] = OwnerName, ["Phone"] = Phone, ["Address"] = Address }
            : null;
        try
        {
            Error = await compliance.RespondAsync(s, id, new SupplementResponse(PhotoId, Signature, Explanation, outlet, Note));
        }
        catch (MonthLockedException e) { Error = e.Message; }
        if (Error is null) return this.Saved("Đã gửi phần bổ sung, Bộ phận tổng hợp sẽ xem.", "/Field/BoSung/Index");
        return Page();
    }

    private async Task<bool> LoadAsync(UserScope s, int id)
    {
        if (!s.IsRep || await compliance.GetRequestAsync(s, id) is not { } row || row.RepId != s.UserId) return false;
        Row = row;
        if (Row.Kind == SupplementKind.OutletInfo) OutletName = (await OutletAsync(s))?.Name;
        return true;
    }

    private async Task<Outlet?> OutletAsync(UserScope s) =>
        int.TryParse(Row.EntityId, out var oid) ? await scope.Outlets(s).AsNoTracking().FirstOrDefaultAsync(o => o.Id == oid) : null;
}
