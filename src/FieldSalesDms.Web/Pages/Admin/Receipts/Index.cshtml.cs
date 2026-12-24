using FieldSalesDms.Web.Domain;
using FieldSalesDms.Web.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;

namespace FieldSalesDms.Web.Pages.Admin.Receipts;

/// <summary>Kiểm tra phiếu nhận hàng (BR-23, BR-24): ảnh phiếu xuất cạnh các dòng hàng, Đạt hoặc Cần bổ sung. Giám sát, Trưởng phòng xem; người có quyền kiểm tra mới bấm được.</summary>
public class IndexModel(StockService stock, ScopeService scope) : PageModel
{
    public sealed record ReviewView(ReceiptSummary Receipt, bool CanReview, string? Error, string? Note);

    [BindProperty(SupportsGet = true, Name = "phanHieu")] public int? BranchId { get; set; }
    public List<ReceiptSummary> Pending { get; private set; } = [];
    public List<Branch> Branches { get; private set; } = [];
    public ReviewView? Current { get; private set; }
    public bool CanAdjust { get; private set; }
    public string? Done { get; private set; }

    public async Task<IActionResult> OnGetAsync(int? id)
    {
        var s = await scope.CurrentAsync();
        if (!CanView(s)) return Forbid();
        await LoadAsync(s, id);
        return Page();
    }

    public async Task<IActionResult> OnGetReviewAsync(int id)
    {
        var s = await scope.CurrentAsync();
        if (!CanView(s)) return Forbid();
        return await stock.ReceiptAsync(s, id) is { } r ? Partial("_ReceiptReview", new ReviewView(r, s.Can(Perm.ReceiptsCheck), null, null)) : NotFound();
    }

    public async Task<IActionResult> OnPostReviewAsync(int id, bool passed, string? note)
    {
        var s = await scope.CurrentAsync();
        if (!s.Can(Perm.ReceiptsCheck)) return Forbid();
        var error = await stock.ReviewReceiptAsync(s, id, passed, note);
        var message = passed ? "Đã ghi phiếu đạt." : "Đã ghi cần bổ sung, chuyên viên sẽ thấy ghi chú.";
        if (error is null && Request.Headers["HX-Request"] != "true") return this.Saved(message, null, new { phanHieu = BranchId });

        await LoadAsync(s, error is null ? null : id);
        if (error is not null && Current is { } c) Current = c with { Error = error, Note = note };
        Done = error is null ? message : null;
        return Page();
    }

    private static bool CanView(UserScope s) => s.Can(Perm.ReceiptsCheck) || s.Can(Perm.ReportsView);

    private async Task LoadAsync(UserScope s, int? id)
    {
        BranchId = BranchFilter.Resolve(Request, "phanHieu", BranchId, s);
        CanAdjust = s.Can(Perm.StockAdjust);
        Branches = await scope.Branches(s).Where(b => b.IsActive).OrderBy(b => b.Name).ToListAsync();
        Pending = await stock.PendingReceiptsAsync(s, BranchId);
        var pick = id is { } i ? Pending.FirstOrDefault(p => p.Id == i) ?? await stock.ReceiptAsync(s, i) : Pending.FirstOrDefault();
        Current = pick is null ? null : new ReviewView(pick, s.Can(Perm.ReceiptsCheck), null, null);
    }
}
