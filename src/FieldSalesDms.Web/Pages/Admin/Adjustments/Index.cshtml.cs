using FieldSalesDms.Web.Domain;
using FieldSalesDms.Web.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;

namespace FieldSalesDms.Web.Pages.Admin.Adjustments;

/// <summary>Điều chỉnh tồn (BR-26): chọn chuyên viên, thêm hoặc bớt từng sản phẩm, lý do và ghi chú bắt buộc. Giám sát chỉ xem danh sách đã lập.</summary>
public class IndexModel(StockService stock, ScopeService scope) : PageModel
{
    public sealed class LineInput
    {
        public int ProductId { get; set; }
        public int Quantity { get; set; }
    }

    public sealed record RepOption(Guid Id, string Name, string Branch);

    [BindProperty(SupportsGet = true)] public Guid? RepId { get; set; }
    [BindProperty] public Guid ClientId { get; set; }
    [BindProperty] public AdjustmentReason Reason { get; set; } = AdjustmentReason.CountCorrection;
    [BindProperty] public string? Note { get; set; }
    [BindProperty] public List<LineInput> Lines { get; set; } = [];

    public bool CanAdjust { get; private set; }
    public List<RepOption> Reps { get; private set; } = [];
    public List<HeldProduct> Products { get; private set; } = [];
    public List<AdjustmentSummary> Recent { get; private set; } = [];

    public int QuantityOf(int productId) => Lines.Where(l => l.ProductId == productId).Sum(l => l.Quantity);
    public string? Error(string key) => ModelState.TryGetValue(key, out var e) ? e.Errors.FirstOrDefault()?.ErrorMessage : null;

    public async Task<IActionResult> OnGetAsync()
    {
        var s = await scope.CurrentAsync();
        if (!CanView(s)) return Forbid();
        ClientId = Guid.NewGuid();
        await LoadAsync(s);
        return Page();
    }

    /// <summary>Đổi chuyên viên: tải lại khối sản phẩm.</summary>
    public async Task<IActionResult> OnGetRepAsync()
    {
        var s = await scope.CurrentAsync();
        if (!s.Can(Perm.StockAdjust)) return Forbid();
        CanAdjust = true;
        Products = RepId is { } r ? await stock.HeldProductsAsync(s, r) ?? [] : [];
        return Partial("_AdjustLines", this);
    }

    public async Task<IActionResult> OnPostAsync()
    {
        var s = await scope.CurrentAsync();
        if (!s.Can(Perm.StockAdjust)) return Forbid();
        ModelState.Clear();
        var result = await stock.CreateAdjustmentAsync(s, new NewAdjustment(ClientId, RepId ?? Guid.Empty, Reason, Note ?? "",
            Lines.Select(l => new AdjustmentLineInput(l.ProductId, l.Quantity)).ToList()));
        if (result.Ok) return this.Saved($"Đã lưu phiếu điều chỉnh, {(result.Value!.Lines.Sum(l => l.Quantity) is var t && t > 0 ? "thêm " + t.ToString("N0") : "bớt " + (-t).ToString("N0"))} bao.", null, new { RepId });

        this.Check(result, "");
        await LoadAsync(s);
        return Page();
    }

    private static bool CanView(UserScope s) => s.Can(Perm.StockAdjust) || s.Can(Perm.ReportsView);

    private async Task LoadAsync(UserScope s)
    {
        CanAdjust = s.Can(Perm.StockAdjust);
        if (CanAdjust)
        {
            Reps = await scope.Reps(s).OrderBy(u => u.FullName).Select(u => new RepOption(u.Id, u.FullName, u.Branch != null ? u.Branch.Name : "")).ToListAsync();
            if (RepId is { } r && Reps.All(x => x.Id != r)) RepId = null;
            if (RepId is { } rep) Products = await stock.HeldProductsAsync(s, rep) ?? [];
        }
        Recent = await stock.RecentAdjustmentsAsync(s);
    }
}
