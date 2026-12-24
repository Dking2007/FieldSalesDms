using System.Net;
using FieldSalesDms.Web.Data;
using FieldSalesDms.Web.Domain;
using FieldSalesDms.Web.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using static FieldSalesDms.Tests.M4.M4Data;

namespace FieldSalesDms.Tests.M4;

[Collection(nameof(AppCollection))]
public class LocationPingTests(AppFixture app)
{
    private async Task<bool> Ping(Guid repId, DateTime atUtc, LocationSource source = LocationSource.AppOpen)
    {
        using var scope = app.Factory.Services.CreateScope();
        return await scope.ServiceProvider.GetRequiredService<LocationPingService>().RecordAsync(repId, source, 21.0, 105.0, 12, atUtc);
    }

    private Task<List<LocationPing>> Pings(Guid repId) => app.Db(db => db.LocationPings.Where(p => p.RepId == repId).OrderBy(p => p.Id).ToListAsync());

    [Fact]
    public async Task BR120_ping_recorded_inside_work_hours_only()
    {
        var rep = await app.NewRepAsync();
        Assert.True(await Ping(rep.Id, Vn(16, 19, 59)));
        Assert.False(await Ping(rep.Id, Vn(16, 20, 1), LocationSource.Visit));
        Assert.False(await Ping(rep.Id, Vn(16, 5, 59), LocationSource.Visit));
        var p = Assert.Single(await Pings(rep.Id));
        Assert.Equal((Vn(16, 19, 59), Today, LocationSource.AppOpen), (p.AtUtc, p.BusinessDate, p.Source));
    }

    [Fact]
    public async Task BR120_no_ping_on_sunday() => Assert.False(await Ping((await app.NewRepAsync()).Id, Vn(20, 10), LocationSource.Visit));

    [Fact]
    public async Task BR120_app_open_ping_throttled_by_location_ping_minutes()
    {
        var rep = await app.NewRepAsync();
        Assert.True(await Ping(rep.Id, Vn(16, 10)));
        Assert.False(await Ping(rep.Id, Vn(16, 10, 10)));
        Assert.True(await Ping(rep.Id, Vn(16, 10, 11), LocationSource.Visit));
        Assert.True(await Ping(rep.Id, Vn(16, 10, 16)));
        Assert.Equal(3, (await Pings(rep.Id)).Count);
    }

    [Fact]
    public async Task BR120_on_site_visit_writes_ping_with_ref()
    {
        var rep = await app.NewRepAsync();
        var prodA = await app.NewProductAsync("Sản phẩm A");
        var outlet = await app.NewOutletAtAsync(rep.Id);
        using (app.Clock.Freeze(Now.AddHours(-1))) await app.ReceiveAsync(rep, prodA.Id, 30);
        using var _ = app.Clock.Freeze(Now);
        var input = Sold(outlet, await app.VisitPhotoAsync(rep.Id), (prodA.Id, 1)) with { VisitedAt = Now.AddMinutes(-2) };
        var r = await app.SaveVisitAsync(rep, input);
        var p = Assert.Single(await Pings(rep.Id), x => x.Source == LocationSource.Visit);
        Assert.Equal((r.VisitId, Now.AddMinutes(-2), 21.0, (double?)10), (p.RefId, p.AtUtc, p.Latitude, p.AccuracyMeters));

        await app.SaveVisitAsync(rep, Sold(outlet, null, (prodA.Id, 1)) with { EntryMode = EntryMode.Backfilled, VisitedAt = Vn(15, 9), StartedAt = Vn(15, 9) });
        await app.SaveVisitAsync(rep, Sold(outlet, await app.VisitPhotoAsync(rep.Id), (prodA.Id, 1)) with { Latitude = null, Longitude = null });
        Assert.Single(await Pings(rep.Id), x => x.Source == LocationSource.Visit);
    }

    [Fact]
    public async Task BR120_receipt_save_writes_ping()
    {
        var rep = await app.NewRepAsync();
        var prodA = await app.NewProductAsync("Sản phẩm A");
        var d = await app.NewDistributorAsync(rep.BranchId);
        var wh = await app.MainWarehouseAsync(d);
        using var _ = app.Clock.Freeze(Now);
        async Task<int> Receive(double? lat, double? lng)
        {
            var photo = await app.NewPhotoAsync(rep.Id);
            var r = await app.AsUser<StockService, ServiceResult<StockReceipt>>(rep.Id, (st, s) => st.CreateReceiptAsync(s,
                new NewReceipt(Guid.NewGuid(), d, wh, photo, null, null, [new(prodA.Id, 10)], lat, lng, 8, "may-a")));
            return r.Value!.Id;
        }
        var id = await Receive(21.1, 105.1);
        await Receive(null, null);
        var p = Assert.Single(await Pings(rep.Id));
        Assert.Equal((LocationSource.Receipt, (int?)id, 21.1, Now), (p.Source, p.RefId, p.Latitude, p.AtUtc));
        Assert.Equal("may-a", await app.Db(db => db.StockReceipts.Where(x => x.Id == id).Select(x => x.DeviceId).SingleAsync()));
    }

