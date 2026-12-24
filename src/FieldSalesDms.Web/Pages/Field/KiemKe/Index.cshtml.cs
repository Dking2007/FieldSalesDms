using System.Globalization;
using FieldSalesDms.Web.Domain;
using FieldSalesDms.Web.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace FieldSalesDms.Web.Pages.Field.KiemKe;

/// <summary>F14 Kiểm kê cuối tháng (BR-72): số điền sẵn bằng tồn sổ sách, chỉ sửa chỗ lệch, ký tay rồi nộp.</summary>
public class IndexModel(SettlementService settlement, ScopeService scope) : PageModel
{
    [BindProperty(SupportsGet = true, Name = "thang")] public string? MonthText { get; set; }
    [BindProperty] public Dictionary<int, int> Counted { get; set; } = [];
    [BindProperty] public Dictionary<int, int> Book { get; set; } = [];
    [BindProperty] public string? Signature { get; set; }

    public CountForm Form { get; private set; } = null!;
    /// <summary>Đối chiếu tháng của chính chuyên viên (BR-73): xem số, ghi giải trình, ký khi Tổng hợp gửi.</summary>
    public MonthlySettlement? Settlement { get; private set; }
    public string? Error { get; private set; }
    /// <summary>Dòng có số sổ sách đổi so với lúc mở form (sau lỗi BookChanged): tô vàng.</summary>
    public IReadOnlySet<int> Changed { get; private set; } = new HashSet<int>();

    public async Task<IActionResult> OnGetAsync()
    {
        var s = await scope.CurrentAsync();
        if (!s.IsRep) return Forbid();
        await LoadAsync(s);
        return Page();
    }

    public async Task<IActionResult> OnPostAsync()
    {
        var s = await scope.CurrentAsync();
        if (!s.IsRep) return Forbid();
        var (y, m) = await MonthAsync(s);
        try
        {
            (_, Error) = await settlement.SubmitCountAsync(s, y, m, Counted, Book, Signature);
        }
        catch (MonthLockedException e) { Error = e.Message; }
        if (Error is null) return this.Saved($"Đã nộp kiểm kê tháng {m:00}/{y}.", null, new { thang = $"{y}-{m:00}" });
        var shown = Book;
        await LoadAsync(s);
        if (Error == SettlementService.BookChanged)
            Changed = Form.Lines.Where(l => !shown.TryGetValue(l.ProductId, out var b) || b != l.BookQuantity).Select(l => l.ProductId).ToHashSet();
        return Page();
    }

    /// <summary>Ký xác nhận đối chiếu tháng đang chờ ký (BR-73).</summary>
    public async Task<IActionResult> OnPostSignAsync(int id) => await SettlementActAsync(s => settlement.SignAsync(s, id, Signature), "Đã ký xác nhận đối chiếu tháng.");

    /// <summary>Ghi giải trình chênh lệch (BR-73).</summary>
    public async Task<IActionResult> OnPostExplainAsync(int id, string? giaiTrinh) => await SettlementActAsync(s => settlement.SaveExplanationAsync(s, id, giaiTrinh), "Đã gửi giải trình.");

    private async Task<IActionResult> SettlementActAsync(Func<UserScope, Task<string?>> act, string done)
    {
        var s = await scope.CurrentAsync();
        if (!s.IsRep) return Forbid();
        try { Error = await act(s); }
        catch (MonthLockedException e) { Error = e.Message; }
        var (y, m) = await MonthAsync(s);
        if (Error is null) return this.Saved(done, null, new { thang = $"{y}-{m:00}" });
        await LoadAsync(s);
        return Page();
    }

    private async Task<(int Year, int Month)> MonthAsync(UserScope s) =>
        DateOnly.TryParseExact(MonthText + "-01", "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var d) ? (d.Year, d.Month)
        : await settlement.WaitingForRepAsync(s.UserId) ?? await settlement.DefaultCountMonthAsync(s.UserId);

    private async Task LoadAsync(UserScope s)
    {
        var (y, m) = await MonthAsync(s);
        Form = await settlement.GetCountFormAsync(s.UserId, y, m);
        Settlement = await settlement.ForRepAsync(s.UserId, y, m);
    }
}
