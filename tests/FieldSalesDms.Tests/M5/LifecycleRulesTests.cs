using FieldSalesDms.Web.Domain;
using FieldSalesDms.Web.Services.Lifecycle;

namespace FieldSalesDms.Tests.M5;

/// <summary>Hàm thuần vòng đời điểm bán (BR-130..133, 137, 157, 160). Không chạm CSDL.</summary>
public class LifecycleRulesTests
{
    public static readonly LifecycleSettings S = LifecycleSettings.Default;
    private static readonly HashSet<DateOnly> NoOff = [];

    private static DateOnly D(int day, int month = 12, int year = 2026) => new(year, month, day);

    /// <summary>count ngày mua cách đều step ngày, mới nhất là last, mới nhất trước.</summary>
    private static List<DateOnly> Every(int step, DateOnly last, int count) => Enumerable.Range(0, count).Select(i => last.AddDays(-step * i)).ToList();

    /// <summary>Ngày mua theo khoảng cách (mới nhất trước), bắt đầu từ last.</summary>
    private static List<DateOnly> Gaps(DateOnly last, params int[] gaps)
    {
        var list = new List<DateOnly> { last };
        foreach (var g in gaps) list.Add(list[^1].AddDays(-g));
        return list;
    }

    private static LifecycleInput In(LifecycleStage current, IReadOnlyList<DateOnly> sales, DateOnly today, LifecycleStage? pending = null, DateOnly? since = null,
        DateOnly? created = null, int unsold = 0, IReadOnlySet<DateOnly>? off = null) =>
        new(current, pending, since, created ?? today.AddDays(-400), sales, off ?? NoOff, unsold, today);

    [Fact]
    public void BR133_cycle_is_median_of_last_six_gaps()
    {
        Assert.Equal(7, PurchaseCycle.Compute(Every(7, D(1), 8), NoOff, 14).CycleDays);
        Assert.Equal(7, PurchaseCycle.Compute(Gaps(D(1), 5, 9), NoOff, 14).CycleDays);
        Assert.Equal(4, PurchaseCycle.Compute(Gaps(D(1), 3, 4, 30), NoOff, 14).CycleDays);
        // chỉ 6 khoảng gần nhất: khoảng thứ 7 (100 ngày) không tính
        Assert.Equal(7, PurchaseCycle.Compute(Gaps(D(1), 7, 7, 7, 7, 7, 7, 100, 100, 100), NoOff, 14).CycleDays);
    }

    [Fact]
    public void BR133_fewer_than_three_purchases_uses_default_14()
    {
        var c = PurchaseCycle.Compute(Gaps(D(1), 5), NoOff, 14);
        Assert.Equal(14, c.CycleDays);
        Assert.Null(c.Regularity);
        Assert.Equal(1, c.GapCount);
        Assert.Equal(D(15), c.NextExpectedSale);
    }

    [Fact]
    public void BR133_next_expected_sale_is_last_sale_plus_cycle() =>
        Assert.Equal(D(8), PurchaseCycle.Compute(Every(7, D(1), 5), NoOff, 14).NextExpectedSale);

    [Fact]
    public void BR157_regularity_regular_irregular_random()
    {
        Assert.Equal(Regularity.Regular, PurchaseCycle.Compute(Gaps(D(1), 7, 7, 7, 7), NoOff, 14).Regularity);
        Assert.Equal(Regularity.Irregular, PurchaseCycle.Compute(Gaps(D(1), 4, 10, 7, 12), NoOff, 14).Regularity);
        var random = PurchaseCycle.Compute(Gaps(D(1), 2, 20, 3, 25), NoOff, 14);
        Assert.Equal(Regularity.Random, random.Regularity);
        Assert.Null(random.NextExpectedSale);
    }

    [Fact]
    public void BR157_rep_off_days_do_not_increase_days_since_sale()
    {
        var sales = Every(7, D(1), 8);
        var off = Enumerable.Range(10, 6).Select(d => D(d)).ToHashSet();
        var withOff = LifecycleRules.Evaluate(In(LifecycleStage.Active, sales, D(26), off: off), S);
        Assert.Equal(19, withOff.DaysSinceSale);
        Assert.Equal(LifecycleStage.Active, withOff.Stage);
        Assert.Null(withOff.PendingStage);

        var noOff = LifecycleRules.Evaluate(In(LifecycleStage.Active, sales, D(26)), S);
        Assert.Equal(25, noOff.DaysSinceSale);
        Assert.Equal(LifecycleStage.Active, noOff.Stage);
        Assert.Equal(LifecycleStage.AtRisk, noOff.PendingStage);
    }

