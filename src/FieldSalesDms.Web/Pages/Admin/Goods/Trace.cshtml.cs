using System.Globalization;
using FieldSalesDms.Web.Domain;
using FieldSalesDms.Web.Services;
using FieldSalesDms.Web.Services.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;

namespace FieldSalesDms.Web.Pages.Admin.Goods;

/// <summary>
/// A40 Truy xuất hàng (BR-215, BR-222): đường đi của hàng, hai kiểu xem (vào và ra ở nhà phân phối; chuyên viên nhập rồi bán cho ai), xuất Excel từng dòng bán kèm lần nhập.
/// Giám sát chỉ thấy phân hiệu mình, không có nút chọn tỉnh khác (BR-53).
/// </summary>
[HasPermission(Perm.TraceView)]
public class TraceModel(TraceService trace, ScopeService scope, StockService stock, IClock clock) : PageModel
{
    public const int MaxEntries = 300;

    [BindProperty(SupportsGet = true, Name = "tu")] public DateOnly? FromInput { get; set; }
    [BindProperty(SupportsGet = true, Name = "den")] public DateOnly? ToInput { get; set; }
    [BindProperty(SupportsGet = true, Name = "tinh")] public int? ProvinceId { get; set; }
    [BindProperty(SupportsGet = true, Name = "npp")] public int? DistributorId { get; set; }
    [BindProperty(SupportsGet = true, Name = "sp")] public int? ProductId { get; set; }
    [BindProperty(SupportsGet = true, Name = "cv")] public Guid? RepId { get; set; }
    [BindProperty(SupportsGet = true, Name = "q")] public string? Search { get; set; }
    [BindProperty(SupportsGet = true, Name = "xem")] public string? View { get; set; }

    public DateOnly From { get; private set; }
    public DateOnly To { get; private set; }
    public string? Error { get; private set; }
    public string AsOfText { get; private set; } = "";
    public TraceResult Result { get; private set; } = null!;
    public List<(int Id, string Name)> Provinces { get; private set; } = [];
    public List<(int Id, string Name)> Distributors { get; private set; } = [];
    public List<(int Id, string Name)> Products { get; private set; } = [];
    public List<(Guid Id, string Name)> Reps { get; private set; } = [];
    public bool RepView => View == "chuyen-vien";

    public async Task OnGetAsync()
    {
        var s = await LoadAsync();
        Result = await trace.GetAsync(s, Filter());
        AsOfText = trace.AsOf(To);
    }

