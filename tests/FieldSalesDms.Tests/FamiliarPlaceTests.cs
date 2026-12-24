using FieldSalesDms.Web.Data;
using FieldSalesDms.Web.Domain;
using FieldSalesDms.Web.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using FieldSalesDms.Tests.M4;

namespace FieldSalesDms.Tests;

[Collection(nameof(AppCollection))]
public class FamiliarPlaceTests(AppFixture app)
{
    private sealed record World(AppUser Rep, int O1, int O2, int O3, int O9, int D, string AreaName, string O1Name);

    /// <summary>Phân hiệu riêng: R có O1 (21.8500), O2 (21.8510), O3 (21.8560); người khác có O9 sát O1; nhà phân phối D ở 21.8700; O1 thuộc khu vực của R.</summary>
    private async Task<World> Build()
    {
        var branch = await app.NewBranchAsync();
        var (rep, other) = (await app.NewRepAsync(branch), await app.NewRepAsync(branch));
        var (areaId, areaCommune) = await app.NewAreaAsync(branch, rep.Id);
        var plain = await app.NewCommuneAsync();
        var o1Name = "Tạp hóa O1 " + TestData.Unique();
        var o1 = await app.NewOutletAsync(o1Name, rep: rep.Id, communeId: areaCommune);
        var o2 = await app.NewOutletAsync("Tạp hóa O2", rep: rep.Id, communeId: plain);
        var o3 = await app.NewOutletAsync("Tạp hóa O3", rep: rep.Id, communeId: plain);
        var o9 = await app.NewOutletAsync("Tạp hóa O9", rep: other.Id, communeId: plain);
        foreach (var (id, lat) in new[] { (o1, 21.8500), (o2, 21.8510), (o3, 21.8560), (o9, 21.8501) })
            await app.EditOutlet(id, o => (o.Latitude, o.Longitude) = (lat, 106.7500));
        var d = await app.NewDistributorAsync(branch, lat: 21.8700, lng: 106.7500);
        using var scope = app.Factory.Services.CreateScope();
        var area = await scope.ServiceProvider.GetRequiredService<AppDbContext>().SalesAreas.Where(a => a.Id == areaId).Select(a => a.Name).SingleAsync();
        return new(rep, o1, o2, o3, o9, d, area, o1Name);
    }

    private Task<NearbyResult> Find(AppUser rep, double lat, double lng = 106.75) =>
        app.PlacesAs(rep, (p, s) => p.FindAsync(s, lat, lng));

    [Fact]
    public async Task BR191_nearest_outlet_within_familiar_radius()
    {
        var w = await Build();
        var r = await Find(w.Rep, 21.8503);
        Assert.Equal(w.O1, r.Nearest!.OutletId);
        Assert.InRange(r.Nearest.DistanceMeters, 30, 37);
        Assert.Equal([w.O2, w.O3], r.Others.Select(o => o.OutletId));
        Assert.DoesNotContain(r.Others, o => o.OutletId == w.O9);
        Assert.False(r.OfferNewOutlet);
    }

    [Fact]
    public async Task BR191_nearest_outlet_visited_today_shows_time_instead_of_new_ticket()
    {
        var w = await Build();
        using var _ = app.Clock.Freeze(M4Data.Now);
        Assert.Null((await Find(w.Rep, 21.8500)).NearestDoneAtUtc);

        var photo = await app.VisitPhotoAsync(w.Rep.Id, M4Data.Now.AddMinutes(-1), 21.8500, 106.75);
        var saved = await app.SaveVisitAsync(w.Rep, M4Data.NotSold(w.O1, await app.ReasonIdAsync("Còn hàng"), photo) with { Latitude = 21.8500, Longitude = 106.75 });
        Assert.Null(saved.Error);

        var r = await Find(w.Rep, 21.8500);
        Assert.Equal(w.O1, r.Nearest!.OutletId);
        Assert.Equal(M4Data.Now, r.NearestDoneAtUtc);
    }

