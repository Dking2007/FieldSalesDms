using FieldSalesDms.Web.Domain;
using FieldSalesDms.Web.Services.Lifecycle;

namespace FieldSalesDms.Tests.M5;

/// <summary>Thói quen mua, tín hiệu đổi thói quen, độ ổn định mua hàng (BR-139, 158, 159, 160). Hàm thuần.</summary>
public class HabitTests
{
    private static readonly DateOnly Today = new(2026, 12, 16);
    private static readonly CycleInfo C7 = new(7, Regularity.Regular, 6, null);

    private static int Pack(int productId) => 10;

    private static SaleRecord Sale(DateOnly date, decimal amount, params (int P, int Q)[] lines) =>
        new(date, date.ToDateTime(new TimeOnly(9, 0)), true, amount, lines.ToDictionary(l => l.P, l => l.Q), null, null, false);

    private static SaleRecord SaleAt(DateOnly date, int hour, params (int P, int Q)[] lines) =>
        new(date, date.ToDateTime(new TimeOnly(hour, 0)), true, 100_000, lines.ToDictionary(l => l.P, l => l.Q), null, null, false);

    private static SaleRecord NoSale(DateOnly date, bool competitor = false) =>
        new(date, date.ToDateTime(new TimeOnly(9, 0)), false, 0, new Dictionary<int, int>(), 1, null, competitor);

    private static HabitResult Habit(IReadOnlyList<SaleRecord> visits, Func<int, int>? step = null) =>
        HabitCalculator.Compute(visits, Today, 0.4m, step ?? Pack);

    [Fact]
    public void BR158_usual_quantity_is_ewma_rounded_to_pack()
    {
        Assert.Equal(30, HabitCalculator.Ewma([20, 20, 50], 0.4m, 10));
        Assert.Equal(10, HabitCalculator.Ewma([3], 0.4m, 10));
        Assert.Equal(2, HabitCalculator.Ewma([2, 3], 0.4m, 1));
        Assert.Equal(0, HabitCalculator.Ewma([], 0.4m, 10));

        var h = Habit([Sale(Today.AddDays(-14), 1, (1, 20)), Sale(Today.AddDays(-7), 1, (1, 20)), Sale(Today.AddDays(-1), 1, (1, 50))]);
        Assert.Equal((1, 30), Assert.Single(h.UsualQuantities));
    }

    [Fact]
    public void BR158_cartons_round_to_one()
    {
        var h = Habit([Sale(Today.AddDays(-7), 1, (5, 2)), Sale(Today.AddDays(-1), 1, (5, 3))], p => p == 5 ? 1 : 10);
        Assert.Equal((5, 2), Assert.Single(h.UsualQuantities));
    }

    [Fact]
    public void BR139_preferred_weekday_needs_40pct_and_4_orders()
    {
        // 16/12/2026 là thứ Tư; -1, -8, -15, -22 là thứ Ba
        static List<SaleRecord> At(params int[] daysAgo) => daysAgo.Select(d => Sale(Today.AddDays(-d), 1, (1, 10))).OrderBy(v => v.Date).ToList();
        Assert.Equal(DayOfWeek.Tuesday, Habit(At(1, 8, 15, 22, 2, 4, 5, 6, 13)).PreferredWeekday); // 4/9 đơn thứ Ba
        Assert.Null(Habit(At(1, 8, 15, 2, 6)).PreferredWeekday); // 3/5 đơn, chưa đủ 4 đơn
        Assert.Null(Habit(At(1, 8, 15, 22, 2, 3, 4, 5, 6, 9, 10)).PreferredWeekday); // 4/11 < 40%
    }

    [Fact]
    public void BR139_preferred_daypart_morning_midday_afternoon()
    {
        var mornings = Enumerable.Range(1, 5).Select(i => SaleAt(Today.AddDays(-i * 3), 8, (1, 10))).OrderBy(v => v.Date).ToList();
        Assert.Equal(Daypart.Morning, Habit(mornings).PreferredDaypart);
        var afternoons = Enumerable.Range(1, 5).Select(i => SaleAt(Today.AddDays(-i * 3), 14, (1, 10))).OrderBy(v => v.Date).ToList();
        Assert.Equal(Daypart.Afternoon, Habit(afternoons).PreferredDaypart);
        var middays = Enumerable.Range(1, 5).Select(i => SaleAt(Today.AddDays(-i * 3), 11, (1, 10))).OrderBy(v => v.Date).ToList();
        Assert.Equal(Daypart.Midday, Habit(middays).PreferredDaypart);
    }

