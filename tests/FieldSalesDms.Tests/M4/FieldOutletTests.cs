using System.Net;
using FieldSalesDms.Web.Domain;
using FieldSalesDms.Web.Services;
using Microsoft.EntityFrameworkCore;
using static FieldSalesDms.Tests.M4.M4Data;

namespace FieldSalesDms.Tests.M4;

/// <summary>Chuyên viên thêm điểm bán (F8) và xem thẻ điểm bán (BR-57, 96, 97, 199, 207, 212).</summary>
[Collection(nameof(AppCollection))]
public class FieldOutletTests(AppFixture app)
{
    private static NewOutletInput Input(int commune, string phone = "0987000111", bool consent = true, Guid? clientId = null) =>
        new(clientId ?? Guid.NewGuid(), phone, "Tạp hóa Thanh Bình", "Hà Văn Bình", "Thôn Nà Lẹng", commune, OutletType.Grocery, 21.0, 105.0, 12, null, consent);

    private Task<OutletCreateResult> Create(AppUser rep, NewOutletInput input) =>
        app.AsUser<OutletService, OutletCreateResult>(rep.Id, (o, s) => o.CreateByRepAsync(s, input));

    private static string Phone() => "098" + Random.Shared.Next(1_000_000, 9_999_999);

    [Fact]
    public async Task BR207_cannot_save_new_outlet_without_owner_consent()
    {
        var rep = await app.NewRepAsync();
        var commune = await app.NewCommuneAsync();
        var r = await Create(rep, Input(commune, Phone(), consent: false));
        Assert.Equal("Cần chủ điểm đồng ý trước khi lưu", r.Error);
        Assert.False(await app.Db(db => db.Outlets.AnyAsync(o => o.CreatedById == rep.Id)));
    }

    [Fact]
    public async Task BR207_consent_time_user_and_version_recorded()
    {
        var rep = await app.NewRepAsync();
        var commune = await app.NewCommuneAsync();
        using var _ = app.Clock.Freeze(Now);
        var r = await Create(rep, Input(commune, Phone()));
        var o = await app.Db(db => db.Outlets.SingleAsync(x => x.Id == r.OutletId));
        Assert.Equal((Now, rep.Id, "1"), (o.OwnerConsentAtUtc!.Value, o.OwnerConsentById!.Value, o.OwnerConsentVersion));
    }

    [Fact]
    public async Task BR96_duplicate_phone_suggests_existing_outlet()
    {
        var rep = await app.NewRepAsync();
        var phone = Phone();
        var existing = await app.NewOutletAtAsync(rep.Id, phone: phone);
        var spaced = $"{phone[..4]} {phone[4..7]} {phone[7..]}";
        var lookup = await app.AsUser<OutletService, PhoneLookup>(rep.Id, (o, s) => o.FindByPhoneAsync(s, spaced));
        Assert.Equal((existing, "Tạp hóa Hòa", false), (lookup.OwnOutletId!.Value, lookup.OwnOutletName, lookup.ExistsOutsideScope));
        var r = await Create(rep, Input(await app.NewCommuneAsync(), spaced));
        Assert.Equal((existing, "Số điện thoại đã có ở điểm bán Tạp hóa Hòa"), (r.ExistingOutletId!.Value, r.Error));
        var html = await (await app.ClientAsync(rep.UserName!)).GetStringAsync($"/field/diem-ban/moi?handler=Phone&phone={phone}");
        Assert.Contains("Tạp hóa Hòa", html);
        Assert.Contains($"href=\"/field/phieu-don/{existing}\"", html);
    }

