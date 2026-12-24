using System.Net;
using FieldSalesDms.Tests.M5;
using FieldSalesDms.Web.Domain;
using FieldSalesDms.Web.Services;
using static FieldSalesDms.Tests.M6.KpiScenario;

namespace FieldSalesDms.Tests.M6;

/// <summary>Số liệu trong ngày (A38, BR-195): một ngày, từng chuyên viên một dòng thời gian.</summary>
[Collection(nameof(AppCollection))]
public class DayActivityTests(AppFixture app)
{
    private static readonly DateOnly Wed = new(2026, 11, 11), Tue = new(2026, 11, 10);

    private async Task<TravelKit> KitAsync()
    {
        var k = await TravelKit.CreateAsync(app, day: false);
        await k.VisitAsync(k.Outlets[0], Vn(Tue, 8), 10);
        await k.VisitAsync(k.Outlets[1], Vn(Tue, 15), 50); // sau giờ đang xem
        await k.VisitAsync(k.Outlets[0], Vn(Wed, 8), 12, lat: 21.01, lng: 105.8);
        await k.VisitAsync(k.Outlets[1], Vn(Wed, 9), 0);
        await k.VisitAsync(k.Outlets[2], Vn(Wed, 9, 30), 40, cancelled: true);
        await app.ReceiptAsync(k.Rep.Id, await app.NewDistributorAsync(k.BranchId), Vn(Wed, 7), (k.ProductId, 100));
        return k;
    }

    [Fact]
    public async Task BR195_day_totals_match_daily_report_and_compare_to_same_hour()
    {
        var k = await KitAsync();
        using var _ = app.Clock.Freeze(Vn(Wed, 10));
        var v = await app.AsAdminAsync<DayActivityService, DayView>((d, s) => d.GetAsync(s, Wed, k.BranchId));
        Assert.Equal((12, 100, 2, 1, 1, 1), (v.Sold, v.Received, v.Visits, v.SoldVisits, v.Spread, v.ActiveReps));
        Assert.Equal((10, 20), (v.PrevQty, v.PctVsPrev)); // hôm trước tới 10 giờ mới bán 10 bao
        Assert.Equal([DayEventKind.Receipt, DayEventKind.Sale, DayEventKind.NoSale], Assert.Single(v.Reps).Events.Select(e => e.Kind));
        var total = (await app.AsAdminAsync<DailyReportService, DailyReport>((d, s) => d.GetAsync(s, DailyRange.ThisWeek, k.BranchId, Wed))).DayRows.Single(d => d.Date == Wed).Cell;
        Assert.Equal((total.Quantity, total.Received, total.Visits, total.Revenue), (v.Sold, v.Received, v.Visits, v.Revenue));
        // Ngày đã qua thì so cả ngày
        Assert.Equal(60, (await app.AsAdminAsync<DayActivityService, DayView>((d, s) => d.GetAsync(s, Tue, k.BranchId))).Sold);
    }

    [Fact]
    public async Task BR126_analyst_gets_no_distance_and_no_journey_link()
    {
        var k = await KitAsync();
        using var _ = app.Clock.Freeze(Vn(Wed, 10));
        var v = await app.AsAsync<DayActivityService, DayView>(await app.UserIdAsync(M6Kit.Analyst), (d, s) => d.GetAsync(s, Wed, k.BranchId));
        Assert.False(v.CanTravel);
        Assert.All(v.Events, e => Assert.Null(e.Distance));
        Assert.DoesNotContain("hanh-trinh", await (await app.ClientAsync(M6Kit.Analyst)).GetStringAsync($"/admin/so-lieu-ngay?ph={k.BranchId}"));
    }

    [Fact]
    public async Task BR195_future_day_falls_back_to_today_and_rep_is_denied()
    {
        var k = await TravelKit.CreateAsync(app, day: false);
        using var _ = app.Clock.Freeze(Vn(Wed, 10));
        Assert.Equal(Wed, (await app.AsAdminAsync<DayActivityService, DayView>((d, s) => d.GetAsync(s, Wed.AddDays(3), k.BranchId))).Day);
        M6Kit.AssertDenied(await (await app.ClientAsync(k.Rep.PhoneNumber!)).GetAsync("/admin/so-lieu-ngay"));
        Assert.Equal(HttpStatusCode.OK, (await (await app.ClientAsync(M6Kit.Admin)).GetAsync("/admin/so-lieu-ngay?handler=Excel")).StatusCode);
    }
}
