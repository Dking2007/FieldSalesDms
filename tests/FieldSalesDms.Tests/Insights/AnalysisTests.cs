using System.Net;
using FieldSalesDms.Tests.M6;
using FieldSalesDms.Web.Domain;
using FieldSalesDms.Web.Services;
using FieldSalesDms.Web.Services.Insights;
using Microsoft.EntityFrameworkCore;
using static FieldSalesDms.Tests.M6.KpiScenario;

namespace FieldSalesDms.Tests.Insights;

/// <summary>Phân tích và dẫn chứng (A39): độ ưa chuộng sản phẩm (BR-196), phát hiện có dẫn chứng (BR-197).</summary>
[Collection(nameof(AppCollection))]
public class AnalysisTests(AppFixture app)
{
    private const string Url = "/admin/bao-cao/phan-tich";
    private static readonly DateOnly Today = new(2026, 11, 30);
    private static readonly (int Id, string Name)[] Products = [(1, "Sản phẩm A"), (2, "Sản phẩm B")];

    private static PreferenceView View(IReadOnlyList<Purchase> buys, IReadOnlyDictionary<int, string> groups, int min = 2, IReadOnlyList<IReadOnlySet<int>>? baskets = null) =>
        AnalysisService.Preference(buys, baskets ?? [], new Dictionary<int, long> { [1] = 30, [2] = 10 }, Products, groups, Today, min);

    [Fact]
    public void BR196_frequent_is_two_buying_days_over_open_outlets_of_the_group()
    {
        var groups = new Dictionary<int, string> { [1] = "Cửa hàng", [2] = "Cửa hàng", [3] = "Tạp hóa", [4] = "Tạp hóa", [5] = "Đại lý" };
        var v = View([new(1, 1, Today.AddDays(-20)), new(1, 1, Today.AddDays(-10)), new(2, 1, Today.AddDays(-5)), new(3, 1, Today.AddDays(-30)), new(3, 1, Today.AddDays(-16)), new(5, 1, Today)], groups);
        var row = Assert.Single(v.Rows);
        Assert.Equal((2, 1, 50m), (Cell(v, row, "Cửa hàng").Outlets, Cell(v, row, "Cửa hàng").Frequent, Cell(v, row, "Cửa hàng").Percent));
        Assert.Equal(50m, Cell(v, row, "Tạp hóa").Percent); // điểm 4 chưa mua lần nào vẫn nằm ở mẫu số
        Assert.Null(Cell(v, row, "Đại lý").Percent); // một điểm, dưới ngưỡng: chưa đủ số liệu
        Assert.Equal(50m, row.Rebuy); // 2 trong 4 điểm đã mua có mua lại
        Assert.Equal(12, row.CycleDays); // trung vị của 10 và 14 ngày
        Assert.Equal(75m, row.Share);
    }

    private static PreferenceCell Cell(PreferenceView v, PreferenceRow r, string group) => r.Cells[v.Groups.ToList().IndexOf(group)];

    [Fact]
    public void BR196_switch_needs_45_days_without_a_and_first_b_after_last_a()
    {
        var groups = Enumerable.Range(1, 3).ToDictionary(i => i, _ => "Tạp hóa");
        var v = View([
            new(1, 1, Today.AddDays(-60)), new(1, 2, Today.AddDays(-20)), // đổi thật
            new(2, 1, Today.AddDays(-40)), new(2, 2, Today.AddDays(-20)), // A mới ngừng 40 ngày
            new(3, 2, Today.AddDays(-70)), new(3, 1, Today.AddDays(-60)), new(3, 2, Today.AddDays(-5)), // đã mua B từ trước
        ], groups);
        Assert.Equal(new ProductSwitch("Sản phẩm A", "Sản phẩm B", 1), Assert.Single(v.Switches));
    }

    [Fact]
    public void BR196_pair_is_share_of_slips_holding_both()
    {
        var v = View([], new Dictionary<int, string>(), baskets: [new HashSet<int> { 1, 2 }, new HashSet<int> { 1 }, new HashSet<int> { 2 }, new HashSet<int> { 1 }]);
        Assert.Equal(new ProductPair("Sản phẩm A", "Sản phẩm B", 25m), Assert.Single(v.Pairs));
    }

