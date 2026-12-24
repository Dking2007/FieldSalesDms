using System.Net;
using FieldSalesDms.Web.Domain;
using FieldSalesDms.Web.Services;
using Microsoft.EntityFrameworkCore;
using static FieldSalesDms.Tests.M6.KpiScenario;

namespace FieldSalesDms.Tests.M6;

/// <summary>F15 Kết quả của tôi (BR-118): số của chính chuyên viên so với tháng trước và cùng kỳ tới cùng ngày; không điểm, không xếp hạng.</summary>
[Collection(nameof(AppCollection))]
public class MyResultsTests(AppFixture app)
{
    private static readonly DateOnly AsOf = new(2026, 11, 15);

    /// <summary>
    /// 1–15/11/2026: 120 bao, 3.000.000 đ (16/11 không tính). 1–15/10/2026: 100 bao, 2.500.000 đ (20/10 không tính).
    /// 1–15/11/2025: 90 bao, 2.000.000 đ. Hôm nay 15/11 có 2 phiếu, tuần này (từ thứ Hai 9/11) có 3 phiếu.
    /// </summary>
    private async Task<TravelKit> KitAsync()
    {
        var k = await TravelKit.CreateAsync(app, day: false);
        await k.VisitAsync(k.Outlets[0], Vn(new(2026, 11, 3), 9), 60);
        await k.VisitAsync(k.Outlets[1], Vn(new(2026, 11, 12), 9), 20);
        await k.VisitAsync(k.Outlets[0], Vn(AsOf, 8), 40);
        await k.VisitAsync(k.Outlets[2], Vn(AsOf, 9), 0);
        await k.VisitAsync(k.Outlets[0], Vn(new(2026, 11, 16), 9), 70);
        await k.VisitAsync(k.Outlets[0], Vn(new(2026, 10, 2), 9), 100);
        await k.VisitAsync(k.Outlets[0], Vn(new(2026, 10, 20), 9), 50);
        await k.VisitAsync(k.Outlets[0], Vn(new(2025, 11, 5), 9), 50);
        await k.VisitAsync(k.Outlets[1], Vn(new(2025, 11, 6), 9), 40, price: 18_750);
        await k.VisitAsync(k.Outlets[1], Vn(new(2025, 11, 20), 9), 40);
        return k;
    }

    [Fact]
    public async Task BR118_my_results_compare_with_last_month_and_last_year_to_same_day()
    {
        var k = await KitAsync();
        using var _ = app.Clock.Freeze(Vn(AsOf, 15));
        var r = await app.AsAsync<ReportService, MyResult>(k.Rep.Id, (svc, s) => svc.RepResultAsync(s, AsOf));
        Assert.Equal((3_000_000m, 120), (r.Revenue, r.Quantity));
        Assert.Equal((2_500_000m, 100), (r.PrevMonthRevenue, r.PrevMonthQuantity));
        Assert.Equal((2_000_000m, 90), (r.LastYearRevenue, r.LastYearQuantity));
        Assert.Equal((2, 3), (r.VisitsToday, r.VisitsThisWeek));
        Assert.Equal(12, r.LastDays.Count);
        Assert.Equal(40, r.LastDays[^1].Quantity);

        var html = WebUtility.HtmlDecode(await (await app.ClientAsync(k.Rep.PhoneNumber!)).GetStringAsync("/field/toi/ket-qua"));
        Assert.Contains("+20%", html);
        Assert.Contains("+50%", html);
        Assert.Contains("+33%", html);
        Assert.Contains("3.000.000", html);
    }