    [Fact]
    public void BR157_off_days_inside_gaps_are_not_counted()
    {
        // mua 01/12 và 09/12, nghỉ 03/12 → khoảng 7 ngày
        Assert.Equal(7, PurchaseCycle.DaysBetween(D(1), D(9), new HashSet<DateOnly> { D(3) }));
        Assert.Equal(8, PurchaseCycle.DaysBetween(D(1), D(9), NoOff));
    }

    [Fact]
    public void BR131_threshold_weekly_buyer_is_21_monthly_buyer_is_45()
    {
        Assert.Equal(21, PurchaseCycle.AtRiskThreshold(7, 21, 45));
        Assert.Equal(45, PurchaseCycle.AtRiskThreshold(30, 21, 45));
        Assert.Equal(30, PurchaseCycle.AtRiskThreshold(20, 21, 45));
    }

    [Fact]
    public void BR130_outlet_without_sales_is_prospect()
    {
        var o = LifecycleRules.Evaluate(In(LifecycleStage.Prospect, [], D(16)), S);
        Assert.Equal(LifecycleStage.Prospect, o.Stage);
        Assert.False(o.Changed);
        Assert.Null(o.DaysSinceSale);
    }

    [Fact]
    public void BR130_prospect_first_sale_becomes_new_immediately()
    {
        var o = LifecycleRules.Evaluate(In(LifecycleStage.Prospect, [D(15)], D(16)), S);
        Assert.Equal(LifecycleStage.New, o.Stage);
        Assert.True(o.Changed);
        Assert.Null(o.PendingStage);
        Assert.False(o.Comeback);
    }

    [Fact]
    public void BR130_new_with_three_sale_days_in_90_days_becomes_active()
    {
        var o = LifecycleRules.Evaluate(In(LifecycleStage.New, [D(15), D(8), D(1)], D(16)), S);
        Assert.Equal(LifecycleStage.Active, o.Stage);
        Assert.True(o.Changed);
    }

    [Fact]
    public void BR130_new_with_two_sale_days_stays_new()
    {
        var o = LifecycleRules.Evaluate(In(LifecycleStage.New, [D(15), D(8)], D(16)), S);
        Assert.Equal(LifecycleStage.New, o.Stage);
        Assert.False(o.Changed);
    }

    [Fact]
    public void BR130_new_past_onboarding_days_becomes_active_with_two_sales()
    {
        var today = D(16);
        var o = LifecycleRules.Evaluate(In(LifecycleStage.New, [today.AddDays(-5), today.AddDays(-95)], today), S);
        Assert.Equal(LifecycleStage.Active, o.Stage);
    }

    [Fact]
    public void BR130_new_past_threshold_goes_at_risk_after_two_nights()
    {
        // 1 ngày mua → chu kỳ mặc định 14 → ngưỡng 21; d 22
        var sale = D(1);
        var night1 = LifecycleRules.Evaluate(In(LifecycleStage.New, [sale], sale.AddDays(22)), S);
        Assert.Equal(LifecycleStage.New, night1.Stage);
        Assert.Equal(LifecycleStage.AtRisk, night1.PendingStage);
        var night2 = LifecycleRules.Evaluate(In(LifecycleStage.New, [sale], sale.AddDays(23), night1.PendingStage, night1.PendingSince), S);
        Assert.Equal(LifecycleStage.AtRisk, night2.Stage);
        Assert.True(night2.Changed);
    }

    [Fact]
    public void BR131_active_goes_at_risk_when_days_since_sale_exceed_21()
    {
        var sales = Every(7, D(1), 8);
        var d21 = LifecycleRules.Evaluate(In(LifecycleStage.Active, sales, D(22)), S);
        Assert.Equal(21, d21.DaysSinceSale);
        Assert.Equal(21, d21.AtRiskThreshold);
        Assert.Equal(LifecycleStage.Active, d21.Stage);
        Assert.Null(d21.PendingStage);

        var night1 = LifecycleRules.Evaluate(In(LifecycleStage.Active, sales, D(23)), S);
        Assert.Equal(LifecycleStage.Active, night1.Stage);
        Assert.Equal(LifecycleStage.AtRisk, night1.PendingStage);
        Assert.Equal(D(23), night1.PendingSince);
        Assert.False(night1.Changed);

        var night2 = LifecycleRules.Evaluate(In(LifecycleStage.Active, sales, D(24), night1.PendingStage, night1.PendingSince), S);
        Assert.Equal(LifecycleStage.AtRisk, night2.Stage);
        Assert.Null(night2.PendingStage);
        Assert.True(night2.Changed);
    }

