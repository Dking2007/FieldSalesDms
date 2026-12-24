using System.Globalization;
using FieldSalesDms.Web.Domain;
using FieldSalesDms.Web.Services;
using FieldSalesDms.Web.Services.Authorization;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;

namespace FieldSalesDms.Web.Pages.Admin.Goods;

/// <summary>
/// A36 Chuỗi hàng (BR-186, BR-190, BR-222): công ty xuất → nhà phân phối bán ra → chuyên viên nhập → chuyên viên bán, phần còn lại ở mỗi tầng,
/// từng nhà phân phối có cờ, 12 tuần gần nhất. Quyền "Báo cáo, luồng hàng, chuỗi hàng" (BR-213), số theo phạm vi người xem (BR-53).
/// </summary>
[HasPermission(Perm.ReportsView)]
public class ChainModel(SupplyChainService chain, ScopeService scope, StockService stock, IClock clock) : PageModel
{
    [Microsoft.AspNetCore.Mvc.BindProperty(SupportsGet = true, Name = "ky")] public string? Period { get; set; }
    [Microsoft.AspNetCore.Mvc.BindProperty(SupportsGet = true, Name = "tu")] public DateOnly? FromInput { get; set; }
    [Microsoft.AspNetCore.Mvc.BindProperty(SupportsGet = true, Name = "den")] public DateOnly? ToInput { get; set; }
    [Microsoft.AspNetCore.Mvc.BindProperty(SupportsGet = true, Name = "tinh")] public int? ProvinceId { get; set; }
    [Microsoft.AspNetCore.Mvc.BindProperty(SupportsGet = true, Name = "sp")] public int? ProductId { get; set; }

    public DateOnly From { get; private set; }
    public DateOnly To { get; private set; }
    public DateOnly Today { get; private set; }
    public string AsOfText { get; private set; } = "";
    public ChainSummary Summary { get; private set; } = null!;
    public List<(int Id, string Name)> Provinces { get; private set; } = [];
    public List<(int Id, string Name)> Products { get; private set; } = [];
    public bool CanTrace { get; private set; }
    public string? Error { get; private set; }

    public async Task OnGetAsync()
    {
        var s = await scope.CurrentAsync();
        Today = clock.BusinessDate(clock.UtcNow);
        CanTrace = s.Can(Perm.TraceView);
        (From, To) = SupplyChainService.Range(Period, Today);
        if (FromInput is { } a && ToInput is { } b)
        {
            if (a > b) Error = DateRanges.StartAfterEnd;
            else (From, To, Period) = (a, b, "khac");
        }
        Provinces = (await scope.Distributors(s).Select(d => new { d.ProvinceId, d.Province.Name }).Distinct().ToListAsync())
            .OrderBy(p => p.Name).Select(p => (p.ProvinceId, p.Name)).ToList();
        if (ProvinceId is { } pid && Provinces.All(p => p.Id != pid)) ProvinceId = null;
        Products = (await stock.ReceivableProductsAsync()).Select(p => (p.Id, p.Name)).ToList();
        if (ProductId is { } prod && Products.All(p => p.Id != prod)) ProductId = null;
        Summary = await chain.GetAsync(s, new ChainFilter(From, To, ProvinceId, ProductId));
        var now = clock.ToLocal(clock.UtcNow);
        AsOfText = To >= Today ? $"tính đến {now:HH:mm} hôm nay, gồm cả hàng bán hôm nay" : $"tính đến hết ngày {To:dd/MM/yyyy}";
    }

    public string Query(string? period = null, int? province = -1, bool keepDates = true)
    {
        var q = new List<string>();
        if (period is not null) q.Add("ky=" + period);
        else if (keepDates && Period == "khac") q.AddRange([$"tu={From:yyyy-MM-dd}", $"den={To:yyyy-MM-dd}"]);
        else if (Period is not null) q.Add("ky=" + Period);
        var p = province == -1 ? ProvinceId : province;
        if (p is { } id) q.Add("tinh=" + id);
        if (ProductId is { } sp) q.Add("sp=" + sp);
        return "?" + string.Join("&", q);
    }

    public string PeriodKey => Period is "quy" or "nam" or "khac" ? Period : "thang";

    public static string N(long v) => v.ToString("N0", Vi);
    public static string Pct(decimal? share) => share is { } x ? Math.Round(x * 100).ToString("N0", Vi) + "%" : "—";
    public static string Days(decimal? d) => d is { } x ? Math.Round(x).ToString("N0", Vi) : "—";
    public static string Inv(double v) => v.ToString("0.#", CultureInfo.InvariantCulture);

    private static readonly CultureInfo Vi = CultureInfo.GetCultureInfo("vi-VN");
}
