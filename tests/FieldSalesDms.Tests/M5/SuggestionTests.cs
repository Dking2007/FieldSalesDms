using FieldSalesDms.Tests.M4;
using FieldSalesDms.Web.Domain;
using FieldSalesDms.Web.Services;
using FieldSalesDms.Web.Services.Lifecycle;
using static FieldSalesDms.Tests.M4.M4Data;

namespace FieldSalesDms.Tests.M5;

/// <summary>Gợi ý ghé (BR-134) — hàm thuần xếp thứ tự.</summary>
public class SuggestionRankerTests
{
    private static readonly DateOnly T = new(2026, 12, 18);
    private static readonly LifecycleSettings S = LifecycleSettings.Default;

    private static SuggestionCandidate C(int id, LifecycleStage stage, OutletTier tier = OutletTier.None, decimal revenue = 0, int? visitedDaysAgo = 1,
        DateOnly? next = null, Regularity? reg = Regularity.Regular, int unsold = 0, string? usual = null, string? newProduct = null, string? dropped = null) =>
        new(id, $"Điểm {id}", stage, tier, revenue, visitedDaysAgo is { } d ? T.AddDays(-d) : null, next, reg, unsold, 1, usual, dropped, newProduct);

    private static IReadOnlyList<VisitSuggestion> Rank(params SuggestionCandidate[] c) => VisitSuggestionRanker.Rank(c, T, S);

    [Fact]
    public void BR134_order_at_risk_then_due_to_buy_then_due_by_tier_then_new_then_prospect()
    {
        var list = Rank(
            C(5, LifecycleStage.Prospect, visitedDaysAgo: null),
            C(4, LifecycleStage.New, visitedDaysAgo: 7),
            C(3, LifecycleStage.Active, OutletTier.Gold, visitedDaysAgo: 8),
            C(2, LifecycleStage.Active, OutletTier.Silver, visitedDaysAgo: 3, next: T.AddDays(1)),
            C(1, LifecycleStage.AtRisk, visitedDaysAgo: 2),
            C(6, LifecycleStage.Lost, visitedDaysAgo: 200),
            C(7, LifecycleStage.Closed, visitedDaysAgo: 100),
            C(8, LifecycleStage.Archived, visitedDaysAgo: null));
        Assert.Equal([1, 2, 3, 4, 5], list.Select(x => x.OutletId));
        Assert.Equal([SuggestionReason.AtRisk, SuggestionReason.DueToBuy, SuggestionReason.DueByTier, SuggestionReason.NewlyActive, SuggestionReason.Prospect],
            list.Select(x => x.Reason));
        Assert.Equal("Ghé hỏi lý do", list[0].ActionText);
    }

    [Fact]
    public void BR134_due_to_buy_starts_two_days_before_expected()
    {
        var o = C(1, LifecycleStage.Active, OutletTier.Silver, visitedDaysAgo: 3, next: new DateOnly(2026, 12, 20), usual: "Sản phẩm B 30 bao");
        var on18 = VisitSuggestionRanker.Rank([o], new DateOnly(2026, 12, 18), S);
        Assert.Equal(SuggestionReason.DueToBuy, Assert.Single(on18).Reason);
        Assert.Equal("Đến hạn lấy hàng · gợi ý: Sản phẩm B 30 bao", on18[0].ActionText);
        Assert.Empty(VisitSuggestionRanker.Rank([o with { LastVisit = new DateOnly(2026, 12, 14) }], new DateOnly(2026, 12, 17), S));
    }

    [Fact]
    public void BR134_random_buyer_has_no_due_to_buy() =>
        Assert.Empty(Rank(C(1, LifecycleStage.Active, OutletTier.Silver, visitedDaysAgo: 3, next: T, reg: Regularity.Random)));

    [Fact]
    public void BR134_within_group_larger_revenue_first()
    {
        var list = Rank(C(1, LifecycleStage.AtRisk, revenue: 1_000_000), C(2, LifecycleStage.AtRisk, revenue: 5_000_000), C(3, LifecycleStage.AtRisk, revenue: 1_000_000, visitedDaysAgo: 9));
        Assert.Equal([2, 3, 1], list.Select(x => x.OutletId));
    }