    [Fact]
    public void BR130_at_risk_goes_dormant_after_60_days()
    {
        var sales = Every(7, D(1, 9), 8);
        var t1 = D(1, 9).AddDays(61);
        var n1 = LifecycleRules.Evaluate(In(LifecycleStage.AtRisk, sales, t1), S);
        Assert.Equal(LifecycleStage.AtRisk, n1.Stage);
        Assert.Equal(LifecycleStage.Dormant, n1.PendingStage);
        var n2 = LifecycleRules.Evaluate(In(LifecycleStage.AtRisk, sales, t1.AddDays(1), n1.PendingStage, n1.PendingSince), S);
        Assert.Equal(LifecycleStage.Dormant, n2.Stage);
    }

    [Fact]
    public void BR130_dormant_goes_lost_after_180_days()
    {
        var last = D(1, 5);
        var sales = Every(7, last, 8);
        var t1 = last.AddDays(181);
        var n1 = LifecycleRules.Evaluate(In(LifecycleStage.Dormant, sales, t1), S);
        Assert.Equal(LifecycleStage.Dormant, n1.Stage);
        Assert.Equal(LifecycleStage.Lost, n1.PendingStage);
        var n2 = LifecycleRules.Evaluate(In(LifecycleStage.Dormant, sales, t1.AddDays(1), n1.PendingStage, n1.PendingSince), S);
        Assert.Equal(LifecycleStage.Lost, n2.Stage);
    }

    [Fact]
    public void BR132_dormant_sale_returns_active_with_comeback()
    {
        var sales = new List<DateOnly> { D(15) }.Concat(Every(7, D(1, 9), 6)).ToList();
        var o = LifecycleRules.Evaluate(In(LifecycleStage.Dormant, sales, D(16)), S);
        Assert.Equal(LifecycleStage.Active, o.Stage);
        Assert.True(o.Comeback);
        Assert.True(o.Changed);
    }

    [Fact]
    public void BR132_lost_sale_returns_active_with_comeback()
    {
        var sales = new List<DateOnly> { D(15) }.Concat(Every(7, D(1, 3), 6)).ToList();
        var o = LifecycleRules.Evaluate(In(LifecycleStage.Lost, sales, D(16)), S);
        Assert.Equal(LifecycleStage.Active, o.Stage);
        Assert.True(o.Comeback);
    }

    [Fact]
    public void BR130_at_risk_sale_returns_active_without_comeback()
    {
        var sales = new List<DateOnly> { D(15) }.Concat(Every(7, D(10, 11), 6)).ToList();
        var o = LifecycleRules.Evaluate(In(LifecycleStage.AtRisk, sales, D(16)), S);
        Assert.Equal(LifecycleStage.Active, o.Stage);
        Assert.False(o.Comeback);
        Assert.True(o.Changed);
    }

    [Fact]
    public void BR160_downward_needs_two_consecutive_nights()
    {
        var sales = Every(7, D(1), 8);
        var n1 = LifecycleRules.Evaluate(In(LifecycleStage.Active, sales, D(23)), S);
        Assert.False(n1.Changed);
        Assert.Equal(LifecycleStage.Active, n1.Stage);
        var n2 = LifecycleRules.Evaluate(In(LifecycleStage.Active, sales, D(24), n1.PendingStage, n1.PendingSince), S);
        Assert.True(n2.Changed);
    }

    [Fact]
    public void BR160_rerun_same_business_date_does_not_count_as_second_night()
    {
        var sales = Every(7, D(1), 8);
        var n1 = LifecycleRules.Evaluate(In(LifecycleStage.Active, sales, D(23)), S);
        var rerun = LifecycleRules.Evaluate(In(LifecycleStage.Active, sales, D(23), n1.PendingStage, n1.PendingSince), S);
        Assert.Equal(LifecycleStage.Active, rerun.Stage);
        Assert.Equal(LifecycleStage.AtRisk, rerun.PendingStage);
        Assert.Equal(D(23), rerun.PendingSince);
        Assert.False(rerun.Changed);
    }

