using System.Globalization;
using System.Text;
using System.Text.Json;
using FieldSalesDms.Web.Domain;
using FieldSalesDms.Web.Services;
using FieldSalesDms.Web.Services.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace FieldSalesDms.Web.Pages.Admin.Trend;

/// <summary>
/// Diễn biến (A42, BR-218): đường sản lượng theo tuần như bảng theo dõi chứng khoán, đi sâu Toàn phòng → phân hiệu → chuyên viên, lọc sản phẩm;
/// danh sách theo dõi lưu theo tài khoản, giảm mạnh, tăng mạnh; cái gì kéo lên kéo xuống; do số điểm hay sức lấy; cơ cấu tỷ trọng; phương án gợi ý thử được trên biểu đồ.
/// Quyền trend.view (Trưởng phòng; Giám sát theo phân hiệu, BR-53). Nơi ngoài phạm vi trả 404. Không có nút giao việc (BR-219).
/// </summary>
[HasPermission(Perm.TrendView)]
public class IndexModel(TrendService trends, ScopeService scope, KpiAccess access, IClock clock) : PageModel
{
    [BindProperty(SupportsGet = true, Name = "k")] public string? Key { get; set; }
    [BindProperty(SupportsGet = true, Name = "sp")] public int? ProductId { get; set; }
    [BindProperty(SupportsGet = true, Name = "n")] public int? Weeks { get; set; }

    public TrendView View { get; private set; } = null!;
    public bool CanProfile { get; private set; }

    public async Task<IActionResult> OnGetAsync()
    {
        var s = await scope.CurrentAsync();
        var v = await trends.GetAsync(s, Key, ProductId, Weeks, Today);
        if (v is null) return NotFound();
        View = v;
        CanProfile = v.RepId is { } r && await access.CanViewRepProfileAsync(s, r);
        ViewData[PageChrome.SubNav] = s.Role == AppRoles.Admin ? NavMenu.MarketTabs(s) : NavMenu.ReportTabs;
        ViewData[PageChrome.Crumbs] = v.Crumbs.Count > 1 ? v.Crumbs.Select(c => (c.Title, c.Href is null ? null : c.Href + Keep())).ToList() : null;
        return Page();
    }

    public async Task<IActionResult> OnGetExcelAsync()
    {
        var s = await scope.CurrentAsync();
        var v = await trends.GetAsync(s, Key, ProductId, Weeks, Today);
        if (v is null) return NotFound();
        var bytes = ExcelExportService.Build(TrendService.ExcelTable(v, await trends.WeeklyBuyersAsync(s, v)), "Diễn biến " + v.Title,
            $"{v.Weeks} tuần, từ {v.WeekStarts[0]:dd/MM/yyyy} đến {v.WeekStarts[^1].AddDays(6):dd/MM/yyyy}");
        return File(bytes, ExcelStyle.ContentType, $"DienBien_{Ascii(v.Title)}_{v.WeekStarts[^1]:yyyy-MM-dd}.xlsx");
    }

    /// <summary>Ghim hoặc bỏ ghim nơi đang xem vào danh sách theo dõi của tài khoản, rồi quay lại đúng trang.</summary>
    public async Task<IActionResult> OnPostPinAsync()
    {
        var s = await scope.CurrentAsync();
        if (!await trends.TogglePinAsync(s, Key, ProductId, Today)) return NotFound();
        return Redirect(Link());
    }

    private DateOnly Today => clock.BusinessDate(clock.UtcNow);

    private string Keep() => Weeks is { } n && n != 8 ? "&n=" + n : "";

    /// <summary>Đường dẫn tới một nơi (khóa kèm sản phẩm như trong danh sách theo dõi), giữ khoảng tuần đang xem.</summary>
    public string Link(string? item = null, int? weeks = null, bool excel = false)
    {
        string key; int? product;
        if (item is null) (key, product) = (View?.Key ?? Key ?? "", View?.ProductId ?? ProductId);
        else
        {
            var i = item.IndexOf('|');
            (key, product) = i < 0 ? (item, (int?)null) : (item[..i], int.Parse(item[(i + 1)..], CultureInfo.InvariantCulture));
        }
        var q = new List<string> { "k=" + key };
        if (product is { } p) q.Add("sp=" + p);
        var n = weeks ?? View?.Weeks ?? Weeks ?? 8;
        if (n != 8) q.Add("n=" + n);
        if (excel) q.Add("handler=Excel");
        return "/admin/dien-bien?" + string.Join("&", q);
    }

    private static readonly CultureInfo Vi = CultureInfo.GetCultureInfo("vi-VN");

    public static string Num(decimal v) => v.ToString("#,##0", Vi);

