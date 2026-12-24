using FieldSalesDms.Web.Services;
using Microsoft.Extensions.DependencyInjection;

namespace FieldSalesDms.Tests.M4;

[Collection(nameof(AppCollection))]
public class SettingReadTests(AppFixture app)
{
    [Fact]
    public async Task Settings_parse_vietnamese_formats()
    {
        using var scope = app.Factory.Services.CreateScope();
        var s = scope.ServiceProvider.GetRequiredService<SettingService>();
        Assert.Equal(new[] { 5, 10, 20, 50 }, await s.GetIntListAsync("QuantityChips", []));
        Assert.Equal((new TimeOnly(6, 0), new TimeOnly(20, 0)), await s.GetWorkHoursAsync());
        var days = await s.GetWeekdaysAsync();
        Assert.DoesNotContain(DayOfWeek.Sunday, days);
        Assert.Equal(6, days.Count);
        Assert.True(await s.GetBoolAsync("RequireVisitPhoto", false));
        Assert.Equal(0.4m, await s.GetDecimalAsync("HabitEwmaAlpha", 1m));
    }

    [Fact]
    public async Task Settings_fall_back_when_value_cannot_be_read()
    {
        using var scope = app.Factory.Services.CreateScope();
        var s = scope.ServiceProvider.GetRequiredService<SettingService>();
        Assert.Equal(new[] { 1, 2 }, await s.GetIntListAsync("KhongCo", [1, 2]));
        Assert.Equal(2.5m, await s.GetDecimalAsync("KhongCo", 2.5m));
        Assert.Equal(new[] { 1, 2 }, await s.GetIntListAsync("CompanyName", [1, 2]));
    }
}
