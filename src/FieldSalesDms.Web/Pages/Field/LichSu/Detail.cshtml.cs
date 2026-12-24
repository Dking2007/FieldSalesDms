using FieldSalesDms.Web.Domain;
using FieldSalesDms.Web.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace FieldSalesDms.Web.Pages.Field.LichSu;

/// <summary>Chi tiết phiếu đơn của chính chuyên viên (F9): giờ, vị trí bằng chữ, dòng hàng, ảnh; Sửa và Hủy khi ngày chưa chốt (BR-41, BR-56).</summary>
public class DetailModel(VisitService visits, SettingService settings, ScopeService scope) : PageModel
{
    public VisitDetail V { get; private set; } = null!;
    public int Radius { get; private set; }
    public string? Error { get; private set; }
    public bool CanEdit => !V.IsCancelled && !V.DayClosed && V.FixReason != NeedsFixReason.DayClosed;

    public async Task<IActionResult> OnGetAsync(int id) => await LoadAsync(id) ? Page() : NotFound();

    public async Task<IActionResult> OnPostCancelAsync(int id, string? reason)
    {
        var s = await scope.CurrentAsync();
        var error = await visits.CancelAsync(s, id, reason);
        if (error == VisitService.NotFound) return NotFound();
        if (error is null) return Redirect("/field/lich-su?xong=huy");
        if (!await LoadAsync(id)) return NotFound();
        Error = error;
        return Page();
    }

    private async Task<bool> LoadAsync(int id)
    {
        var s = await scope.CurrentAsync();
        if (await visits.DetailAsync(s, id) is not { } v || v.RepId != s.UserId) return false;
        V = v;
        Radius = await settings.GetIntAsync("CheckInRadiusMeters", 200);
        return true;
    }
}
