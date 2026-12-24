using FieldSalesDms.Web.Domain;
using FieldSalesDms.Web.Services;
using Microsoft.EntityFrameworkCore;
using static FieldSalesDms.Tests.M6.KpiScenario;

namespace FieldSalesDms.Tests.M6;

/// <summary>Mốc so sánh tự tính (BR-114, 115, 146, 183). Tháng 11/2037 trùng lịch 11/2026 của bản kế hoạch (xem KpiScenario).</summary>
[Collection(nameof(AppCollection))]
public class BaselineTests(AppFixture app)
{
    private static Task<Baseline?> BaselineAsync(KpiScenario s, DateOnly asOf, Guid? rep = null) =>
        s.Use<BaselineService, Baseline?>(b => b.ForRepAsync(rep ?? s.Rep.Id, Year, Month, asOf));

    [Fact]
    public async Task BR115_working_days_exclude_sundays_and_off_days()
    {
        var s = await CreateAsync(app);
        var wd = await s.Use<BaselineService, RepWorkDays>(b => b.GetWorkDaysAsync(s.Rep.Id, Year, Month, MonthEnd));
        Assert.Equal((25, 25, 24), (wd.MonthWorkingDays, wd.EmployedWorkingDays, wd.WorkingDays));
        Assert.DoesNotContain(OffDay, wd.Days);
        Assert.DoesNotContain(new DateOnly(Year, Month, 8), wd.Days);
    }

    [Fact]
    public async Task BR114_area_with_exactly_12_full_months_uses_same_month_last_year()
    {
        var s = await CreateAsync(app, full: false);
        var b = await BaselineAsync(s, MonthEnd);
        Assert.NotNull(b);
        Assert.Equal((BaselineSource.SameMonthLastYear, 5_600_000m, 280m), (b.Source, b.Revenue, b.Quantity));
    }

    [Fact]
    public async Task BR114_area_with_11_full_months_uses_last_3_month_average()
    {
        var s = await CreateAsync(app, baseline: false, full: false);
        await s.AddVisitsAsync([
            new(s.Outlets[0], new(2036, 11, 3), 10, 20_000),
            new(s.Outlets[1], new(2037, 8, 10), 120, 25_000),  // 3.000.000
            new(s.Outlets[2], new(2037, 9, 10), 144, 25_000),  // 3.600.000
            new(s.Outlets[3], new(2037, 10, 10), 168, 25_000), // 4.200.000
        ]);
        var b = await BaselineAsync(s, MonthEnd);
        Assert.NotNull(b);
        Assert.Equal((BaselineSource.Last3MonthAverage, 3_600_000m, 144m), (b.Source, b.Revenue, b.Quantity));
    }

    [Fact]
    public async Task BR114_area_with_1_full_month_averages_what_exists()
    {
        var s = await CreateAsync(app, baseline: false, full: false);
        await s.AddVisitsAsync([new(s.Outlets[0], new(2037, 10, 1), 80, 25_000)]);
        var b = await BaselineAsync(s, MonthEnd);
        Assert.Equal(2_000_000m, b!.Revenue);
        Assert.Equal(BaselineSource.Last3MonthAverage, b.Source);
    }

    [Fact]
    public async Task BR183_baseline_null_when_less_than_one_full_month()
    {
        var s = await CreateAsync(app, baseline: false, full: false);
        await s.AddVisitsAsync([new(s.Outlets[0], new(2037, 10, 5), 80, 25_000)]);
        Assert.Null(await BaselineAsync(s, MonthEnd));
    }

    [Fact]
    public async Task BR116_provisional_baseline_prorated_to_elapsed_working_days()
    {
        var s = await CreateAsync(app, full: false);
        var b = await BaselineAsync(s, new(Year, Month, 14));
        Assert.Equal(2_688_000m, b!.Revenue); // 5.600.000 × 12/25
        Assert.Equal(134.4m, b.Quantity);
    }

    [Fact]
    public async Task BR115_mid_month_joiner_baseline_prorated_and_ramped()
    {
        var s = await CreateAsync(app, full: false, repStart: new(Year, Month, 16));
        var wd = await s.Use<BaselineService, RepWorkDays>(b => b.GetWorkDaysAsync(s.Rep.Id, Year, Month, MonthEnd));
        Assert.Equal(13, wd.EmployedWorkingDays); // 16–21, 23–28, 30
        var b = await BaselineAsync(s, MonthEnd);
        Assert.Equal((1_456_000m, 0.5m), (b!.Revenue, b.RampFactor)); // 5.600.000 × 13/25 × 0,5
    }

    [Fact]
    public async Task BR115_leaver_baseline_prorated_to_last_working_day()
    {
        var s = await CreateAsync(app, full: false);
        await Db(app, db => db.Users.Where(u => u.Id == s.Rep.Id).ExecuteUpdateAsync(x => x.SetProperty(u => u.EndDate, new DateOnly(Year, Month, 14))));
        var b = await BaselineAsync(s, MonthEnd);
        Assert.Equal(2_688_000m, b!.Revenue); // làm 12/25 ngày
    }

    [Fact]
    public async Task BR146_ramp_75_in_second_month_100_from_third()
    {
        var second = await CreateAsync(app, full: false, repStart: new(Year, 10, 1));
        Assert.Equal(0.75m, (await BaselineAsync(second, MonthEnd))!.RampFactor);
        Assert.Equal(4_200_000m, (await BaselineAsync(second, MonthEnd))!.Revenue);
        var third = await CreateAsync(app, full: false, repStart: new(Year, 9, 1));
        Assert.Equal(1m, (await BaselineAsync(third, MonthEnd))!.RampFactor);
    }

    [Fact]
    public async Task BR114_cancelled_and_deleted_visits_not_in_baseline()
    {
        var s = await CreateAsync(app, full: false);
        await s.AddVisitsAsync([new(s.Outlets[0], new(2036, 11, 20), 25, 20_000, Cancelled: true)]);
        Assert.Equal(5_600_000m, (await BaselineAsync(s, MonthEnd))!.Revenue);
    }

    [Fact]
    public void WorkCalendar_days_and_count_include_both_ends()
    {
        Assert.Equal(25, WorkCalendar.Count(new(2026, 11, 1), new(2026, 11, 30)));
        Assert.Equal(6, WorkCalendar.Days(new(2026, 11, 2), new(2026, 11, 8)).Count());
        Assert.Equal(0, WorkCalendar.Count(new(2026, 11, 8), new(2026, 11, 7)));
    }
}
