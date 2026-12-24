using FieldSalesDms.Tests.M4;
using FieldSalesDms.Web.Domain;
using FieldSalesDms.Web.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace FieldSalesDms.Tests.M6;

[Collection(nameof(AppCollection))]
public class KpiSeedTests(AppFixture app)
{
    [Fact]
    public async Task BR111_seed_creates_12_kpis_with_weights_50_30_20()
    {
        var kpis = await app.Db(db => db.KpiDefinitions.AsNoTracking().OrderBy(k => k.SortOrder).ToListAsync());
        Assert.Equal(12, kpis.Count);
        Assert.Equal(Enumerable.Range(1, 12).Select(i => $"K{i:00}"), kpis.Select(k => k.Code));
        Assert.Equal(50, kpis.Where(k => k.Group == KpiGroup.Result).Sum(k => k.Weight));
        Assert.Equal(30, kpis.Where(k => k.Group == KpiGroup.Activity).Sum(k => k.Weight));
        Assert.Equal(20, kpis.Where(k => k.Group == KpiGroup.Discipline).Sum(k => k.Weight));
        Assert.All(kpis.Where(k => k.Code is "K01" or "K02" or "K03"), k => Assert.Null(k.DefaultTarget));
        Assert.Equal(15m, kpis.Single(k => k.Code == "K04").DefaultTarget);
        Assert.Equal("Phiếu đúng vị trí", kpis.Single(k => k.Code == "K08").Name);
    }

    [Fact]
    public async Task BR111_reseed_keeps_edited_weights_and_adds_missing_codes()
    {
        await app.Db(db => db.KpiDefinitions.Where(k => k.Code == "K12").ExecuteUpdateAsync(x => x.SetProperty(k => k.Weight, 7)));
        try
        {
            using (var scope = app.Factory.Services.CreateScope())
                await scope.ServiceProvider.GetRequiredService<FieldSalesDms.Web.Data.Seed.DbSeeder>().RunAsync();
            Assert.Equal(7, await app.Db(db => db.KpiDefinitions.Where(k => k.Code == "K12").Select(k => k.Weight).SingleAsync()));
            Assert.Equal(12, await app.Db(db => db.KpiDefinitions.CountAsync()));
        }
        finally
        {
            await app.Db(db => db.KpiDefinitions.Where(k => k.Code == "K12").ExecuteUpdateAsync(x => x.SetProperty(k => k.Weight, 3)));
        }
    }

    [Fact]
    public async Task Setting_get_bool_and_int_list()
    {
        using var scope = app.Factory.Services.CreateScope();
        var settings = scope.ServiceProvider.GetRequiredService<SettingService>();
        Assert.Equal(new[] { 90, 75, 60 }, await settings.GetIntListAsync("KpiGradeThresholds", [1]));
        Assert.Equal(new[] { 50, 75, 100 }, await settings.GetIntListAsync("NewRepRampPercent", [1]));
        Assert.Null(await settings.GetAsync("SupervisorCanViewKpi")); // BR-118: thành quyền kpi.view
    }
}
