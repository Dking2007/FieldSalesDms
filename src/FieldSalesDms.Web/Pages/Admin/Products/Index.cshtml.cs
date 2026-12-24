using FieldSalesDms.Web.Domain;
using FieldSalesDms.Web.Services;
using FieldSalesDms.Web.Services.Authorization;
using FieldSalesDms.Web.Services.Insights;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;

namespace FieldSalesDms.Web.Pages.Admin.Products;

/// <summary>
/// A18: thẻ từng mặt hàng và sức bán của mặt hàng đang chọn; sản phẩm có ngày ra mắt thêm phần độ phủ (BR-85, BR-86): trong phạm vi so với toàn phòng,
/// theo phân hiệu và chuyên viên, phản hồi thị trường, danh sách điểm chưa có.
/// </summary>
[HasPermission(Perm.CatalogView)]
public class IndexModel(CoverageService coverage, ProductOverviewService overview, ProductHealthService health, AdoptionService adoption, AffinityService affinity, ScopeService scope, IClock clock) : PageModel
{
    [BindProperty(SupportsGet = true, Name = "sp")] public int? ProductId { get; set; }
    [BindProperty(SupportsGet = true, Name = "phanHieu")] public int? BranchId { get; set; }
    [BindProperty(SupportsGet = true, Name = "p")] public int PageNo { get; set; } = 1;

    public ProductOverview Overview { get; private set; } = null!;
    /// <summary>Đánh giá từng mặt hàng (BR-223).</summary>
    public IReadOnlyList<ProductHealthRow> Health { get; private set; } = [];
    public ProductHealthRow? Mine => Health.FirstOrDefault(h => h.ProductId == ProductId);
    /// <summary>Mặt hàng thường được lấy cùng mặt hàng đang chọn (market-intelligence §2.5).</summary>
    public IReadOnlyList<(string Name, double Lift, int Outlets)> Together { get; private set; } = [];
    public AdoptionView? Adoption { get; private set; }
    public ProspectRanking? Prospects { get; private set; }
    public CoverageResult? ByBranch { get; private set; }
    public CoverageResult? ByRep { get; private set; }
    public IReadOnlyList<FeedbackShare> Feedback { get; private set; } = [];
    public PagedList<OutletBrief>? Missing { get; private set; }
    public List<Branch> Branches { get; private set; } = [];
    public bool AllBranches { get; private set; }
    /// <summary>Trưởng phòng mở từ mục Thị trường (tab Sản phẩm); Giám sát mở từ mục Sản phẩm & thông báo.</summary>
    public IReadOnlyList<NavMenu.Item> Tabs { get; private set; } = NavMenu.ProductTabs;

    public async Task<IActionResult> OnGetAsync()
    {
        var s = await scope.CurrentAsync();
        var today = clock.BusinessDate(clock.UtcNow);
        Overview = await overview.GetAsync(s, ProductId, today);
        if (ProductId is null && Overview.Cards.Count > 0) Overview = await overview.GetAsync(s, ProductId = Overview.Cards[0].Id, today);
        AllBranches = s.AllBranches;
        if (s.Role == AppRoles.Admin) Tabs = NavMenu.MarketTabs(s);
        if (ProductId is not { } id) return Page();
        if (Overview.Focus is null) return NotFound();
        Health = await health.GetAsync(s, today);
        Together = (await affinity.GetPairsAsync(s, today)).Where(p => p.ProductA == id || p.ProductB == id).Select(p => (p.ProductA == id ? p.NameB : p.NameA, p.Lift, p.Both)).Take(2).ToList();

        ByBranch = await coverage.ForProductAsync(s, id, CoverageGroup.Branch, today);
        // Không có ngày ra mắt: chỉ có phần sức bán; còn nhiều điểm chưa lấy thì thêm danh sách điểm đó
        if (ByBranch is null && Mine?.Verdict != ProductVerdict.RoomToGrow) return Page();
        if (ByBranch is not null)
        {
            ByRep = await coverage.ForProductAsync(s, id, CoverageGroup.Rep, today);
            Feedback = await coverage.FeedbackAsync(s, id);
            Adoption = await adoption.GetAsync(s, id, today);
        }
        BranchId = BranchFilter.Resolve(Request, "phanHieu", BranchId, s);
        Prospects = await health.ProspectsAsync(s, id, today);
        Missing = await coverage.NotYetBoughtAsync(s, id, BranchId, PageNo, Prospects.Reliable ? Prospects.Chance : null);
        Branches = await scope.Branches(s).Where(b => b.IsActive).OrderBy(b => b.Name).ToListAsync();
        return Page();
    }