    [Fact]
    public void BR139_success_rate_and_trend_90d()
    {
        var visits = new List<SaleRecord>
        {
            Sale(Today.AddDays(-150), 1_000_000, (1, 10)), // kỳ trước: 1,0 tr
        };
        for (var i = 0; i < 8; i++) visits.Add(Sale(Today.AddDays(-80 + i * 10), i == 0 ? 400_000 : 100_000, (1, 10))); // 1,1 tr
        visits.Add(NoSale(Today.AddDays(-5)));
        visits.Add(NoSale(Today.AddDays(-2)));
        var h = Habit(visits.OrderBy(v => v.Date).ToList());
        Assert.Equal(0.8m, h.SuccessRate90d);
        Assert.Equal(10m, h.Trend90dPct);
        Assert.Equal(8, h.SaleDays90d);
        Assert.Equal(137_500m, h.AvgOrderValue);
    }

    [Fact]
    public void BR139_no_visits_gives_nulls()
    {
        var h = Habit([]);
        Assert.Null(h.SuccessRate90d);
        Assert.Null(h.Trend90dPct);
        Assert.Null(h.AvgOrderValue);
        Assert.Empty(h.ProductMix);
    }

    [Fact]
    public void BR139_product_mix_percent_sums_to_100()
    {
        var h = Habit([Sale(Today.AddDays(-3), 1, (1, 10), (2, 10), (3, 10))]);
        Assert.Equal(3, h.ProductMix.Count);
        Assert.Equal(100m, h.ProductMix.Sum(x => x.Pct));
        var h2 = Habit([Sale(Today.AddDays(-3), 1, (1, 30), (2, 10))]);
        Assert.Equal(75m, h2.ProductMix.Single(x => x.ProductId == 1).Pct);
    }

    // ---- Tín hiệu (BR-159) ----

    private static IReadOnlySet<OpenSignal> Detect(IReadOnlyList<SaleRecord> v, int? d = 1, int threshold = 21) =>
        HabitSignalDetector.Detect(v, C7, d, threshold, Today);

    private static List<SaleRecord> Weekly(int count, int qty = 20, int product = 1) =>
        Enumerable.Range(0, count).Select(i => Sale(Today.AddDays(-1 - 7 * (count - 1 - i)), 1, (product, qty))).ToList();

    [Fact]
    public void BR159_cycle_stretch_opens_at_10_days_for_c7()
    {
        Assert.Contains(new OpenSignal(HabitSignalKind.CycleStretch, null), Detect(Weekly(6), d: 10));
        Assert.DoesNotContain(new OpenSignal(HabitSignalKind.CycleStretch, null), Detect(Weekly(6), d: 9));
        Assert.DoesNotContain(new OpenSignal(HabitSignalKind.CycleStretch, null), Detect(Weekly(6), d: 22)); // đã quá ngưỡng nguy cơ
    }

    [Fact]
    public void BR159_cycle_stretch_closes_after_new_sale() =>
        Assert.DoesNotContain(new OpenSignal(HabitSignalKind.CycleStretch, null), Detect(Weekly(6), d: 1));

    [Fact]
    public void BR159_qty_drop_below_70pct()
    {
        var v = Weekly(6);
        for (var i = 3; i < 6; i++) v[i] = Sale(v[i].Date, 1, (1, 13));
        Assert.Contains(new OpenSignal(HabitSignalKind.QtyDrop, null), Detect(v));
        for (var i = 3; i < 6; i++) v[i] = Sale(v[i].Date, 1, (1, 14));
        Assert.DoesNotContain(new OpenSignal(HabitSignalKind.QtyDrop, null), Detect(v));
    }