    [Fact]
    public void BR160_pending_cleared_when_condition_stops()
    {
        var sales = Every(7, D(1), 8);
        var n1 = LifecycleRules.Evaluate(In(LifecycleStage.Active, sales, D(23)), S);
        // đêm sau đã có đơn mới hôm qua → hết điều kiện
        var withSale = new List<DateOnly> { D(23) }.Concat(sales).ToList();
        var n2 = LifecycleRules.Evaluate(In(LifecycleStage.Active, withSale, D(24), n1.PendingStage, n1.PendingSince), S);
        Assert.Equal(LifecycleStage.Active, n2.Stage);
        Assert.Null(n2.PendingStage);
        Assert.Null(n2.PendingSince);
        Assert.False(n2.Changed);
    }

    [Fact]
    public void BR160_active_can_drop_straight_to_dormant_after_long_outage()
    {
        var last = D(1, 10);
        var sales = Every(7, last, 8);
        var n1 = LifecycleRules.Evaluate(In(LifecycleStage.Active, sales, last.AddDays(70)), S);
        Assert.Equal(LifecycleStage.Dormant, n1.PendingStage);
        var n2 = LifecycleRules.Evaluate(In(LifecycleStage.Active, sales, last.AddDays(71), n1.PendingStage, n1.PendingSince), S);
        Assert.Equal(LifecycleStage.Dormant, n2.Stage);
    }

    [Fact]
    public void BR160_pending_since_kept_while_condition_holds_and_moves_to_tonight_stage()
    {
        var last = D(1, 10);
        var sales = Every(7, last, 8);
        // đêm 1 chờ Có nguy cơ, đêm 2 (vẫn đúng, nay đã quá 60) → chuyển thẳng Ngủ đông
        var n1 = LifecycleRules.Evaluate(In(LifecycleStage.Active, sales, last.AddDays(60)), S);
        Assert.Equal(LifecycleStage.AtRisk, n1.PendingStage);
        var n2 = LifecycleRules.Evaluate(In(LifecycleStage.Active, sales, last.AddDays(61), n1.PendingStage, n1.PendingSince), S);
        Assert.Equal(LifecycleStage.Dormant, n2.Stage);
    }

    [Theory]
    [InlineData(LifecycleStage.Closed)]
    [InlineData(LifecycleStage.Archived)]
    public void BR130_closed_and_archived_are_never_changed_by_rules(LifecycleStage stage)
    {
        var withSales = LifecycleRules.Evaluate(In(stage, [D(15)], D(16)), S);
        Assert.Equal(stage, withSales.Stage);
        Assert.False(withSales.Changed);
        var old = LifecycleRules.Evaluate(In(stage, Every(7, D(1, 1), 5), D(16)), S);
        Assert.Equal(stage, old.Stage);
        Assert.Null(old.PendingStage);
    }

    [Fact]
    public void BR130_cancelled_only_sale_returns_to_prospect_immediately()
    {
        var o = LifecycleRules.Evaluate(In(LifecycleStage.New, [], D(16)), S);
        Assert.Equal(LifecycleStage.Prospect, o.Stage);
        Assert.True(o.Changed);
    }

    [Fact]
    public void BR137_prospect_three_unsold_visits_suggests_archive()
    {
        var o = LifecycleRules.Evaluate(In(LifecycleStage.Prospect, [], D(16), created: D(1), unsold: 3), S);
        Assert.True(o.SuggestArchive);
    }

    [Fact]
    public void BR137_prospect_older_than_90_days_suggests_archive()
    {
        var o = LifecycleRules.Evaluate(In(LifecycleStage.Prospect, [], D(16), created: D(16).AddDays(-91)), S);
        Assert.True(o.SuggestArchive);
    }

    [Fact]
    public void BR137_prospect_two_visits_60_days_no_suggestion()
    {
        var o = LifecycleRules.Evaluate(In(LifecycleStage.Prospect, [], D(16), created: D(16).AddDays(-60), unsold: 2), S);
        Assert.False(o.SuggestArchive);
    }
}