    [Fact]
    public void BR134_prospect_not_suggested_after_max_unsold_visits()
    {
        Assert.Empty(Rank(C(1, LifecycleStage.Prospect, visitedDaysAgo: 40, unsold: 3)));
        Assert.Single(Rank(C(1, LifecycleStage.Prospect, visitedDaysAgo: 30, unsold: 2)));
        Assert.Empty(Rank(C(1, LifecycleStage.Prospect, visitedDaysAgo: 29, unsold: 0))); // 1 lần/tháng
    }

    [Fact]
    public void BR134_untiered_buying_outlet_uses_bronze_frequency_14()
    {
        Assert.Equal(14, VisitSuggestionRanker.FrequencyDays(LifecycleStage.Active, OutletTier.None, S.VisitFrequencyByTier));
        Assert.Equal(7, VisitSuggestionRanker.FrequencyDays(LifecycleStage.Active, OutletTier.Diamond, S.VisitFrequencyByTier));
        Assert.Equal(30, VisitSuggestionRanker.FrequencyDays(LifecycleStage.Prospect, OutletTier.None, S.VisitFrequencyByTier));
        Assert.Empty(Rank(C(1, LifecycleStage.Active, visitedDaysAgo: 13)));
        var due = Assert.Single(Rank(C(1, LifecycleStage.Active, visitedDaysAgo: 16)));
        Assert.Equal((SuggestionReason.DueByTier, 2, "Ghé theo lịch"), (due.Reason, due.DaysLate, due.ActionText));
    }

    [Fact]
    public void BR134_dormant_is_due_by_tier_and_asks_for_reason()
    {
        var x = Assert.Single(Rank(C(1, LifecycleStage.Dormant, visitedDaysAgo: 20)));
        Assert.Equal((SuggestionReason.DueByTier, "Ghé hỏi lý do"), (x.Reason, x.ActionText));
    }

    [Fact]
    public void BR134_action_text_follows_next_best_action_order()
    {
        Assert.Equal("Hỏi vì sao ngừng lấy Sản phẩm A", VisitSuggestionRanker.ActionText(C(1, LifecycleStage.Active, dropped: "Sản phẩm A", newProduct: "Sản phẩm B"), SuggestionReason.DueByTier));
        Assert.Equal("Giới thiệu Sản phẩm B", VisitSuggestionRanker.ActionText(C(1, LifecycleStage.New, newProduct: "Sản phẩm B"), SuggestionReason.NewlyActive));
        Assert.Equal("Ghé chào hàng", VisitSuggestionRanker.ActionText(C(1, LifecycleStage.Prospect), SuggestionReason.Prospect));
    }
}

/// <summary>Gợi ý ghé trong CSDL: phạm vi, điểm đóng cửa, F2 Hôm nay và F7 kế hoạch ngày.</summary>
[Collection(nameof(AppCollection))]
public class SuggestionTests(AppFixture app)
{
    private Task<IReadOnlyList<VisitSuggestion>> Suggest(AppUser caller, Guid repId, int? commune = null) =>
        app.AsUser<OutletLifecycleService, IReadOnlyList<VisitSuggestion>>(caller.Id, (svc, s) => svc.SuggestVisitsAsync(s, repId, Today, commune is { } c ? [c] : null));

    [Fact]
    public async Task BR134_suggestions_respect_scope_rep_sees_only_own_outlets()
    {
        var (mine, other) = (await app.NewRepAsync(), await app.NewRepAsync());
        var x = await app.NewCommuneAsync();
        var a = await app.NewOutletAtAsync(mine.Id, x, name: "Của tôi");
        var b = await app.NewOutletAtAsync(other.Id, x, name: "Của người khác");
        foreach (var id in new[] { a, b }) await app.EditOutlet(id, o => o.LifecycleStage = LifecycleStage.AtRisk);

        var list = await Suggest(mine, mine.Id, x);
        Assert.Equal([a], list.Select(s => s.OutletId));
        Assert.Empty(await Suggest(mine, other.Id, x));
    }