    [Fact]
    public async Task BR96_duplicate_phone_of_other_rep_does_not_leak_name()
    {
        var a = await app.NewRepAsync();
        var b = await app.NewRepAsync();
        var phone = Phone();
        await app.NewOutletAtAsync(a.Id, phone: phone, name: "Quán Bí Mật");
        var lookup = await app.AsUser<OutletService, PhoneLookup>(b.Id, (o, s) => o.FindByPhoneAsync(s, phone));
        Assert.Equal(((int?)null, (string?)null, true), (lookup.OwnOutletId, lookup.OwnOutletName, lookup.ExistsOutsideScope));
        Assert.Equal("Số điện thoại đã có ở một điểm bán khác, báo Giám sát", (await Create(b, Input(await app.NewCommuneAsync(), phone))).Error);
        var html = await (await app.ClientAsync(b.UserName!)).GetStringAsync($"/field/diem-ban/moi?handler=Phone&phone={phone}");
        Assert.DoesNotContain("Quán Bí Mật", html);
    }

    [Fact]
    public async Task BR96_defaults_commune_from_plan_and_type_from_last_choice()
    {
        var rep = await app.NewRepAsync();
        var (x, y) = (await app.NewCommuneAsync(), await app.NewCommuneAsync());
        using var _ = app.Clock.Freeze(Now);
        Assert.Null((await Create(rep, Input(y, Phone()) with { Type = OutletType.Store })).Error);
        var noPlan = await app.AsUser<OutletService, (int?, OutletType?)>(rep.Id, (o, s) => o.GetNewOutletDefaultsAsync(s, Today));
        Assert.Equal(((int?)y, (OutletType?)OutletType.Store), noPlan);
        await app.PlanAsync(rep.Id, Today, [x], []);
        var planned = await app.AsUser<OutletService, (int?, OutletType?)>(rep.Id, (o, s) => o.GetNewOutletDefaultsAsync(s, Today));
        Assert.Equal(((int?)x, (OutletType?)OutletType.Store), planned);
        var html = await (await app.ClientAsync(rep.UserName!)).GetStringAsync("/field/diem-ban/moi");
        Assert.Contains($"value=\"{x}\" selected", html);
    }

    [Fact]
    public async Task BR97_phone_must_be_ten_digits_starting_with_zero()
    {
        var rep = await app.NewRepAsync();
        var r = await Create(rep, Input(await app.NewCommuneAsync(), "091233451"));
        Assert.Equal(("Số điện thoại phải có 10 số, bắt đầu bằng 0", "Phone"), (r.Error, r.Field));
    }

    [Fact]
    public async Task BR57_new_outlet_active_but_unverified()
    {
        var rep = await app.NewRepAsync();
        using var _ = app.Clock.Freeze(Now);
        var r = await Create(rep, Input(await app.NewCommuneAsync(), Phone()));
        var o = await app.Db(db => db.Outlets.SingleAsync(x => x.Id == r.OutletId));
        Assert.Equal((false, rep.Id, rep.Id, 21.0), (o.IsVerified, o.AssignedRepId!.Value, o.CreatedById!.Value, o.Latitude!.Value));
        var today = await app.AsUser<SmartEntryService, IReadOnlyList<TodayOutlet>>(rep.Id, (x, s) => x.GetTodayOutletsAsync(s, Today, 21.0, 105.0));
        Assert.Contains(today, t => t.OutletId == o.Id && t.Source == TodaySource.Nearby);
        Assert.Contains("chờ Giám sát xác minh", await (await app.ClientAsync(rep.UserName!)).GetStringAsync($"/field/diem-ban/{o.Id}"));
    }

    [Fact]
    public async Task BR199_new_outlet_resend_returns_same_outlet()
    {
        var rep = await app.NewRepAsync();
        var api = await FieldApiClient.LoginAsync(app, rep.UserName!);
        var input = Input(await app.NewCommuneAsync(), Phone());
        var a = await FieldApiClient.ReadAsync(await api.PostJsonAsync("/field/api/outlets", input));
        var b = await FieldApiClient.ReadAsync(await api.PostJsonAsync("/field/api/outlets", input));
        Assert.Equal(a.GetProperty("outletId").GetInt32(), b.GetProperty("outletId").GetInt32());
        Assert.False(a.GetProperty("duplicate").GetBoolean());
        Assert.True(b.GetProperty("duplicate").GetBoolean());
        Assert.Equal(1, await app.Db(db => db.Outlets.CountAsync(o => o.CreatedById == rep.Id)));
    }

