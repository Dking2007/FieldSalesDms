using FieldSalesDms.Web.Data;
using FieldSalesDms.Web.Domain;
using FieldSalesDms.Web.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace FieldSalesDms.Tests;

public class WeekMathTests
{
    [Fact]
    public void BR01_week_math()
    {
        Assert.Equal(new DateOnly(2026, 12, 14), WeekMath.WeekStartOf(new(2026, 12, 20)));
        Assert.Equal(new DateOnly(2026, 12, 21), WeekMath.WeekStartOf(new(2026, 12, 26)));
        Assert.Equal(new DateOnly(2026, 12, 21), WeekMath.WeekStartOf(new(2026, 12, 21)));
        Assert.Equal(Enumerable.Range(21, 6).Select(d => new DateOnly(2026, 12, d)), WeekMath.WorkDays(new(2026, 12, 21)));
        Assert.Equal(52, WeekMath.IsoWeek(new(2026, 12, 21)));
        Assert.Equal(new DateOnly(2026, 12, 14), WeekMath.DefaultPlanningWeek(new(2026, 12, 15)));
        Assert.Equal(new DateOnly(2026, 12, 21), WeekMath.DefaultPlanningWeek(new(2026, 12, 18)));
        Assert.Equal(new DateOnly(2026, 12, 21), WeekMath.DefaultPlanningWeek(new(2026, 12, 20)));
        Assert.Equal("Thứ Năm 24/12", WeekMath.DayLabel(new(2026, 12, 24)));
        Assert.Equal("21–26/12", WeekMath.RangeLabel(new(2026, 12, 21)));
    }

    [Fact]
    public void BR13_deadline_is_sunday_2359_vietnam()
    {
        var clock = new FakeClock();
        var d = WeekMath.DeadlineUtc(new(2026, 12, 21), "Chủ nhật 23:59", clock);
        Assert.InRange(d, new DateTime(2026, 12, 20, 16, 59, 59, DateTimeKind.Utc), new DateTime(2026, 12, 20, 16, 59, 59, 999, DateTimeKind.Utc));
        Assert.True(d < new DateTime(2026, 12, 20, 17, 0, 0, DateTimeKind.Utc));
        Assert.Equal(new DateTime(2026, 12, 20, 13, 0, 59, 999, DateTimeKind.Utc), WeekMath.DeadlineUtc(new(2026, 12, 21), "Chủ nhật 20:00", clock));
        Assert.Equal(d, WeekMath.DeadlineUtc(new(2026, 12, 21), "không đọc được", clock));
    }
}

[Collection(nameof(AppCollection))]
public class PlanSchemaTests(AppFixture app)
{
    private async Task SaveAsync(params WeeklyPlan[] plans)
    {
        using var scope = app.Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        db.WeeklyPlans.AddRange(plans);
        await db.SaveChangesAsync();
    }

    [Fact]
    public async Task BR01_week_start_must_be_monday()
    {
        var rep = await app.NewRepAsync();
        await Assert.ThrowsAsync<DbUpdateException>(() => SaveAsync(new WeeklyPlan { RepId = rep.Id, WeekStart = new(2026, 12, 22) }));
    }

    [Fact]
    public async Task BR10_one_plan_per_rep_per_week()
    {
        var rep = await app.NewRepAsync();
        await SaveAsync(new WeeklyPlan { RepId = rep.Id, WeekStart = new(2026, 12, 21) });
        await Assert.ThrowsAsync<DbUpdateException>(() => SaveAsync(new WeeklyPlan { RepId = rep.Id, WeekStart = new(2026, 12, 21) }));
    }
}
