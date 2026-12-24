using System.Net;
using System.Text.RegularExpressions;
using FieldSalesDms.Web.Domain;
using FieldSalesDms.Web.Pages.Field.DiemBan;
using FieldSalesDms.Web.Services;
using Microsoft.EntityFrameworkCore;
using static FieldSalesDms.Tests.M4.M4Data;

namespace FieldSalesDms.Tests.M4;

/// <summary>Phần bổ sung theo bản mẫu điện thoại: màn Đã lưu phiếu, ảnh nhỏ trong danh sách, hồ sơ điểm bán, Nên ghé tuần này.</summary>
[Collection(nameof(AppCollection))]
public class FieldMockupTests(AppFixture app)
{
    private static string Text(string html) => Regex.Replace(WebUtility.HtmlDecode(Regex.Replace(html, "<[^>]+>", " ")), @"\s+", " ");

    private async Task<(AppUser Rep, Product ProdA, int X)> RepAsync()
    {
        var rep = await app.NewRepAsync();
        var prodA = await app.NewProductAsync("Sản phẩm A");
        using (app.Clock.Freeze(Now.AddDays(-60))) await app.ReceiveAsync(rep, prodA.Id, 100);
        return (rep, prodA, await app.NewCommuneAsync());
    }

    [Fact]
    public async Task BR91_next_outlet_after_saving_is_first_unvisited_planned_outlet_then_planned_commune()
    {
        var (rep, prodA, x) = await RepAsync();
        var a = await app.NewOutletAtAsync(rep.Id, x, name: "Điểm A", lat: 21.00);
        var b = await app.NewOutletAtAsync(rep.Id, x, name: "Điểm B", lat: 21.01);
        var c = await app.NewOutletAtAsync(rep.Id, x, name: "Điểm C", lat: 21.02);
        var d = await app.NewOutletAtAsync(rep.Id, x, name: "Điểm D", lat: 21.03);
        await app.PlanAsync(rep.Id, Today, [x], [a, b, c]);
        using var _ = app.Clock.Freeze(Now);

        await app.InsertVisitAsync(rep.Id, a, lines: [(prodA.Id, 20)]);
        var next = await app.AsUser<SmartEntryService, TodayOutlet?>(rep.Id, (svc, s) => svc.NextPlannedAsync(s, Today, a));
        Assert.Equal((b, TodaySource.Planned), (next!.OutletId, next.Source));
        Assert.InRange(next.DistanceMeters!.Value, 1000, 1200); // 0,01 độ vĩ ≈ 1,1 km từ điểm vừa ghé

        await app.InsertVisitAsync(rep.Id, b);
        await app.InsertVisitAsync(rep.Id, c, lines: [(prodA.Id, 5)]);
        next = await app.AsUser<SmartEntryService, TodayOutlet?>(rep.Id, (svc, s) => svc.NextPlannedAsync(s, Today, c));
        Assert.Equal((d, TodaySource.PlannedCommune), (next!.OutletId, next.Source));

        var day = await app.AsUser<SmartEntryService, FieldDay>(rep.Id, (svc, s) => svc.DaySummaryAsync(s, Today));
        Assert.Equal(new FieldDay(3, 25, 75), day);
        var route = await app.AsUser<SmartEntryService, IReadOnlyList<DayStop>>(rep.Id, (svc, s) => svc.TodayRouteAsync(s, Today));
        Assert.Equal([(a, true), (b, false), (c, true)], route.Select(r => (r.OutletId, r.Sold)));
    }

    [Fact]
    public async Task BR91_saved_screen_shows_day_numbers_route_and_next_outlet()
    {
        var (rep, prodA, x) = await RepAsync();
        var a = await app.NewOutletAtAsync(rep.Id, x, name: "Điểm Vừa Ghé", lat: 21.00);
        var b = await app.NewOutletAtAsync(rep.Id, x, name: "Điểm Kế Tiếp", lat: 21.01);
        await app.PlanAsync(rep.Id, Today, [x], [a, b]);
        using var _ = app.Clock.Freeze(Now);
        await app.InsertVisitAsync(rep.Id, a, lines: [(prodA.Id, 20)]);

        var c = await app.ClientAsync(rep.UserName!);
        var html = WebUtility.HtmlDecode(await c.GetStringAsync($"/field/phieu-don/{a}?handler=Saved"));
        var text = Text(html);
        Assert.Contains("Hôm nay đã ghé 1 điểm, 20 bao", text);
        Assert.Contains("Còn trên tay 80 bao", text);
        Assert.Contains("Điểm tiếp theo, cách 1,1 km Điểm Kế Tiếp", text);
        Assert.Contains($"href=\"/field/diem-ban/{b}\"", html);
        Assert.Contains("class=\"f-route\"", html);
        Assert.DoesNotContain("<html", html); // chỉ phần ghép vào màn Đã lưu, không có khung trang
        Assert.DoesNotContain("leaflet", html, StringComparison.OrdinalIgnoreCase);

        // Ghé hết rồi thì không có điểm tiếp theo
        await app.InsertVisitAsync(rep.Id, b);
        Assert.Contains("Hôm nay không còn điểm chưa ghé trong kế hoạch.", Text(await c.GetStringAsync($"/field/phieu-don/{b}?handler=Saved")));
    }