    /// <summary>Mỗi dòng bán (hoặc điều chỉnh giảm) một dòng cho mỗi lần nhập mà nó lấy từ đó (BR-215).</summary>
    public async Task<IActionResult> OnGetExportAsync()
    {
        var s = await LoadAsync();
        if (Error is not null) return BadRequest(Error);
        var r = await trace.GetAsync(s, Filter());
        var rows = r.Sales.OrderBy(x => x.AtUtc).SelectMany(x => (x.Sources.Count == 0 ? [new TraceSource(null, x.Quantity)] : x.Sources).Select(src => new object?[]
        {
            clock.ToLocal(x.AtUtc).ToString("dd/MM/yyyy HH:mm", CultureInfo.InvariantCulture), x.RepName, x.OutletName, x.ProductName, src.Quantity,
            src.Lot is { } l ? l.Date.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture) : "Chưa có lần nhập",
            src.Lot is { IsAdjustment: true } ? "Điều chỉnh tăng" : src.Lot?.DistributorName, src.Lot?.WarehouseName, src.Lot?.NearestShipment,
        }));
        return File(ExcelExportService.Table("Truy xuất hàng",
            ["Ngày giờ bán", "Chuyên viên", "Điểm bán", "Sản phẩm", "Số bao", "Từ lần nhập ngày", "Nhà phân phối", "Kho", "Chuyến công ty xuất gần nhất trước đó"], rows),
            ExcelStyle.ContentType, $"TruyXuatHang_{From:yyyyMMdd}_{To:yyyyMMdd}.xlsx");
    }

    private async Task<UserScope> LoadAsync()
    {
        var s = await scope.CurrentAsync();
        var today = clock.BusinessDate(clock.UtcNow);
        (From, To) = (new DateOnly(today.Year, today.Month, 1), today);
        if (FromInput is { } a && ToInput is { } b)
        {
            if (a > b) Error = DateRanges.StartAfterEnd;
            else (From, To) = (a, b);
        }
        var distributors = await scope.Distributors(s).Where(d => d.Status != DistributorStatus.Registering)
            .Select(d => new { d.Id, d.Name, d.ProvinceId, Province = d.Province.Name }).OrderBy(d => d.Name).ToListAsync();
        Provinces = distributors.Select(d => (d.ProvinceId, d.Province)).Distinct().OrderBy(p => p.Province).ToList();
        if (ProvinceId is { } p && Provinces.All(x => x.Id != p)) ProvinceId = null;
        Distributors = distributors.Where(d => ProvinceId == null || d.ProvinceId == ProvinceId).Select(d => (d.Id, d.Name)).ToList();
        if (DistributorId is { } d && Distributors.All(x => x.Id != d)) DistributorId = null;
        Products = (await stock.ReceivableProductsAsync()).Select(x => (x.Id, x.Name)).ToList();
        if (ProductId is { } sp && Products.All(x => x.Id != sp)) ProductId = null;
        Reps = (await scope.Reps(s).Where(u => ProvinceId == null || (u.Branch != null && u.Branch.ProvinceId == ProvinceId))
            .OrderBy(u => u.FullName).Select(u => new { u.Id, u.FullName }).ToListAsync()).Select(u => (u.Id, u.FullName)).ToList();
        if (RepId is { } rep && Reps.All(x => x.Id != rep)) RepId = null;
        return s;
    }

    private TraceFilter Filter() => new(From, To, ProvinceId, DistributorId, RepView ? RepId : null, ProductId, RepView ? Search : null);

    public string Query(string? view = null, int? province = -1, bool export = false)
    {
        var q = new List<string> { $"tu={From:yyyy-MM-dd}", $"den={To:yyyy-MM-dd}" };
        if (export) q.Insert(0, "handler=Export");
        var p = province == -1 ? ProvinceId : province;
        if (p is { } pid) q.Add("tinh=" + pid);
        if (province == -1 && DistributorId is { } d) q.Add("npp=" + d);
        if (ProductId is { } sp) q.Add("sp=" + sp);
        var v = view ?? View;
        if (v == "chuyen-vien") { q.Add("xem=chuyen-vien"); if (RepId is { } r && province == -1) q.Add("cv=" + r); if (!string.IsNullOrWhiteSpace(Search)) q.Add("q=" + Uri.EscapeDataString(Search)); }
        return "/admin/hang-hoa/truy-xuat?" + string.Join("&", q);
    }

    public string Time(DateTime utc) => clock.ToLocal(utc).ToString("HH:mm", CultureInfo.InvariantCulture);
    public string DayName(DateOnly d) => $"{WeekdayName(d)} {d:dd/MM/yyyy}" + (d == clock.BusinessDate(clock.UtcNow) ? ", hôm nay" : "");
    private static string WeekdayName(DateOnly d) => d.DayOfWeek switch
    {
        DayOfWeek.Monday => "Thứ Hai", DayOfWeek.Tuesday => "Thứ Ba", DayOfWeek.Wednesday => "Thứ Tư", DayOfWeek.Thursday => "Thứ Năm",
        DayOfWeek.Friday => "Thứ Sáu", DayOfWeek.Saturday => "Thứ Bảy", _ => "Chủ nhật",
    };

    public static string N(long v) => v.ToString("N0", CultureInfo.GetCultureInfo("vi-VN"));

    // Cột nhỏ theo ngày (như bản mẫu A40): cột lên là công ty xuất vào kho, cột xuống là chuyên viên nhập ra. Cùng thang cho mọi nhà phân phối để so được.
    public const int LaneW = 360;
    private static string F(double v) => v.ToString("0.#", CultureInfo.InvariantCulture);
    private double LaneX(DateOnly d) { var n = Math.Max(1, To.DayNumber - From.DayNumber + 1); return 8 + (d.DayNumber - From.DayNumber + .5) / n * (LaneW - 16); }
    private double LaneBar() => Math.Min(14, (LaneW - 16.0) / Math.Max(1, To.DayNumber - From.DayNumber + 1) * .6);
    public long LaneMax() => Math.Max(1, Result.Books.SelectMany(b => b.Days).Select(d => Math.Max(d.Shipped, d.Received)).DefaultIfEmpty(1).Max());

    public Microsoft.AspNetCore.Html.IHtmlContent Lane(TraceBook b, long max)
    {
        const int h = 64, m = 32;
        // Thang căn bậc hai: lần nhập vài chục bao vẫn thấy được cạnh chuyến xuất vài nghìn bao; số đúng nằm trong gợi ý và nhãn
        double Z(long v) => Math.Max(3, Math.Sqrt((double)v / max) * 26.0);
        var bw = LaneBar(); var labels = To.DayNumber - From.DayNumber < 32;
        var sb = new System.Text.StringBuilder($"<svg class=\"tr-lane\" viewBox=\"0 0 {LaneW} {h}\" role=\"img\" aria-label=\"{System.Net.WebUtility.HtmlEncode(b.Row.Name)}: công ty xuất {b.Shipments.Count} phiếu, chuyên viên nhập {b.Days.Count(d => d.Received > 0)} ngày\"><line x1=\"0\" x2=\"{LaneW}\" y1=\"{m}\" y2=\"{m}\"/>");
        foreach (var d in b.Days)
        {
            var x = LaneX(d.Date) - bw / 2;
            if (d.Shipped > 0)
            {
                var tip = $"Công ty xuất {N(d.Shipped)} bao|{WeekdayName(d.Date)} {d.Date:dd/MM}, phiếu {string.Join(", ", d.DocNos)}";
                sb.Append($"<rect class=\"in\" x=\"{F(x)}\" y=\"{F(m - Z(d.Shipped))}\" width=\"{F(bw)}\" height=\"{F(Z(d.Shipped))}\" rx=\"2\" data-tt=\"{System.Net.WebUtility.HtmlEncode(tip)}\"/>");
                if (labels) sb.Append($"<text x=\"{F(x + bw / 2)}\" y=\"{F(m - Z(d.Shipped) - 3)}\">{N(d.Shipped)}</text>");
            }
            if (d.Received > 0)
            {
                var tip = $"Chuyên viên nhập {N(d.Received)} bao|{WeekdayName(d.Date)} {d.Date:dd/MM}|{string.Join(", ", d.ByRep.Select(r => $"{r.Rep} {N(r.Qty)}"))}";
                sb.Append($"<rect class=\"out\" x=\"{F(x)}\" y=\"{m + 1}\" width=\"{F(bw)}\" height=\"{F(Z(d.Received))}\" rx=\"2\" data-tt=\"{System.Net.WebUtility.HtmlEncode(tip)}\"/>");
            }
        }
        return new Microsoft.AspNetCore.Html.HtmlString(sb.Append("</svg>").ToString());
    }

    /// <summary>Mốc ngày trên đầu cột: đầu, cuối và vài ngày giữa.</summary>
    public Microsoft.AspNetCore.Html.IHtmlContent LaneAxis()
    {
        var n = To.DayNumber - From.DayNumber + 1; var step = Math.Max(1, (int)Math.Ceiling(n / 6.0));
        var sb = new System.Text.StringBuilder($"<svg class=\"tr-lane tr-axis\" viewBox=\"0 0 {LaneW} 16\" aria-hidden=\"true\">");
        for (var i = 0; i < n; i += step) { var d = From.AddDays(i); sb.Append($"<text x=\"{F(LaneX(d))}\" y=\"12\">{d:d/M}</text>"); }
        return new Microsoft.AspNetCore.Html.HtmlString(sb.Append("</svg>").ToString());
    }
    public static string LotPlace(TraceLot l) => l.IsAdjustment ? "điều chỉnh tăng" : $"{l.DistributorName}, {l.WarehouseName}";

    /// <summary>Dòng thời gian của kiểu xem chuyên viên: lần nhập trong kỳ và lần bán, mới nhất ở trên.</summary>
    public IReadOnlyList<(DateTime At, TraceLot? Lot, TraceSale? Sale)> Timeline() =>
        Result.Lots.Where(l => !l.BeforePeriod && (string.IsNullOrWhiteSpace(Search) || Result.Sales.Any(x => x.Sources.Any(src => src.Lot?.Key == l.Key))))
            .Select(l => (l.AtUtc, (TraceLot?)l, (TraceSale?)null))
            .Concat(Result.Sales.Select(x => (x.AtUtc, (TraceLot?)null, (TraceSale?)x)))
            .OrderByDescending(x => x.Item1).Take(MaxEntries).ToList();

    public IEnumerable<(TraceSale Sale, int Qty)> UsesOf(TraceLot lot) =>
        Result.Sales.SelectMany(x => x.Sources.Where(src => src.Lot?.Key == lot.Key).Select(src => (x, src.Quantity))).OrderBy(x => x.x.AtUtc);
}
