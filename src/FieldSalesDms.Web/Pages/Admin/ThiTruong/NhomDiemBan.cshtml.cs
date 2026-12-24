using FieldSalesDms.Web.Domain;
using FieldSalesDms.Web.Services;
using FieldSalesDms.Web.Services.Authorization;
using FieldSalesDms.Web.Services.Insights;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace FieldSalesDms.Web.Pages.Admin.ThiTruong;

/// <summary>
/// Thị trường, tab "Nhóm điểm bán" (market-intelligence §2.3–2.7): năm nhóm theo thói quen mua, nơi còn dư địa, điểm có khả năng thôi mua,
/// áp lực cạnh tranh, mặt hàng hay lấy cùng nhau. Chỉ số liệu để đọc: không giao việc (BR-219), không đề xuất khuyến mại (BR-169), không sửa chiến lược nhóm (BR-220).
/// </summary>
[HasPermission(Perm.MarketView)]
public class NhomDiemBanModel(SegmentService segments, OpportunityService opportunities, ChurnService churn, AffinityService affinity, ScopeService scope) : PageModel
{
    public const int GapTop = 5, ChurnTop = 10;

    public SegmentView Segments { get; private set; } = null!;
    public IReadOnlyList<CommuneGap> Gaps { get; private set; } = [];
    public ChurnView Churn { get; private set; } = null!;
    public IReadOnlyList<CompetitionPressure> Pressure { get; private set; } = [];
    public IReadOnlyList<AffinityPair> Pairs { get; private set; } = [];

    public async Task OnGetAsync()
    {
        var s = await scope.CurrentAsync();
        Segments = await segments.GetAsync(s);
        Gaps = await opportunities.GetCommuneGapsAsync(s, GapTop);
        Churn = await churn.GetAsync(s, ChurnTop);
        Pressure = await opportunities.GetCompetitionPressureAsync(s);
        Pairs = await affinity.GetPairsAsync(s);
        ViewData[PageChrome.SubNav] = NavMenu.MarketTabs(s);
    }
}