    [Theory]
    [InlineData(new[] { 10, 9, 8, 7 }, 3)]
    [InlineData(new[] { 10, 9, 12, 7 }, 1)]
    [InlineData(new[] { 5, 5 }, 0)]
    [InlineData(new int[0], 0)]
    public void BR197_decline_run_counts_weeks_from_the_last(int[] weeks, int run) => Assert.Equal(run, AnalysisService.DeclineRun(weeks));

    [Fact]
    public void BR197_opportunity_has_evidence_and_needs_a_clear_lead()
    {
        PreferenceView Two(decimal a, decimal b) => new(["Cửa hàng", "Tạp hóa"], [new(2, "Sản phẩm B", 1, [new(40, 20, a), new(40, 8, b)], 60m, 9, 20m)], [], []);
        var f = AnalysisService.Opportunity(Two(50, 20));
        Assert.NotNull(f);
        Assert.Contains("cửa hàng", f.Title);
        Assert.True(f.Evidence.Count >= 2);
        Assert.Single(f.Bars, b => b.On);
        Assert.Null(AnalysisService.Opportunity(Two(21, 20)));
    }

    [Fact]
    public void BR197_chain_finding_lists_distributors_below_five_days()
    {
        static DistributorChainRow Row(string name, long stock, decimal? days, params ChainFlag[] flags) => new(1, name, "Lạng Sơn", DistributorStatus.Active, 0, 100, 80, stock, days, 80, flags, null);
        static ChainSummary Sum(params DistributorChainRow[] rows) => new(0, 0, 0, 0, rows.Sum(r => r.Stock), 0, 0, 0, 0, rows, []);
        var low = AnalysisService.Chain(Sum(Row("NPP Một", 50, 2), Row("NPP Hai", 900, 20)))!;
        Assert.Contains("1 nhà phân phối sắp hết hàng", low.Title);
        Assert.True(low.Evidence.Count >= 2);
        Assert.Contains("NPP Một", low.Evidence[0].Label);
        Assert.Contains("hàng đọng", AnalysisService.Chain(Sum(Row("NPP Hai", 900, 60, ChainFlag.OverStock)))!.Title);
        Assert.Null(AnalysisService.Chain(Sum(Row("NPP Hai", 900, 20))));
    }

    [Fact]
    public async Task BR197_hiding_a_finding_is_personal_and_audited()
    {
        var admin = await app.UserIdAsync(M6Kit.Admin);
        var key = $"risk-{Guid.NewGuid():N}|2026-11";
        using var _ = app.Clock.Freeze(Vn(Today, 10));
        await app.AsAsync<AnalysisService, int>(admin, async (a, s) => { await a.HideAsync(s, key, "Bắc Giang giảm"); return 0; });
        var log = await Db(app, db => db.AuditLogs.AsNoTracking().SingleAsync(l => l.Entity == "Finding" && l.Key == key));
        Assert.Equal((admin, "Ẩn phát hiện: Bắc Giang giảm"), (log.UserId, log.Reason));
        Assert.Contains(key, await app.AsAsync<UserPreferenceService, string?>(admin, (p, s) => p.GetAsync(s.UserId, "AnalysisHidden")) ?? "");
        Assert.DoesNotContain(key, await app.AsAsync<UserPreferenceService, string?>(await app.UserIdAsync(M6Kit.Analyst), (p, s) => p.GetAsync(s.UserId, "AnalysisHidden")) ?? "");
        await app.AsAsync<AnalysisService, int>(admin, async (a, s) => { await a.ShowAllAsync(s); return 0; });
        Assert.Equal("", await app.AsAsync<UserPreferenceService, string?>(admin, (p, s) => p.GetAsync(s.UserId, "AnalysisHidden")) ?? "");
    }

    [Fact]
    public async Task BR213_analysis_opens_for_market_view_only()
    {
        var k = await TravelKit.CreateAsync(app);
        using var _ = app.Clock.Freeze(Vn(TravelKit.Day.AddDays(3), 10));
        var admin = await app.ClientAsync(M6Kit.Admin);
        foreach (var q in new[] { "", "?ky=quy&nhom=tinh", "?ky=nam", "?ky=khong-co", "?handler=Excel" }) Assert.Equal(HttpStatusCode.OK, (await admin.GetAsync(Url + q)).StatusCode);
        Assert.Contains("Độ trung thành", WebUtility.HtmlDecode(await admin.GetStringAsync(Url)));
        M6Kit.AssertDenied(await (await app.ClientAsync((await app.NewSupervisorAsync(k.BranchId)).PhoneNumber!)).GetAsync(Url));
    }
}