    [Fact]
    public async Task BR138_closed_outlet_excluded_from_suggestions()
    {
        var rep = await app.NewRepAsync();
        var x = await app.NewCommuneAsync();
        var open = await app.NewOutletAtAsync(rep.Id, x);
        var closed = await app.NewOutletAtAsync(rep.Id, x);
        var lost = await app.NewOutletAtAsync(rep.Id, x);
        await app.EditOutlet(open, o => o.LifecycleStage = LifecycleStage.AtRisk);
        await app.EditOutlet(closed, o => o.LifecycleStage = LifecycleStage.Closed);
        await app.EditOutlet(lost, o => o.LifecycleStage = LifecycleStage.Lost);
        Assert.Equal([open], (await Suggest(rep, rep.Id, x)).Select(s => s.OutletId));
    }

    [Fact]
    public async Task F2_shows_at_risk_outlet_before_due_outlet()
    {
        var rep = await app.NewRepAsync();
        var x = await app.NewCommuneAsync();
        var due = await app.NewOutletAtAsync(rep.Id, x, name: "Điểm Đến Hạn", lastVisitAtUtc: Now.AddDays(-30));
        var risk = await app.NewOutletAtAsync(rep.Id, x, name: "Điểm Nguy Cơ", lastVisitAtUtc: Now.AddDays(-2));
        await app.EditOutlet(due, o => (o.LifecycleStage, o.NextExpectedSaleAt, o.Regularity, o.Revenue90d) = (LifecycleStage.Active, Today, Regularity.Regular, 9_000_000));
        await app.EditOutlet(risk, o => o.LifecycleStage = LifecycleStage.AtRisk);
        await app.PlanAsync(rep.Id, Today, [x], []);

        using var _ = app.Clock.Freeze(Now);
        var c = await app.ClientAsync(rep.UserName!);
        var html = await c.GetStringAsync("/field");
        var (r, d) = (html.IndexOf("Điểm Nguy Cơ", StringComparison.Ordinal), html.IndexOf("Điểm Đến Hạn", StringComparison.Ordinal));
        Assert.True(r >= 0 && d > r, html);
        Assert.Contains("Ghé hỏi lý do", html);
        Assert.Contains("Đến hạn lấy hàng", html);
    }

    [Fact]
    public async Task F7_plan_day_suggestions_put_lifecycle_priority_first()
    {
        var rep = await app.NewRepAsync();
        var x = await app.NewCommuneAsync();
        var never = await app.NewOutletAtAsync(rep.Id, x, name: "Chưa ghé");
        var risk = await app.NewOutletAtAsync(rep.Id, x, name: "Có nguy cơ", lastVisitAtUtc: Now.AddDays(-1));
        var recent = await app.NewOutletAtAsync(rep.Id, x, name: "Vừa ghé", lastVisitAtUtc: Now.AddDays(-2));
        await app.EditOutlet(risk, o => o.LifecycleStage = LifecycleStage.AtRisk);
        await app.EditOutlet(recent, o => o.LifecycleStage = LifecycleStage.Active);

        using var _ = app.Clock.Freeze(Now);
        var list = await app.AsUser<PlanService, IReadOnlyList<OutletSuggestion>>(rep.Id, (p, s) => p.SuggestOutletsAsync(s, x, Today));
        Assert.Equal([risk, never, recent], list.Select(o => o.OutletId));
        Assert.Equal("Ghé hỏi lý do", list[0].Hint);
        // điểm Tiềm năng: chào hàng, hoặc giới thiệu sản phẩm đang MỚI nếu có (danh mục dùng chung giữa các test)
        Assert.True(list[1].Hint == "Ghé chào hàng" || list[1].Hint!.StartsWith("Giới thiệu ", StringComparison.Ordinal), list[1].Hint);
        Assert.Null(list[2].Hint);
    }
}
