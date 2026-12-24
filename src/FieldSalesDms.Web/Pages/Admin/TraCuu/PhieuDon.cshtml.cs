using FieldSalesDms.Web.Domain;
using FieldSalesDms.Web.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;

namespace FieldSalesDms.Web.Pages.Admin.TraCuu;

/// <summary>
/// Phiếu đơn văn phòng (A3): chọn ngày, dải ô số bấm để lọc, bảng 25 dòng, chi tiết bên phải (ảnh, vị trí bằng chữ, cờ, dòng hàng, nhật ký).
/// Tổng hợp, Trưởng phòng sửa có lý do phiếu của ngày đã chốt và nhận vào sổ phiếu cần sửa (BR-41, BR-54); Giám sát chỉ xem phân hiệu mình (BR-53).
/// </summary>
public class PhieuDonModel(VisitService visits, ScopeService scope, SettingService settings, Data.AppDbContext db, IClock clock) : PageModel
{
    public const string Route = "/admin/tra-cuu/phieu-don";

    public sealed record ProductOption(int Id, string Name, string Unit);

    public sealed record DetailView(VisitDetail Visit, IReadOnlyList<VisitHistoryItem> History, bool CanCorrect, int Radius, string? Error, string? Done,
        IReadOnlyList<ProductOption> Products, IReadOnlyList<ReasonChoice> Reasons);

    [BindProperty(SupportsGet = true)] public DateOnly? From { get; set; }
    [BindProperty(SupportsGet = true)] public DateOnly? To { get; set; }
    [BindProperty(SupportsGet = true, Name = "phanHieu")] public int? BranchId { get; set; }
    [BindProperty(SupportsGet = true, Name = "cv")] public Guid? RepId { get; set; }
    [BindProperty(SupportsGet = true)] public VisitFlags? Flag { get; set; }
    [BindProperty(SupportsGet = true, Name = "loc")] public string? Quick { get; set; }
    [BindProperty(SupportsGet = true, Name = "huy")] public bool IncludeCancelled { get; set; }
    [BindProperty(SupportsGet = true, Name = "p")] public int PageNo { get; set; } = 1;

    public IReadOnlyList<VisitRow> Rows { get; private set; } = [];
    public int Total { get; private set; }
    public VisitCounts Counts { get; private set; } = new(0, 0, 0, 0, 0);
    public List<Branch> Branches { get; private set; } = [];
    public List<(Guid Id, string Name)> Reps { get; private set; } = [];
    public DetailView? Current { get; private set; }
    public int Pages => Math.Max(1, (Total + VisitService.PageSize - 1) / VisitService.PageSize);

    public async Task<IActionResult> OnGetAsync(int? id)
    {
        var s = await scope.CurrentAsync();
        if (!s.Can(Perm.ReportsView)) return Forbid();
        await LoadAsync(s);
        if ((id ?? Rows.FirstOrDefault()?.Id) is { } i) Current = await DetailAsync(s, i, null, null);
        return Page();
    }

    public async Task<IActionResult> OnGetDetailAsync(int id)
    {
        var s = await scope.CurrentAsync();
        if (!s.Can(Perm.ReportsView)) return Forbid();
        return await DetailAsync(s, id, null, null) is { } d ? Partial("_VisitDetail", d) : NotFound();
    }

    /// <summary>Sửa có lý do phiếu của ngày đã chốt (BR-41). Số bao theo từng sản phẩm: q_{productId}.</summary>
    public async Task<IActionResult> OnPostCorrectAsync(int id, string? reason, VisitResult result, int? noSaleReasonId, string? note)
    {
        var s = await scope.CurrentAsync();
        var lines = Request.Form.Keys.Where(k => k.StartsWith("q_", StringComparison.Ordinal))
            .Select(k => (Id: int.TryParse(k[2..], out var pid) ? pid : 0, Qty: int.TryParse(Request.Form[k], out var q) ? q : 0))
            .Where(x => x.Id > 0 && x.Qty > 0).Select(x => new VisitLineInput(x.Id, x.Qty)).ToList();
        var error = await visits.CorrectAfterCloseAsync(s, id, new VisitCorrection(lines, result, noSaleReasonId, note, null), reason);
        return await AfterPostAsync(s, id, error, "Đã sửa phiếu, nhật ký ghi lại lý do.");
    }