    [Fact]
    public async Task BR118_month_strip_on_me_uses_the_same_numbers_as_my_results()
    {
        var k = await KitAsync();
        using var _ = app.Clock.Freeze(Vn(AsOf, 15));
        var m = await app.AsAsync<ReportService, MonthSoFar>(k.Rep.Id, (svc, s) => svc.RepMonthSoFarAsync(s, AsOf));
        Assert.Equal(new MonthSoFar(AsOf, 120, 100), m);
        var me = System.Text.RegularExpressions.Regex.Replace(WebUtility.HtmlDecode(System.Text.RegularExpressions.Regex.Replace(
            await (await app.ClientAsync(k.Rep.PhoneNumber!)).GetStringAsync("/field/toi"), "<[^>]+>", " ")), @"\s+", " ");
        Assert.Contains("Tháng 11 đã bán 120 bao Tháng 10 cùng ngày 100 +20%", me);
        // Không có chỉ tiêu, không có phần trăm hoàn thành (BR-114)
        Assert.DoesNotContain("chỉ tiêu", me, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task BR118_last_year_missing_shows_no_comparison()
    {
        var k = await TravelKit.CreateAsync(app, day: false);
        await k.VisitAsync(k.Outlets[0], Vn(new(2026, 11, 3), 9), 10);
        using var _ = app.Clock.Freeze(Vn(AsOf, 15));
        var r = await app.AsAsync<ReportService, MyResult>(k.Rep.Id, (svc, s) => svc.RepResultAsync(s, AsOf));
        Assert.Null(r.LastYearRevenue);
        Assert.Null(r.LastYearQuantity);
        Assert.Contains("Chưa có số cùng kỳ", await (await app.ClientAsync(k.Rep.PhoneNumber!)).GetStringAsync("/field/toi/ket-qua"));
    }

    [Fact]
    public void BR118_same_day_cut_never_passes_month_end() =>
        Assert.Equal(new DateOnly(2026, 2, 28), ReportService.SameDayIn(new DateOnly(2026, 2, 1), 31));

    [Fact]
    public async Task BR118_my_results_page_has_no_score_grade_or_rank()
    {
        var k = await KitAsync();
        await app.ScoreAsync(k.Rep.Id, 2026, 10, 91.13m, 26, grade: "A");
        using var _ = app.Clock.Freeze(Vn(AsOf, 15));
        var html = await (await app.ClientAsync(k.Rep.PhoneNumber!)).GetStringAsync("/field/toi/ket-qua");
        Assert.DoesNotContain("Xếp loại", html);
        Assert.DoesNotContain("Xếp hạng", html);
        Assert.DoesNotContain("điểm KPI", html, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("91,13", html);
        Assert.DoesNotContain("91.13", html);
    }

    [Fact]
    public async Task BR50_rep_cannot_see_other_rep_results()
    {
        var mine = await KitAsync();
        var other = await TravelKit.CreateAsync(app, day: false);
        await other.VisitAsync(other.Outlets[0], Vn(new(2026, 11, 4), 9), 77, price: 10_000); // 770.000 đ
        using var _ = app.Clock.Freeze(Vn(AsOf, 15));
        var html = await (await app.ClientAsync(mine.Rep.PhoneNumber!)).GetStringAsync($"/field/toi/ket-qua?repId={other.Rep.Id}");
        Assert.Contains("3.000.000", html);
        Assert.DoesNotContain("770.000", html);
    }

    [Fact]
    public async Task Office_users_cannot_open_field_results()
    {
        var c = await app.ClientAsync(M6Kit.Admin);
        var r = await c.GetAsync("/field/toi/ket-qua");
        M6Kit.AssertDenied(r);
    }

    [Fact]
    public async Task F15_page_does_not_load_chart_or_map_libraries()
    {
        var k = await TravelKit.CreateAsync(app, day: false);
        var html = await (await app.ClientAsync(k.Rep.PhoneNumber!)).GetStringAsync("/field/toi/ket-qua");
        Assert.DoesNotContain("chart.umd", html);
        Assert.DoesNotContain("leaflet", html, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("href=\"/field/toi/ket-qua\"", await (await app.ClientAsync(k.Rep.PhoneNumber!)).GetStringAsync("/field/toi"));
    }
}