    [Fact]
    public void BR159_product_dropped_after_two_orders_without_it()
    {
        var v = Enumerable.Range(0, 4).Select(i => Sale(Today.AddDays(-40 + i * 7), 1, (1, 20), (2, 10))).ToList();
        v.Add(Sale(Today.AddDays(-8), 1, (1, 20)));
        Assert.DoesNotContain(new OpenSignal(HabitSignalKind.ProductDropped, 2), Detect(v)); // mới 1 đơn không có
        v.Add(Sale(Today.AddDays(-1), 1, (1, 20)));
        Assert.Contains(new OpenSignal(HabitSignalKind.ProductDropped, 2), Detect(v));
        v.Add(Sale(Today, 1, (1, 20), (2, 10)));
        Assert.DoesNotContain(new OpenSignal(HabitSignalKind.ProductDropped, 2), Detect(v)); // lấy lại thì tự đóng
    }

    [Fact]
    public void BR159_product_added_in_two_consecutive_orders()
    {
        var v = new List<SaleRecord> { Sale(Today.AddDays(-30), 1, (1, 20)), Sale(Today.AddDays(-23), 1, (1, 20)), Sale(Today.AddDays(-16), 1, (1, 20)) };
        v.Add(Sale(Today.AddDays(-9), 1, (1, 20), (9, 10)));
        Assert.DoesNotContain(new OpenSignal(HabitSignalKind.ProductAdded, 9), Detect(v));
        v.Add(Sale(Today.AddDays(-2), 1, (1, 20), (9, 10)));
        Assert.Contains(new OpenSignal(HabitSignalKind.ProductAdded, 9), Detect(v));
        Assert.False(HabitSignalDetector.IsNegative(HabitSignalKind.ProductAdded));
    }

    [Fact]
    public void BR159_no_sale_streak_three_visits()
    {
        var v = new List<SaleRecord> { Sale(Today.AddDays(-20), 1, (1, 10)), Sale(Today.AddDays(-13), 1, (1, 10)), NoSale(Today.AddDays(-6)), NoSale(Today.AddDays(-5)) };
        Assert.DoesNotContain(new OpenSignal(HabitSignalKind.NoSaleStreak, null), Detect(v));
        v.Add(NoSale(Today.AddDays(-4)));
        Assert.Contains(new OpenSignal(HabitSignalKind.NoSaleStreak, null), Detect(v));
        v.Add(Sale(Today.AddDays(-1), 1, (1, 10)));
        Assert.DoesNotContain(new OpenSignal(HabitSignalKind.NoSaleStreak, null), Detect(v));
    }

    [Fact]
    public void BR159_competitor_note_twice_in_30_days()
    {
        var v = Weekly(3);
        v.Add(NoSale(Today.AddDays(-35), competitor: true));
        v.Add(NoSale(Today.AddDays(-10), competitor: true));
        v = v.OrderBy(x => x.Date).ToList();
        Assert.DoesNotContain(new OpenSignal(HabitSignalKind.CompetitorNote, null), Detect(v));
        v.Add(NoSale(Today.AddDays(-2), competitor: true));
        Assert.Contains(new OpenSignal(HabitSignalKind.CompetitorNote, null), Detect(v));
        Assert.True(HabitSignalDetector.IsNegative(HabitSignalKind.CompetitorNote));
    }

    [Fact]
    public void BR159_competitor_mention_folds_note_and_reason()
    {
        Assert.True(HabitSignalDetector.MentionsCompetitor("Bên đối thủ vừa chào giá thấp", null));
        Assert.True(HabitSignalDetector.MentionsCompetitor("doi thu chao gia", null));
        Assert.True(HabitSignalDetector.MentionsCompetitor(null, "Lấy hàng đối thủ"));
        Assert.False(HabitSignalDetector.MentionsCompetitor("Còn hàng", "Còn hàng"));
    }

    // ---- Độ ổn định mua hàng (BR-160) ----

    [Fact]
    public void BR160_health_score_example_is_73() =>
        Assert.Equal(73, HealthScore.Compute(3, 21, 13, 7, 10m, 0.8m, 1));

    [Fact]
    public void BR160_health_score_null_for_prospect() =>
        Assert.Null(HealthScore.Compute(null, 21, 0, 14, null, null, 0));

    [Fact]
    public void BR160_negative_signal_penalty_capped_at_30()
    {
        var three = HealthScore.Compute(3, 21, 13, 7, 10m, 0.8m, 3);
        var five = HealthScore.Compute(3, 21, 13, 7, 10m, 0.8m, 5);
        Assert.Equal(53, three);
        Assert.Equal(three, five);
        Assert.Equal(0, HealthScore.Compute(60, 21, 0, 7, -80m, 0m, 3));
    }
}
