using System.Net;
using FieldSalesDms.Web.Data;
using FieldSalesDms.Web.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace FieldSalesDms.Tests;

[Collection(nameof(AppCollection))]
public class GeoTests(AppFixture app)
{
    private async Task With(Func<AppDbContext, GeoImportService, Task> act)
    {
        using var scope = app.Factory.Services.CreateScope();
        await act(scope.ServiceProvider.GetRequiredService<AppDbContext>(), scope.ServiceProvider.GetRequiredService<GeoImportService>());
    }

    [Fact]
    public Task Geo_seed_loads_fixture_provinces_and_communes() => With(async (db, _) =>
    {
        Assert.Equal(4, await db.Communes.CountAsync(c => c.Province.Name == "Lạng Sơn" && !c.Code.StartsWith("T")));
        Assert.Equal("Xã Vũ Sơn", (await db.CommuneAliases.SingleAsync(a => a.Commune.Name == "Vũ Lễ")).OldName);
    });

    [Fact]
    public Task Geo_import_is_idempotent() => With(async (db, geo) =>
    {
        async Task<(int, int, int)> Count() => (await db.Provinces.CountAsync(), await db.Communes.CountAsync(), await db.CommuneAliases.CountAsync());
        var before = await Count();
        Assert.Empty((await geo.ImportAsync(AppFixture.GeoFolder)).Errors);
        Assert.Equal(before, await Count());
    });

    [Fact]
    public Task Geo_import_reports_bad_rows_without_stopping() => With(async (db, geo) =>
    {
        var dir = Directory.CreateTempSubdirectory().FullName;
        await File.WriteAllTextAsync(Path.Combine(dir, "provinces.csv"), "code,name\n20,Lạng Sơn\n");
        await File.WriteAllTextAsync(Path.Combine(dir, "communes.csv"), "code,name,province_code\n99999,Xã Lạ,99\n06325,Tân Lập,20\n");
        await File.WriteAllTextAsync(Path.Combine(dir, "commune_aliases.csv"), "commune_code,old_name,old_district\n");
        var r = await geo.ImportAsync(dir);
        Assert.StartsWith("Dòng 2: không có tỉnh mã 99", Assert.Single(r.Errors));
        Assert.False(await db.Communes.AnyAsync(c => c.Code == "99999"));
        Directory.Delete(dir, true);
    });

    [Fact]
    public Task CommuneMatcher_understands_sloppy_names() => With(async (db, _) =>
    {
        var m = await CommuneMatcher.LoadAsync(db);
        var vuLe = (await db.Communes.SingleAsync(c => c.Name == "Vũ Lễ")).Id;
        var tanTien = (await db.Communes.SingleAsync(c => c.Name == "Tân Tiến" && c.Province.Name == "Ninh Bình")).Id;

        Assert.Equal(new CommuneMatch(vuLe, CommuneMatchKind.Exact, null), m.Match("xa vu le", "Lang Son"));
        Assert.Equal(vuLe, m.Match("X.Vũ Lễ", "tỉnh Lạng Sơn").CommuneId);
        Assert.Equal(new CommuneMatch(vuLe, CommuneMatchKind.ByOldName, "Tên cũ Vũ Sơn, nay là Vũ Lễ"), m.Match("Vũ Sơn", "Lạng Sơn"));
        Assert.Equal(CommuneMatchKind.Ambiguous, m.Match("Tân Tiến", null).Kind);
        Assert.Equal(tanTien, m.Match("Tân Tiến", "Ninh Bình").CommuneId);
        Assert.Equal(CommuneMatchKind.NotFound, m.Match("Không Có", "Lạng Sơn").Kind);
        Assert.Equal(CommuneMatchKind.Empty, m.Match(" ", null).Kind);
    });

    [Fact]
    public void Csv_reads_quoted_cells() =>
        Assert.Equal(["1", "Xã \"Mới\", cũ", ""], FieldSalesDms.Web.Services.Import.Csv.Split("1,\"Xã \"\"Mới\"\", cũ\","));

    [Fact]
    public async Task Communes_tab_lists_and_searches_without_diacritics()
    {
        var html = WebUtility.HtmlDecode(await (await app.ClientAsync("0912000002")).GetStringAsync("/admin/catalog/communes?q=vu le"));
        Assert.Contains("Vũ Lễ", html);
        Assert.DoesNotContain("Hưng Vũ", html);
        Assert.Contains("Nạp lại danh mục địa bàn", html);
    }

    [Fact]
    public async Task BR54_analyst_sees_communes_without_reload_button()
    {
        var c = await app.ClientAsync("0912000003");
        Assert.DoesNotContain("Nạp lại danh mục địa bàn", WebUtility.HtmlDecode(await c.GetStringAsync("/admin/catalog/communes")));
        var r = await TestHttp.PostFormAsync(c, "/admin/catalog/communes?handler=Reload", []);
        Assert.Equal(HttpStatusCode.Forbidden, r.StatusCode);
    }
}