    [Fact]
    public async Task BR120_field_api_ping_records_app_open_and_outbox_age()
    {
        var rep = await app.NewRepAsync();
        using var _ = app.Clock.Freeze(Now);
        var api = await FieldApiClient.LoginAsync(app, rep.UserName!);
        var r = await api.PostJsonAsync("/field/api/pings", new { lat = 21.0, lng = 105.0, accuracy = 15.0, outboxPending = 2, outboxOldestAt = Now.AddHours(-5) });
        Assert.True((await FieldApiClient.ReadAsync(r)).GetProperty("recorded").GetBoolean());
        Assert.Single(await Pings(rep.Id), p => p.Source == LocationSource.AppOpen);
        Assert.Equal(Now.AddHours(-5).ToString("O"), await app.Db(db => db.UserPreferences.Where(p => p.UserId == rep.Id && p.Key == PrefKeys.OutboxOldestPendingAt).Select(p => p.Value).SingleAsync()));

        var again = await api.PostJsonAsync("/field/api/pings", new { outboxPending = 0 });
        Assert.False((await FieldApiClient.ReadAsync(again)).GetProperty("recorded").GetBoolean());
        Assert.False(await app.Db(db => db.UserPreferences.AnyAsync(p => p.UserId == rep.Id && p.Key == PrefKeys.OutboxOldestPendingAt)));
    }

    [Fact]
    public async Task BR208_rep_must_ack_location_notice_before_field()
    {
        var rep = await app.NewRepAsync();
        await app.Db(db => db.Users.Where(u => u.Id == rep.Id).ExecuteUpdateAsync(x => x.SetProperty(u => u.LocationNoticeAckVersion, (string?)null)));
        var c = await app.ClientAsync(rep.UserName!);

        var r = await c.GetAsync("/field/ke-hoach");
        Assert.Equal(HttpStatusCode.Redirect, r.StatusCode);
        Assert.Equal("/field/vi-tri?return=%2Ffield%2Fke-hoach", r.Headers.Location!.OriginalString);
        var page = await c.GetStringAsync("/field/vi-tri");
        Assert.Contains("Tôi đã hiểu", page);
        Assert.Contains("24 tháng", page);

        using (app.Clock.Freeze(Now))
        {
            var ack = await TestHttp.PostFormAsync(c, "/field/vi-tri?return=%2Ffield%2Fke-hoach", new Dictionary<string, string>());
            Assert.Equal("/field/ke-hoach", ack.Headers.Location?.OriginalString ?? ack.Headers.GetValues("HX-Redirect").Single());
        }
        Assert.Equal(HttpStatusCode.OK, (await c.GetAsync("/field")).StatusCode);
        var u = await app.Db(db => db.Users.SingleAsync(x => x.Id == rep.Id));
        Assert.Equal(("1", (DateTime?)Now), (u.LocationNoticeAckVersion, u.LocationNoticeAckAtUtc));

        using var scope = app.Factory.Services.CreateScope();
        var settings = scope.ServiceProvider.GetRequiredService<SettingService>();
        try
        {
            Assert.Null(await settings.UpdateAsync("LocationNoticeVersion", "2", null, isAdmin: true));
            Assert.Equal(HttpStatusCode.Redirect, (await c.GetAsync("/field")).StatusCode);
        }
        finally { await settings.UpdateAsync("LocationNoticeVersion", "1", null, isAdmin: true); }
    }

    [Fact]
    public async Task BR208_return_url_must_stay_inside_field_area()
    {
        var rep = await app.NewRepAsync();
        var c = await app.ClientAsync(rep.UserName!);
        var ack = await TestHttp.PostFormAsync(c, "/field/vi-tri?return=https%3A%2F%2Fevil.example", new Dictionary<string, string>());
        Assert.Equal("/field", ack.Headers.Location?.OriginalString ?? ack.Headers.GetValues("HX-Redirect").Single());
    }
}
