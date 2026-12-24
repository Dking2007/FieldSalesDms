using System.Globalization;
using System.Text.Json;
using FieldSalesDms.Web.Domain;
using FieldSalesDms.Web.Services;
using FieldSalesDms.Web.Services.Authorization;
using FieldSalesDms.Web.Services.Insights;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace FieldSalesDms.Web.Pages.Admin.ThiTruong;

/// <summary>
/// Thị trường (A30), tab "Theo thời gian và khu vực" (BR-221): một biểu đồ đi sâu nhiều năm → năm → quý → tháng → tuần → ngày, bấm cột để mở kỳ đó;
/// lọc khu vực (cả phòng, phân hiệu, chuyên viên) và mặt hàng; đã bán, dự kiến, cùng kỳ. Quyền market.view (Trưởng phòng, Tổng hợp). Không giao việc (BR-219),
/// không đề xuất khuyến mại (BR-169), không có chỉ tiêu (BR-114).
/// </summary>
[HasPermission(Perm.MarketView)]
public class IndexModel(MarketService market, ScopeService scope) : PageModel
{
    [BindProperty(SupportsGet = true, Name = "kv")] public string? Area { get; set; }
    [BindProperty(SupportsGet = true, Name = "sp")] public int? ProductId { get; set; }
    [BindProperty(SupportsGet = true, Name = "cap")] public string? LevelSlug { get; set; }
    [BindProperty(SupportsGet = true, Name = "ngay")] public string? DateText { get; set; }
    [BindProperty(SupportsGet = true, Name = "chia")] public string? GrainSlug { get; set; }
    [BindProperty(SupportsGet = true, Name = "kieu")] public string? ViewMode { get; set; }
    [BindProperty(SupportsGet = true, Name = "tach")] public bool Split { get; set; }
    [BindProperty(SupportsGet = true, Name = "mx")] public string? MatrixMode { get; set; }

    public MarketView View { get; private set; } = null!;
    public MarketLevel Level { get; private set; }
    public string HomeKey { get; private set; } = "all";
    public bool Stack => ViewMode == "chong" && Level == MarketLevel.Year && View.Grain is MarketLevel.Quarter or MarketLevel.Month;

    public static readonly CultureInfo Vi = CultureInfo.GetCultureInfo("vi-VN");

    public async Task<IActionResult> OnGetAsync()
    {
        if (await LoadAsync() is { } fail) return fail;
        ViewData[PageChrome.SubNav] = NavMenu.MarketTabs(await scope.CurrentAsync());
        return Page();
    }

    public async Task<IActionResult> OnGetExcelAsync()
    {
        if (await LoadAsync() is { } fail) return fail;
        var v = View;
        var products = v.ProductId is null ? v.Products : v.Products.Where(p => p.Id == v.ProductId).ToList();
        List<ReportColumn> cols = [new("Kỳ", ColumnKind.Text), new("Đã bán (bao)", ColumnKind.Integer, true), new("Dự kiến (bao)", ColumnKind.Integer, true),
            new("Cộng (bao)", ColumnKind.Integer, true), new("Dự kiến thấp nhất (bao)", ColumnKind.Integer), new("Dự kiến cao nhất (bao)", ColumnKind.Integer),
            new("Cùng kỳ năm trước (bao)", ColumnKind.Integer, true), new("So cùng kỳ (%)", ColumnKind.Decimal),
            .. products.Select(p => new ReportColumn(p.Name + " (bao)", ColumnKind.Integer, true))];
        var rows = v.Buckets.Select(b => (object?[])[b.Period.Label, R(b.Sold), R(b.Projected), R(b.Total), b.Projected > 0 ? R(b.Low) : null, b.Projected > 0 ? R(b.High) : null,
            b.LastYear is { } ly ? R(ly) : null, Yoy(b), .. products.Select(p => (object?)R(b.ByProduct.GetValueOrDefault(p.Id)))]).ToList();
        var table = new ReportTable(cols, rows);
        var bytes = ExcelExportService.Build(table, $"Thị trường: {v.AreaName}", $"{v.Period.Label}, chia theo {MarketCalendar.Name(v.Grain).ToLowerInvariant()}. Đã bán đến hết {v.SoldThrough:dd/MM/yyyy}, sau đó là dự kiến.");
        return File(bytes, ExcelStyle.ContentType, $"ThiTruong_{v.Period.From:yyyy-MM-dd}_{v.Period.To:yyyy-MM-dd}.xlsx");
    }

