using FieldSalesDms.Web.Data;
using FieldSalesDms.Web.Services;
using Microsoft.Extensions.DependencyInjection;

namespace FieldSalesDms.Tests;

public class CommonTests
{
    [Fact]
    public void BR02_start_of_day_utc_is_17h_previous_day()
    {
        Assert.Equal(new DateTime(2026, 12, 14, 17, 0, 0, DateTimeKind.Utc), new SystemClock().StartOfDayUtc(new(2026, 12, 15)));
        Assert.Equal(DateTimeKind.Utc, new FakeClock().StartOfDayUtc(new(2026, 12, 15)).Kind);
    }

    [Fact]
    public void Geo_distance_of_0_001_degree_latitude_is_about_111_m()
    {
        var d = Geo.DistanceMeters(21.0, 105.0, 21.001, 105.0);
        Assert.InRange(d, 110.7, 111.7);
        var (minLat, maxLat, minLng, maxLng) = Geo.Box(21.0, 105.0, 111.2);
        Assert.InRange(maxLat - 21.0, 0.00099, 0.00101);
        Assert.True(minLat < 21.0 && minLng < 105.0 && maxLng > 105.0);
    }

    [Fact]
    public void BR01_working_days_skip_sunday()
    {
        Assert.Equal(4, WorkCalendar.WorkingDaysBetween(new(2026, 12, 15), new(2026, 12, 19)));
        Assert.Equal(1, WorkCalendar.WorkingDaysBetween(new(2026, 12, 19), new(2026, 12, 21)));
        Assert.Equal(24, WorkCalendar.WorkingDaysBetween(new(2026, 11, 16), new(2026, 12, 14)));
        Assert.False(WorkCalendar.IsWorkingDay(new(2026, 12, 20)));
        Assert.True(WorkCalendar.IsWorkingDay(new(2026, 12, 19)));
    }
}

[Collection(nameof(AppCollection))]
public class RepLockTests(AppFixture app)
{
    [Fact]
    public async Task BR200_rep_lock_requires_transaction()
    {
        using var scope = app.Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        await Assert.ThrowsAsync<InvalidOperationException>(() => RepLock.AcquireAsync(db, Guid.NewGuid()));

        await using var tx = await db.Database.BeginTransactionAsync();
        await RepLock.AcquireAsync(db, Guid.NewGuid()); // trong giao dịch thì được
    }
}