    /// <summary>Nhận vào sổ phiếu "cần sửa" (BR-41, BR-185), có lý do.</summary>
    public async Task<IActionResult> OnPostResolveAsync(int id, string? reason)
    {
        var s = await scope.CurrentAsync();
        return await AfterPostAsync(s, id, await visits.ResolveNeedsFixAsync(s, id, reason), "Đã nhận phiếu vào sổ.");
    }

    private async Task<IActionResult> AfterPostAsync(UserScope s, int id, string? error, string done)
    {
        if (!s.Can(Perm.ReportsView)) return Forbid();
        var d = await DetailAsync(s, id, error, error is null ? done : null);
        if (d is null) return NotFound();
        if (Request.Headers["HX-Request"] == "true") return Partial("_VisitDetail", d);
        await LoadAsync(s);
        Current = d;
        return Page();
    }

    private async Task<DetailView?> DetailAsync(UserScope s, int id, string? error, string? done)
    {
        if (await visits.DetailAsync(s, id) is not { } v) return null;
        var canCorrect = s.Can(Perm.DataCorrect);
        var products = canCorrect ? await ProductsAsync(v) : [];
        var reasons = canCorrect ? await ReasonsAsync() : [];
        return new DetailView(v, await visits.HistoryAsync(v), canCorrect, await settings.GetIntAsync("CheckInRadiusMeters", 200), error, done, products, reasons);
    }

    private async Task<IReadOnlyList<ProductOption>> ProductsAsync(VisitDetail v)
    {
        var inLines = v.Lines.Select(l => l.ProductId).ToList();
        return await db.Products.AsNoTracking().Where(p => p.Status != ProductStatus.Draft && (p.Status != ProductStatus.Discontinued || inLines.Contains(p.Id)))
            .OrderBy(p => p.SortOrder).ThenBy(p => p.Name)
            .Select(p => new ProductOption(p.Id, p.Name, p.Unit)).ToListAsync();
    }

    private async Task<IReadOnlyList<ReasonChoice>> ReasonsAsync()
    {
        return await db.NoSaleReasons.AsNoTracking().Where(r => r.IsActive).OrderBy(r => r.SortOrder).Select(r => new ReasonChoice(r.Id, r.Name, r.RequiresNote)).ToListAsync();
    }

    private VisitFilter Filter() => new(From, To, BranchId, RepId, Flag, Quick == "can-sua" ? VisitStatus.NeedsFix : null, IncludeCancelled, PageNo,
        Quick == "co-ban" ? true : null, Quick == "nhap-bu" ? EntryMode.Backfilled : null);

    private async Task LoadAsync(UserScope s)
    {
        BranchId = BranchFilter.Resolve(Request, "phanHieu", BranchId, s, RepId is not null);
        var today = clock.BusinessDate(clock.UtcNow);
        From ??= today;
        To ??= From;
        if (To < From) (From, To) = (To, From);
        if (Quick == "xa") Flag = VisitFlags.FarFromOutlet;
        (Rows, Total) = await visits.ListAsync(s, Filter());
        Counts = await visits.CountsAsync(s, Filter());
        Branches = await scope.Branches(s).Where(b => b.IsActive).OrderBy(b => b.Name).ToListAsync();
        Reps = (await scope.Reps(s).Where(u => BranchId == null || u.BranchId == BranchId).OrderBy(u => u.FullName).Select(u => new { u.Id, u.FullName }).ToListAsync())
            .Select(u => (u.Id, u.FullName)).ToList();
    }

    /// <summary>Địa chỉ trang với bộ lọc hiện tại, đổi vài tham số.</summary>
    public string Link(string? loc = null, VisitFlags? flag = null, int? id = null)
    {
        var q = new Dictionary<string, string?>
        {
            ["from"] = From?.ToString("yyyy-MM-dd"), ["to"] = To?.ToString("yyyy-MM-dd"), ["phanHieu"] = BranchFilter.Arg(BranchId), ["cv"] = RepId?.ToString(),
            ["loc"] = loc, ["flag"] = flag?.ToString(), ["huy"] = IncludeCancelled ? "true" : null, ["id"] = id?.ToString(),
        };
        return Microsoft.AspNetCore.WebUtilities.QueryHelpers.AddQueryString(Route, q.Where(x => x.Value is not null)!);
    }
}
