using FieldSalesDms.Web.Services;
using FieldSalesDms.Tests.M4;
using static FieldSalesDms.Tests.M6.KpiScenario;

namespace FieldSalesDms.Tests.M6;

/// <summary>Cột "Hôm nay" và "7 ngày gần nhất" ở danh sách Đội ngũ: chỉ cộng phiếu đơn đã bán, không so chỉ tiêu.</summary>
[Collection(nameof(AppCollection))]
public class TeamRecentTests(AppFixture app)
{
    private static readonly DateOnly Today = new(2026, 11, 18); // Thứ Tư; 15/11 là Chủ nhật

    [Fact]
    public async Task BR222_team_seven_day_bars_sum_saved_sales_per_working_day()
    {
        var k = await TravelKit.CreateAsync(app, day: false);
        await k.VisitAsync(k.Outlets[0], Vn(Today, 9), 30);
        await k.VisitAsync(k.Outlets[1], Vn(Today, 10), 20);
        await k.VisitAsync(k.Outlets[0], Vn(Today.AddDays(-2), 9), 10);
        await k.VisitAsync(k.Outlets[1], Vn(Today.AddDays(-8), 9), 99); // ngoài 7 ngày làm việc

        List<TeamMember> all;
        using (app.Clock.Freeze(Vn(Today, 15)))
            all = await app.AsAdminAsync<TeamService, List<TeamMember>>((t, s) => t.AllAsync(s));

        var m = all.Single(x => x.Id == k.Rep.Id);
        Assert.Equal(TeamService.WeekDays, m.Days.Count);
        Assert.DoesNotContain(m.Days, d => d.Day.DayOfWeek == DayOfWeek.Sunday);
        Assert.Equal((Today, 50), m.Days[^1]);
        Assert.Equal(50, m.TodayQty);
        Assert.Equal(2, m.TodayVisits);
        Assert.Equal(10, m.Days.Single(d => d.Day == Today.AddDays(-2)).Qty);
        Assert.Equal(60, m.Days.Sum(d => d.Qty));
    }
}