    public static string Signed(int v) => (v > 0 ? "+" : v < 0 ? "−" : "") + Math.Abs(v).ToString("#,##0", Vi);

    /// <summary>"+12,5%", "−3%"; null là "mới bán" (tuần đầu bằng 0).</summary>
    public static readonly Microsoft.AspNetCore.Html.IHtmlContent NewlySold = new Microsoft.AspNetCore.Html.HtmlString("<em class=\"dl up\">mới bán</em>");
    public static string PctText(decimal? v) => v is not { } x ? "mới bán" : (x > 0 ? "+" : x < 0 ? "−" : "") + Math.Abs(x).ToString("0.#", Vi) + "%";

    public static string Cls(decimal v) => v > 0 ? "up" : v < 0 ? "down" : "";

    public static string Share(decimal v) => (v * 100).ToString("0.#", Vi) + "%";

    public static string RangeTitle(int n) => n switch { 26 => "6 tháng", 52 => "1 năm", _ => n + " tuần" };

    /// <summary>Đường nhỏ (SVG) cho danh sách theo dõi, không cần thư viện.</summary>
    public static string Spark(IReadOnlyList<int> data, int delta, int w = 64, int h = 24)
    {
        if (data.Count < 2) return "";
        var (lo, hi) = (data.Min(), data.Max());
        var span = Math.Max(1, hi - lo);
        var pts = string.Join(' ', data.Select((v, i) => FormattableString.Invariant($"{i * (w - 2.0) / (data.Count - 1) + 1:0.#},{h - 2 - (v - lo) * (h - 4.0) / span:0.#}")));
        var color = delta > 0 ? ChartPalette.Up : delta < 0 ? ChartPalette.Down : ChartPalette.Flat;
        return $"<svg class=\"spk\" width=\"{w}\" height=\"{h}\" viewBox=\"0 0 {w} {h}\" aria-hidden=\"true\"><polyline points=\"{pts}\" fill=\"none\" stroke=\"{color}\" stroke-width=\"1.8\" stroke-linejoin=\"round\"/></svg>";
    }

    /// <summary>Màu ô cơ cấu tỷ trọng theo tăng giảm (bảng màu dịu); null là mới bán.</summary>
    public static string Heat(decimal? v) => v switch
    {
        null => "#BFE3DC",
        <= -0.25m => "#EDB1AC", <= -0.10m => "#F4CBC7", < -0.02m => "#F9E3E1",
        <= 0.02m => "#E8ECF2", < 0.10m => "#DCEFE2", < 0.25m => "#BFE2CB", _ => "#9FD3B2",
    };

    /// <summary>Dữ liệu cho wwwroot/js/trend.js: nhãn tuần, số bao, cùng kỳ, từng sản phẩm, dự kiến, phương án, mốc sự kiện.</summary>
    public string ChartJson()
    {
        var v = View;
        var labels = v.WeekStarts.Select(w => w.ToString("dd/MM")).Concat(Enumerable.Range(1, v.Forecast is null ? 0 : 4).Select(i => v.WeekStarts[^1].AddDays(7 * i).ToString("dd/MM"))).ToList();
        return JsonSerializer.Serialize(new
        {
            labels,
            spans = v.WeekStarts.Select(w => $"Tuần {WeekMath.IsoWeek(w)}: {w:dd/MM}–{w.AddDays(6):dd/MM}"),
            n = v.WeekStarts.Count,
            total = v.Series,
            delta = v.Delta,
            lastYear = v.HasLastYear ? v.LastYear : null,
            products = v.Products.Select(p => new { name = p.Name, color = p.Color, data = p.Data, on = v.ProductId is null || v.ProductId == p.Id }),
            forecast = v.Forecast is { } f ? new { values = f.Values, low = f.Low, high = f.High, unreliable = f.Unreliable } : null,
            options = v.Options.Select(o => new { id = o.Id, gain = o.Gain }),
            events = v.Events.Select(e => new { i = e.Index, label = e.Label }),
            colors = new { main = ChartPalette.Main, lastYear = ChartPalette.LastYear, forecast = ChartPalette.Forecast, option = ChartPalette.Option },
        });
    }

    private static string Ascii(string s)
    {
        var sb = new StringBuilder();
        foreach (var ch in s.Normalize(NormalizationForm.FormD))
        {
            if (CharUnicodeInfo.GetUnicodeCategory(ch) == UnicodeCategory.NonSpacingMark) continue;
            var c = ch switch { 'đ' => 'd', 'Đ' => 'D', _ => ch };
            if (char.IsAsciiLetterOrDigit(c)) sb.Append(c);
        }
        return sb.Length == 0 ? "DienBien" : sb.ToString();
    }
}