    [Fact]
    public async Task BR199_visit_at_outlet_created_offline_resolved_by_outlet_client_id()
    {
        var rep = await app.NewRepAsync();
        var prodA = await app.NewProductAsync("Sản phẩm A");
        using (app.Clock.Freeze(Now.AddHours(-1))) await app.ReceiveAsync(rep, prodA.Id, 20);
        using var _ = app.Clock.Freeze(Now);
        var api = await FieldApiClient.LoginAsync(app, rep.UserName!);
        var k = Guid.NewGuid();
        var outlet = (await FieldApiClient.ReadAsync(await api.PostJsonAsync("/field/api/outlets", Input(await app.NewCommuneAsync(), Phone(), clientId: k)))).GetProperty("outletId").GetInt32();
        var visit = Sold(0, await app.VisitPhotoAsync(rep.Id), (prodA.Id, 2)) with { OutletId = null, OutletClientId = k, Queued = true };
        var r = await FieldApiClient.ReadAsync(await api.PostJsonAsync("/field/api/visits", visit));
        Assert.Equal(outlet, await app.Db(db => db.Visits.Where(v => v.Id == r.GetProperty("visitId").GetInt32()).Select(v => v.OutletId).SingleAsync()));
    }

    [Fact]
    public async Task F8_page_asks_phone_first_and_shows_consent_text()
    {
        var rep = await app.NewRepAsync();
        var r = await (await app.ClientAsync(rep.UserName!)).GetAsync("/field/diem-ban/moi?lat=21.85&lng=106.75");
        Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        var html = await r.Content.ReadAsStringAsync();
        Assert.True(html.IndexOf("id=\"Phone\"", StringComparison.Ordinal) < html.IndexOf("id=\"Name\"", StringComparison.Ordinal));
        Assert.Contains("inputmode=\"tel\"", html);
        Assert.Contains("Chủ điểm đã đồng ý", html);
        Assert.Contains("Chủ điểm có quyền xin xóa", html);
        Assert.Contains("data-lat=\"21.85\"", html);
        Assert.Matches("src=\"/js/outlet-form[.a-z0-9]*\\.js\"", html);
    }

    [Fact]
    public async Task BR212_shop_detail_shows_estimate_and_ask_why()
    {
        var rep = await app.NewRepAsync();
        var prodA = await app.NewProductAsync("Sản phẩm A");
        var outlet = await app.NewOutletAtAsync(rep.Id, orderCycleDays: 14, lastVisitAtUtc: Now.AddDays(-30));
        await app.InsertVisitAsync(rep.Id, outlet, lines: [(prodA.Id, 50)], visitedAtUtc: Now.AddDays(-30));
        using var _ = app.Clock.Freeze(Now);
        var c = await app.ClientAsync(rep.UserName!);
        var html = await c.GetStringAsync($"/field/diem-ban/{outlet}");
        Assert.Contains("có thể đang lấy hàng nơi khác", html);
        Assert.Contains("30 ngày chưa ghé", html);
        Assert.Contains($"href=\"/field/phieu-don/{outlet}\"", html);
        Assert.Contains("Tạp hóa Hòa", await c.GetStringAsync("/field/diem-ban?q=tap+hoa"));
        Assert.Contains("Tạp hóa Hòa", await c.GetStringAsync("/field/diem-ban?loc=tat-ca"));
        var other = await app.NewRepAsync();
        Assert.Equal(HttpStatusCode.NotFound, (await (await app.ClientAsync(other.UserName!)).GetAsync($"/field/diem-ban/{outlet}")).StatusCode);
    }
}