    public static string FeedbackLabel(ProductFeedback f) => f switch
    {
        ProductFeedback.Interested => "Quan tâm, chưa lấy",
        ProductFeedback.TooExpensive => "Chê giá",
        ProductFeedback.NotAware => "Chưa biết sản phẩm",
        _ => "Không có nhu cầu",
    };

    /// <summary>Nhãn kèm hướng đi khi nhịp 12 tuần đã rõ: "Trụ cột, đang giảm".</summary>
    public static (string Label, string Icon, string Tone) Look(ProductHealthRow h)
    {
        var l = Look(h.Verdict);
        return h.Verdict is ProductVerdict.NotEnough or ProductVerdict.Trial ? l : h.Trend.Call switch
        {
            TrendCall.Down => (l.Label + ", đang giảm", l.Icon, l.Tone is "ok" or "info" ? "warn" : l.Tone),
            TrendCall.Up => (l.Label + ", đang tăng", l.Icon, l.Tone),
            _ => l,
        };
    }

    /// <summary>Nhãn, biểu tượng, tông màu của từng kết quả đánh giá (glossary.md).</summary>
    private static (string Label, string Icon, string Tone) Look(ProductVerdict v) => v switch
    {
        ProductVerdict.Pillar => ("Trụ cột", "trophy", "ok"),
        ProductVerdict.RoomToGrow => ("Còn chỗ mở rộng", "spark", "info"),
        ProductVerdict.LowRepeat => ("Nhiều nơi lấy, ít mua lại", "refresh", "warn"),
        ProductVerdict.Weak => ("Bán yếu", "eye", "bad"),
        ProductVerdict.Trial => ("Đang thử", "flame", "info"),
        _ => ("Chưa đủ số liệu", "help", "mute"),
    };

    public static string TrendText(WeeklyTrend t) => t.Call switch
    {
        TrendCall.Up => $"Tăng {Pct((decimal)Math.Abs(t.WeeklyPct!.Value))} mỗi tuần",
        TrendCall.Down => $"Giảm {Pct((decimal)Math.Abs(t.WeeklyPct!.Value))} mỗi tuần",
        TrendCall.Flat => "Giữ mức",
        _ => "Chưa đủ 6 tuần",
    };

    /// <summary>Câu tóm tắt một mặt hàng, chỉ nêu số liệu (BR-220).</summary>
    public static string Say(ProductHealthRow h)
    {
        if (h.Verdict == ProductVerdict.NotEnough) return $"Mới có {h.Buyers} điểm mua trong 90 ngày, chưa đủ để đánh giá.";
        var text = $"{Pct((decimal)h.Reach)} điểm bán có mua, {Pct((decimal)(h.Repeat ?? 0))} trong số đó mua lại.";
        text += h.Trend.Call switch
        {
            TrendCall.Up => $" 12 tuần qua tăng khoảng {Pct((decimal)h.Trend.WeeklyPct!.Value)} mỗi tuần.",
            TrendCall.Down => $" 12 tuần qua giảm khoảng {Pct((decimal)-h.Trend.WeeklyPct!.Value)} mỗi tuần.",
            TrendCall.Flat => " 12 tuần qua giữ mức, lên xuống nhẹ.",
            _ => " Chưa đủ 6 tuần để biết đang tăng hay giảm.",
        };
        if (h.Trend.Holiday && h.Trend.Call is TrendCall.Up or TrendCall.Down) text += " Khoảng này có tuần quanh Tết nên một phần do mùa vụ.";
        if (h.Borderline) text += " Tỷ lệ mua lại đang sát ngưỡng 50%, có thể đổi nhóm khi thêm số liệu.";
        return text;
    }

    public static string Pct(decimal v) => v.ToString("0.#", System.Globalization.CultureInfo.GetCultureInfo("vi-VN")) + "%";
}
