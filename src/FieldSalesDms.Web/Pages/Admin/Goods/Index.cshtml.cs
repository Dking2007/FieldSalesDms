using FieldSalesDms.Web.Domain;
using FieldSalesDms.Web.Services;
using FieldSalesDms.Web.Services.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;

namespace FieldSalesDms.Web.Pages.Admin.Goods;

/// <summary>Hàng hóa: Luồng hàng nhận – bán – tồn kèm bảng tin phiếu nhận (BR-21, BR-23) và Hàng trên tay theo chuyên viên × sản phẩm. Chuỗi hàng ở trang riêng (A36).</summary>
[HasPermission(Perm.ReportsView)]
public class IndexModel(StockService stock, ScopeService scope, SettingService settings, IClock clock) : PageModel
{
    public const string Flow = "luong-hang", OnHand = "tren-tay", Chain = "chuoi-hang";

    [BindProperty(SupportsGet = true, Name = "tab")] public string? Tab { get; set; }
    [BindProperty(SupportsGet = true, Name = "ky")] public string? Period { get; set; }
    [BindProperty(SupportsGet = true, Name = "phanHieu")] public int? BranchId { get; set; }

    public DateOnly From { get; private set; }
    public DateOnly To { get; private set; }
    public IReadOnlyList<FlowRow> Rows { get; private set; } = [];
    public List<ReceiptSummary> Feed { get; private set; } = [];
    public List<Branch> Branches { get; private set; } = [];
    public int RefreshSeconds { get; private set; }
    public bool CanAdjust { get; private set; }
    /// <summary>Mã phiếu mới nhất đã hiện trên bảng tin; lần hỏi sau lấy các phiếu sau mã này.</summary>
    public int After { get; private set; }

    public bool CanTrace { get; private set; }

    public async Task<IActionResult> OnGetAsync()
    {
        if (Tab == Chain) return Redirect("/admin/hang-hoa/chuoi-hang");
        var s = await scope.CurrentAsync();
        Normalize();
        CanAdjust = s.Can(Perm.StockAdjust);
        CanTrace = s.Can(Perm.TraceView);
        Branches = await scope.Branches(s).Where(b => b.IsActive).OrderBy(b => b.Name).ToListAsync();
        BranchId = BranchFilter.Resolve(Request, "phanHieu", BranchId, s);
        if (BranchId is { } b && Branches.All(x => x.Id != b)) BranchId = null;
        Rows = await stock.GetFlowAsync(s, From, To, BranchId);
        if (Tab == Flow)
        {
            Feed = await stock.ReceiptFeedAsync(s, null, 20, BranchId);
            After = Feed.Count > 0 ? Feed.Max(f => f.Id) : 0;
            RefreshSeconds = Math.Max(5, await settings.GetIntAsync("LiveRefreshSeconds", 15));
        }
        return Page();
    }

    /// <summary>Phiếu nhận mới sau mã after; htmx chèn lên đầu bảng tin và thay ô hỏi lại bằng ô mới.</summary>
    public async Task<IActionResult> OnGetFeedAsync(int after)
    {
        var s = await scope.CurrentAsync();
        BranchId = BranchFilter.Resolve(Request, "phanHieu", BranchId, s);
        if (BranchId is { } b && !scope.CanSeeBranch(s, b)) BranchId = null;
        Feed = await stock.ReceiptFeedAsync(s, after, 20, BranchId);
        RefreshSeconds = Math.Max(5, await settings.GetIntAsync("LiveRefreshSeconds", 15));
        After = Feed.Count > 0 ? Feed.Max(f => f.Id) : after;
        return Partial("_ReceiptFeed", this);
    }

    /// <summary>Xuất Excel đúng bảng đang xem (tab, kỳ, phân hiệu), trong phạm vi người xuất (BR-53).</summary>
    public async Task<IActionResult> OnGetExportAsync()
    {
        var s = await scope.CurrentAsync();
        Normalize();
        BranchId = BranchFilter.Resolve(Request, "phanHieu", BranchId, s);
        if (BranchId is { } b && !scope.CanSeeBranch(s, b)) BranchId = null;
        var rows = await stock.GetFlowAsync(s, From, To, BranchId);
        if (Tab == OnHand)
        {
            var products = rows.Select(r => (r.ProductId, r.ProductName)).Distinct().ToList();
            var data = rows.GroupBy(r => r.RepId).Select(g => (object?[])
            [
                g.First().RepName, g.First().BranchName,
                .. products.Select(p => (object?)(g.FirstOrDefault(r => r.ProductId == p.ProductId)?.Current ?? 0)),
                g.Sum(r => r.Current),
            ]);
            return File(ExcelExportService.Table("Hàng trên tay", ["Chuyên viên", "Phân hiệu", .. products.Select(p => p.ProductName), "Tổng"], data),
                ExcelStyle.ContentType, $"TrenTay_{To:yyyy-MM-dd}.xlsx");
        }
        var flow = rows.Select(r => new object?[] { r.RepName, r.BranchName, r.ProductName, r.Opening, r.Received, r.Sold, r.Adjusted, r.Current, r.DaysCover });
        return File(ExcelExportService.Table("Luồng hàng", ["Chuyên viên", "Phân hiệu", "Sản phẩm", "Tồn đầu kỳ", "Nhận", "Bán", "Điều chỉnh", "Hiện tại", "Đủ bán (ngày)"], flow),
            ExcelStyle.ContentType, Period == "tuan" ? $"LuongHang_{From:yyyy-MM-dd}.xlsx" : $"LuongHang_{From:yyyy-MM}.xlsx");
    }

    private void Normalize()
    {
        Tab = Tab is OnHand ? Tab : Flow;
        Period = Period == "tuan" ? "tuan" : "thang";
        To = clock.BusinessDate(clock.UtcNow);
        From = Period == "tuan" ? To.AddDays(-(((int)To.DayOfWeek + 6) % 7)) : new DateOnly(To.Year, To.Month, 1);
    }

    public string Link(string? tab = null, string? period = null, int? branch = -1)
    {
        var q = new List<string> { "tab=" + (tab ?? Tab), "ky=" + (period ?? Period) };
        var b = branch == -1 ? BranchId : branch;
        q.Add("phanHieu=" + BranchFilter.Arg(b));
        return "/admin/hang-hoa?" + string.Join("&", q);
    }

    public string When(DateTime utc)
    {
        var (local, day) = (clock.ToLocal(utc), clock.BusinessDate(utc));
        return day == clock.BusinessDate(clock.UtcNow) ? $"{local:HH:mm} hôm nay" : $"{local:HH:mm} {local:dd/MM}";
    }

    public static string LevelClass(StockLevel level) => level switch { StockLevel.Low => "lv-low", StockLevel.High => "lv-high", _ => "" };
}
