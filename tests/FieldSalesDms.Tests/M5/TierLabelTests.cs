using FieldSalesDms.Web.Domain;
using FieldSalesDms.Web.Services;
using FieldSalesDms.Web.Services.Lifecycle;

namespace FieldSalesDms.Tests.M5;

/// <summary>Hạng và nhãn điểm bán (BR-101, 102, 132). Hàm thuần.</summary>
public class TierLabelTests
{
    private static readonly DateOnly Today = new(2026, 12, 16);

    private static LabelInput L(int createdDaysAgo = 100, int? visitedDaysAgo = 1, LifecycleStage stage = LifecycleStage.Active, string? license = "GP-01",
        int? licenseExpiresInDays = 365, bool verified = true, bool hasNew = true, bool anyNew = false, DateOnly? comebackUntil = null) =>
        new(Today.AddDays(-createdDaysAgo), visitedDaysAgo is { } v ? Today.AddDays(-v) : null, stage, license,
            licenseExpiresInDays is { } e ? Today.AddDays(e) : null, verified, hasNew, anyNew, comebackUntil);

    private static OutletLabels Labels(LabelInput i) => OutletLabelRules.Compute(i, Today, 30, 30);

    [Fact]
    public void BR101_tier_by_90_day_revenue()
    {
        var t = TierRules.ParseThresholds("5000000,15000000,40000000,100000000");
        Assert.NotNull(t);
        Assert.Equal(OutletTier.None, TierRules.Classify(4_999_999, t));
        Assert.Equal(OutletTier.Bronze, TierRules.Classify(5_000_000, t));
        Assert.Equal(OutletTier.Silver, TierRules.Classify(15_000_000, t));
        Assert.Equal(OutletTier.Gold, TierRules.Classify(40_000_000, t));
        Assert.Equal(OutletTier.Diamond, TierRules.Classify(120_000_000, t));
    }

    [Fact]
    public void BR101_thresholds_accept_vietnamese_thousand_dots() =>
        Assert.Equal([5_000_000m, 15_000_000m, 40_000_000m, 100_000_000m], TierRules.ParseThresholds("5.000.000, 15.000.000, 40.000.000, 100.000.000"));

    [Fact]
    public void BR101_empty_or_invalid_thresholds_give_no_tier()
    {
        Assert.Null(TierRules.ParseThresholds(""));
        Assert.Null(TierRules.ParseThresholds(null));
        Assert.Null(TierRules.ParseThresholds("a,b"));
        Assert.Null(TierRules.ParseThresholds("1,2,3"));
        Assert.Null(TierRules.ParseThresholds("3,2,1,0"));
        Assert.Equal(OutletTier.None, TierRules.Classify(500_000_000, TierRules.ParseThresholds("")));
    }

    [Fact]
    public void BR102_new_label_within_30_days()
    {
        Assert.True(Labels(L(createdDaysAgo: 29)).HasFlag(OutletLabels.New));
        Assert.True(Labels(L(createdDaysAgo: 30)).HasFlag(OutletLabels.New));
        Assert.False(Labels(L(createdDaysAgo: 31)).HasFlag(OutletLabels.New));
    }

    [Fact]
    public void BR102_stale_label_after_30_days_without_visit()
    {
        Assert.False(Labels(L(visitedDaysAgo: 30)).HasFlag(OutletLabels.Stale));
        Assert.True(Labels(L(visitedDaysAgo: 31)).HasFlag(OutletLabels.Stale));
        Assert.True(Labels(L(createdDaysAgo: 31, visitedDaysAgo: null)).HasFlag(OutletLabels.Stale));
        Assert.False(Labels(L(createdDaysAgo: 10, visitedDaysAgo: null)).HasFlag(OutletLabels.Stale));
    }

    [Fact]
    public void BR102_dormant_label_equals_dormant_stage()
    {
        Assert.True(Labels(L(stage: LifecycleStage.Dormant)).HasFlag(OutletLabels.Dormant));
        Assert.False(Labels(L(stage: LifecycleStage.AtRisk)).HasFlag(OutletLabels.Dormant));
        Assert.False(Labels(L(stage: LifecycleStage.Lost)).HasFlag(OutletLabels.Dormant));
    }

    [Fact]
    public void BR102_license_label_missing_or_expiring_within_30_days()
    {
        Assert.True(Labels(L(licenseExpiresInDays: 30)).HasFlag(OutletLabels.License));
        Assert.False(Labels(L(licenseExpiresInDays: 31)).HasFlag(OutletLabels.License));
        Assert.True(Labels(L(licenseExpiresInDays: -5)).HasFlag(OutletLabels.License));
        Assert.True(Labels(L(license: null)).HasFlag(OutletLabels.License));
        Assert.True(Labels(L(license: "  ")).HasFlag(OutletLabels.License));
    }

    [Fact]
    public void BR102_unverified_label()
    {
        Assert.True(Labels(L(verified: false)).HasFlag(OutletLabels.Unverified));
        Assert.False(Labels(L(verified: true)).HasFlag(OutletLabels.Unverified));
    }

    [Fact]
    public void BR102_no_new_product_label_only_when_some_product_is_new()
    {
        Assert.True(Labels(L(anyNew: true, hasNew: false)).HasFlag(OutletLabels.NoNewProduct));
        Assert.False(Labels(L(anyNew: true, hasNew: true)).HasFlag(OutletLabels.NoNewProduct));
        Assert.False(Labels(L(anyNew: false, hasNew: false)).HasFlag(OutletLabels.NoNewProduct));
    }

    [Fact]
    public void BR132_comeback_label_until_date()
    {
        Assert.True(Labels(L(comebackUntil: Today)).HasFlag(OutletLabels.Comeback));
        Assert.False(Labels(L(comebackUntil: Today.AddDays(-1))).HasFlag(OutletLabels.Comeback));
        Assert.False(Labels(L()).HasFlag(OutletLabels.Comeback));
    }

    [Fact]
    public void BR102_display_texts_are_vietnamese_without_emoji()
    {
        var all = (OutletLabels)Enum.GetValues<OutletLabels>().Sum(x => (int)x);
        var shown = OutletLabelRules.Display(all);
        Assert.Equal(7, shown.Count);
        Assert.Equal(["Mới", "Lâu chưa ghé", "Ngủ đông", "Giấy phép", "Chưa xác minh", "Chưa có sản phẩm mới", "Quay lại"], shown.Select(x => x.Text));
        Assert.All(shown, x =>
        {
            Assert.DoesNotContain(x.Text, c => char.IsSurrogate(c) || c > 'ỿ');
            Assert.DoesNotContain("New", x.Text);
            Assert.False(string.IsNullOrEmpty(x.Icon));
        });
        Assert.Empty(OutletLabelRules.Display(OutletLabels.None));
    }

    [Fact]
    public void BR101_stage_tier_and_regularity_names_are_vietnamese()
    {
        Assert.Equal("Tiềm năng", FieldSalesDms.Web.Services.Labels.Of(LifecycleStage.Prospect));
        Assert.Equal("Có nguy cơ", FieldSalesDms.Web.Services.Labels.Of(LifecycleStage.AtRisk));
        Assert.Equal("Lưu trữ", FieldSalesDms.Web.Services.Labels.Of(LifecycleStage.Archived));
        Assert.Equal("Kim cương", FieldSalesDms.Web.Services.Labels.Of(OutletTier.Diamond));
        Assert.Equal("Chưa có hạng", FieldSalesDms.Web.Services.Labels.Of(OutletTier.None));
        Assert.Equal("Thất thường", FieldSalesDms.Web.Services.Labels.Of(Regularity.Irregular));
    }
}