    [Fact]
    public async Task BR161_outlet_lists_show_small_front_photo_or_placeholder()
    {
        var (rep, _, x) = await RepAsync();
        var withPhoto = await app.NewOutletAtAsync(rep.Id, x, name: "Có Ảnh " + TestData.Unique(), frontPhoto: true);
        await app.NewOutletAtAsync(rep.Id, x, name: "Không Ảnh " + TestData.Unique());
        var photo = await app.Db(db => db.Outlets.Where(o => o.Id == withPhoto).Select(o => o.FrontPhotoId).SingleAsync());
        await app.PlanAsync(rep.Id, Today, [x], [withPhoto]);
        using var _ = app.Clock.Freeze(Now);

        var c = await app.ClientAsync(rep.UserName!);
        foreach (var url in new[] { "/field/diem-ban?loc=tat-ca", "/field/diem-ban", "/field" })
        {
            var html = WebUtility.HtmlDecode(await c.GetStringAsync(url));
            Assert.Contains($"src=\"/photos/{photo}/thumb\" alt=\"Ảnh mặt tiền\" loading=\"lazy\"", html);
            Assert.Contains("f-thumb noimg", html);
        }
    }

    [Fact]
    public async Task BR140_field_outlet_card_shows_recent_purchases_and_licence()
    {
        var (rep, prodA, x) = await RepAsync();
        var o = await app.NewOutletAtAsync(rep.Id, x, name: "Điểm Hồ Sơ", orderCycleDays: 7);
        await app.EditOutlet(o, e => (e.RetailLicenseNo, e.RetailLicenseExpiry) = ("GP-1", new DateOnly(2027, 5, 31)));
        foreach (var (days, qty) in new[] { (40, 10), (30, 20), (20, 30), (15, 25), (10, 40) })
            await app.InsertVisitAsync(rep.Id, o, lines: [(prodA.Id, qty / 5)], visitedAtUtc: Now.AddDays(-days));
        await app.InsertVisitAsync(rep.Id, o, lines: [(prodA.Id, 3)], visitedAtUtc: Now.AddDays(-5), cancelled: true);
        using var _ = app.Clock.Freeze(Now);

        var html = WebUtility.HtmlDecode(await (await app.ClientAsync(rep.UserName!)).GetStringAsync($"/field/diem-ban/{o}"));
        var text = Text(html);
        // 4 lần mua gần nhất (phiếu hủy không tính), lần cuối 10 ngày trước, quá chu kỳ 7 ngày
        Assert.Contains("Các lần mua gần đây: 16/11 4 bao, 26/11 6 bao, 01/12 5 bao, 06/12 8 bao, sau đó chưa lấy", html);
        Assert.Contains("Lần trước mua 8 bao.", text);
        Assert.Contains("Giấy phép bán lẻ Còn đến 05/2027", text);
    }

    [Fact]
    public void BR140_licence_text_warns_when_missing_expired_or_within_30_days()
    {
        var today = new DateOnly(2026, 12, 18);
        Assert.Equal(("Chưa có", true), DetailModel.LicenseText(null, null, today));
        Assert.Equal(("Hết hạn từ 17/12/2026", true), DetailModel.LicenseText("GP", today.AddDays(-1), today));
        Assert.Equal(("Sắp hết hạn, 17/01/2027", true), DetailModel.LicenseText("GP", today.AddDays(30), today));
        Assert.Equal(("Còn đến 01/2027", false), DetailModel.LicenseText("GP", today.AddDays(31), today));
    }

    [Fact]
    public async Task BR134_week_plan_lists_visit_suggestions_from_the_same_ranking_as_the_day_plan()
    {
        var (rep, _, x) = await RepAsync();
        var risk = await app.NewOutletAtAsync(rep.Id, x, name: "Điểm Nguy Cơ", lastVisitAtUtc: Now.AddDays(-2));
        await app.EditOutlet(risk, o => o.LifecycleStage = LifecycleStage.AtRisk);
        await app.NewOutletAtAsync(rep.Id, x, name: "Điểm Bình Thường", lastVisitAtUtc: Now.AddDays(-1));
        await app.PlanAsync(rep.Id, Today, [x], []);
        using var _ = app.Clock.Freeze(Now);

        var text = Text(await (await app.ClientAsync(rep.UserName!)).GetStringAsync("/field/ke-hoach?tuan=2026-12-14"));
        var day = await app.AsUser<PlanService, IReadOnlyList<OutletSuggestion>>(rep.Id, (svc, s) => svc.SuggestOutletsAsync(s, x, Today));
        Assert.Equal("Điểm Nguy Cơ", day[0].Name);
        Assert.Contains($"Nên ghé tuần này 1 điểm Điểm Nguy Cơ", text);
        Assert.Contains("Có nguy cơ", text);
        Assert.DoesNotContain("Điểm Bình Thường", text);
    }
}