    private async Task<IActionResult?> LoadAsync()
    {
        var s = await scope.CurrentAsync();
        Level = MarketCalendar.FromSlug(LevelSlug) ?? MarketLevel.Year;
        DateOnly? date = DateOnly.TryParseExact(DateText, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var d) ? d : null;
        var v = await market.GetAsync(s, Area, ProductId, Level, date, MarketCalendar.FromSlug(GrainSlug), ViewMode == "chong");
        if (v is null) return NotFound();
        View = v;
        HomeKey = TrendService.StartOf(s);
        return null;
    }

    private static double R(double x) => Math.Round(x);

    public static decimal? Yoy(MarketBucket b) =>
        b.LastYear is { } ly && ly > 0 && b.Sold > 0 && b.Projected == 0 ? Math.Round((decimal)((b.Sold - ly) / ly * 100), 1) : null;

    public static string Num(double x) => Math.Round(x).ToString("#,##0", Vi);

    public static string Pct(decimal? x) => x is { } v ? (v > 0 ? "+" : v < 0 ? "−" : "") + Math.Abs(v).ToString("0.#", Vi) + "%" : "–";

    public static string Cls(decimal? x) => x is null ? "" : x > 0 ? "up" : x < 0 ? "dn" : "";

    /// <summary>Đường dẫn giữ các lựa chọn hiện tại, thay những gì truyền vào.</summary>
    public string Link(string? area = null, int? product = null, bool clearProduct = false, MarketLevel? level = null, DateOnly? date = null, MarketLevel? grain = null,
        string? view = null, bool? split = null, string? matrix = null, bool excel = false)
    {
        var q = new List<string>();
        void Add(string k, string? v) { if (!string.IsNullOrEmpty(v)) q.Add(k + "=" + Uri.EscapeDataString(v)); }
        Add("kv", area ?? (View.AreaKey == HomeKey ? null : View.AreaKey));
        Add("sp", clearProduct ? null : (product ?? View.ProductId)?.ToString(CultureInfo.InvariantCulture));
        var lv = level ?? Level;
        Add("cap", MarketCalendar.Slug(lv));
        Add("ngay", (date ?? View.Period.From).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
        var g = grain ?? (level is null ? View.Grain : null);
        if (g is { } gg && gg != MarketCalendar.DefaultGrain(lv)) Add("chia", MarketCalendar.Slug(gg));
        Add("kieu", view ?? ViewMode);
        if (split ?? Split) Add("tach", "true");
        Add("mx", matrix ?? MatrixMode);
        return (excel ? "/admin/thi-truong?handler=Excel&" : "/admin/thi-truong?") + string.Join("&", q);
    }

    /// <summary>Số liệu biểu đồ cho market.js (chuỗi người dùng đã mã hóa khi Razor ghi ra thẻ script JSON).</summary>
    public string ChartJson()
    {
        var v = View;
        var single = v.ProductId is { } pid ? v.Products.FirstOrDefault(p => p.Id == pid) : null;
        object data = new
        {
            labels = v.Buckets.Select(b => b.Period.Short.Length > 0 ? b.Period.Short : b.Period.Label).ToArray(),
            titles = v.Buckets.Select(b => b.Period.Label).ToArray(),
            hrefs = v.Buckets.Select(b => b.CanOpen ? Link(level: b.Period.Level, date: b.Period.From) : null).ToArray(),
            sold = v.Buckets.Select(b => R(b.Sold)).ToArray(),
            projected = v.Buckets.Select(b => R(b.Projected)).ToArray(),
            low = v.Buckets.Select(b => b.Projected > 0 ? R(b.Low) : (double?)null).ToArray(),
            high = v.Buckets.Select(b => b.Projected > 0 ? R(b.High) : (double?)null).ToArray(),
            lastYear = v.Buckets.Select(b => b.LastYear is { } x ? R(x) : (double?)null).ToArray(),
            color = single?.Color ?? "#2F55D4",
            split = Split && v.ProductId is null ? v.Products.Select(p => new { name = p.Name, color = p.Color, values = v.Buckets.Select(b => R(b.ByProduct.GetValueOrDefault(p.Id))).ToArray() }).ToArray() : null,
            stack = Stack ? v.Stack.Select(x => new { year = x.Year, values = x.Values.Select(y => y is { } z ? R(z) : (double?)null).ToArray() }).ToArray() : null,
            stackLabels = Stack ? MarketCalendar.Parts(MarketCalendar.Of(MarketLevel.Year, v.Period.From, v.Period.From, v.Period.To), v.Grain).Select(p => p.Short).ToArray() : null,
        };
        return JsonSerializer.Serialize(data);
    }
}