    [Fact]
    public async Task BR191_sales_area_name_shown()
    {
        var w = await Build();
        Assert.Equal(w.AreaName, (await Find(w.Rep, 21.8503)).SalesAreaName);
    }

    [Fact]
    public async Task BR191_no_outlet_nearby_offers_new_outlet()
    {
        var w = await Build();
        var r = await Find(w.Rep, 21.8650);
        Assert.Null(r.Nearest);
        Assert.True(r.OfferNewOutlet);
        Assert.Null(r.Distributor);
        Assert.Empty(r.Others);
    }

    [Fact]
    public async Task BR191_distributor_nearby_suggests_receipt()
    {
        var w = await Build();
        var r = await Find(w.Rep, 21.8701);
        Assert.Equal(w.D, r.Distributor!.DistributorId);
        using var _ = app.Clock.Freeze(new DateTime(2026, 12, 20, 3, 0, 0, DateTimeKind.Utc));
        var html = await (await app.ClientAsync(w.Rep.UserName!)).GetStringAsync("/field/gan-day?lat=21.8701&lng=106.75");
        Assert.Contains("Lập phiếu nhận hàng", html);
        Assert.Contains($"href=\"/field/hang/nhap-hang?npp={w.D}\"", html);
    }

    [Fact]
    public async Task BR191_closed_outlet_is_not_familiar()
    {
        var w = await Build();
        await app.EditOutlet(w.O1, o => o.LifecycleStage = LifecycleStage.Closed);
        Assert.Equal(w.O2, (await Find(w.Rep, 21.8503)).Nearest!.OutletId);
    }

    [Fact]
    public async Task BR191_near_partial_renders_card()
    {
        var w = await Build();
        var c = await app.ClientAsync(w.Rep.UserName!);
        var html = await c.GetStringAsync("/field/gan-day?lat=21.8503&lng=106.75&acc=12");
        Assert.Contains("Bạn đang ở gần", html);
        Assert.Contains(w.O1Name, html);
        Assert.Contains("Điểm khác gần đây", html);
        Assert.Contains("Khu vực " + w.AreaName, html);
        Assert.Contains($"href=\"/field/phieu-don/{w.O1}\"", html);
        Assert.DoesNotContain("<html", html);

        var none = await c.GetStringAsync("/field/gan-day");
        Assert.Contains("Chưa lấy được vị trí", none);
        Assert.Contains("Thử lại", none);

        var empty = await c.GetStringAsync("/field/gan-day?lat=21.8650&lng=106.75");
        Assert.Contains("Lưu chỗ này thành điểm bán mới", empty);
    }

    [Fact]
    public async Task BR120_today_page_requests_location_once()
    {
        var rep = await app.NewRepAsync();
        var c = await app.ClientAsync(rep.UserName!);
        var html = await c.GetStringAsync("/field");
        Assert.Contains("data-geo-load=\"/field/gan-day\"", html);
        Assert.Matches("src=\"/js/geo[^\"]*\\.js", html);
        var js = await c.GetStringAsync("/js/geo.js");
        Assert.DoesNotContain("watchPosition", js);
        Assert.Contains("getCurrentPosition", js);
    }

    [Fact]
    public async Task BR55_office_user_cannot_open_near_card()
    {
        var r = await (await app.ClientAsync("0912000002")).GetAsync("/field/gan-day?lat=21.85&lng=106.75");
        Assert.Equal(System.Net.HttpStatusCode.Redirect, r.StatusCode);
    }
}

public static class PlaceKit
{
    public static async Task<T> PlacesAs<T>(this AppFixture app, AppUser user, Func<FamiliarPlaceService, UserScope, Task<T>> act)
    {
        await using var scope = app.ScopeAs(user.Id);
        var sp = scope.ServiceProvider;
        return await act(sp.GetRequiredService<FamiliarPlaceService>(), await sp.GetRequiredService<ScopeService>().CurrentAsync());
    }
}
