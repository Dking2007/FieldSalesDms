using System.Net;
using System.Text.RegularExpressions;
using FieldSalesDms.Web.Domain;
using static FieldSalesDms.Tests.M4.M4Data;

namespace FieldSalesDms.Tests.M4;

/// <summary>Màn điện thoại của M4: Hôm nay (F2), Phiếu đơn (F3), Nhập bù (F4), Lịch sử (F9).</summary>
[Collection(nameof(AppCollection))]
public class FieldPagesTests(AppFixture app)
{
    /// <summary>Chuyên viên có kế hoạch hôm nay gồm "Tạp hóa Hòa" (xã X), và một điểm gần (21.001, 105.0) không trong kế hoạch.</summary>
    private async Task<(AppUser Rep, int Planned, int Near)> TodaySetup()
    {
        var rep = await app.NewRepAsync();
        var commune = await app.NewCommuneAsync();
        var planned = await app.NewOutletAtAsync(rep.Id, commune, 21.05, 105.05, "Tạp hóa Hòa");
        var near = await app.NewOutletAtAsync(rep.Id, null, 21.0001, 105.0, "Quán Gần Ngõ");
        await app.PlanAsync(rep.Id, Today, [commune], [planned]);
        return (rep, planned, near);
    }

    [Fact]
    public async Task F2_today_shows_two_big_buttons_planned_outlets_and_close_button()
    {
        var (rep, _, _) = await TodaySetup();
        using var _ = app.Clock.Freeze(Now);
        var c = await app.ClientAsync(rep.UserName!);
        var r = await c.GetAsync("/field");
        Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        var html = await r.Content.ReadAsStringAsync();
        foreach (var s in new[] { "Phiếu đơn", "Nhận hàng", "Tạp hóa Hòa", "Chốt ngày", "href=\"/field/phieu-don\"", "href=\"/field/hang/nhap-hang\"" })
            Assert.Contains(s, html);
        Assert.Matches("src=\"/js/geo[.a-z0-9]*\\.js\"", html);
        Assert.DoesNotContain("leaflet", html, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("chart.js", html, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task BR91_today_list_partial_orders_planned_first()
    {
        var (rep, _, _) = await TodaySetup();
        using var _ = app.Clock.Freeze(Now);
        var c = await app.ClientAsync(rep.UserName!);
        var html = await c.GetStringAsync("/field?handler=List&lat=21&lng=105");
        var (planned, near) = (html.IndexOf("Tạp hóa Hòa", StringComparison.Ordinal), html.IndexOf("Quán Gần Ngõ", StringComparison.Ordinal));
        Assert.True(planned >= 0 && near > planned, html);
        Assert.Contains("cách 10 m", html);
        Assert.DoesNotContain("<html", html);
    }

    [Fact]
    public async Task F2_closed_day_shows_closed_time()
    {
        var (rep, _, _) = await TodaySetup();
        await app.Db(async db =>
        {
            db.DayCloses.Add(new DayClose { RepId = rep.Id, BusinessDate = Today, ClosedAtUtc = Vn(16, 17, 30), Summary = "{}" });
            return await db.SaveChangesAsync();
        });
        using var _ = app.Clock.Freeze(Vn(16, 18));
        var html = await (await app.ClientAsync(rep.UserName!)).GetStringAsync("/field");
        Assert.Contains("Đã chốt lúc 17:30", html);
        Assert.DoesNotContain("href=\"/field/chot-ngay\"", html);
    }

    [Fact]
    public async Task F2_today_numbers_count_visits_sold_and_on_hand()
    {
        var (rep, planned, near) = await TodaySetup();
        var prodA = await app.NewProductAsync("Sản phẩm A");
        using (app.Clock.Freeze(Vn(16, 8))) await app.ReceiveAsync(rep, prodA.Id, 100);
        await app.InsertVisitAsync(rep.Id, planned, lines: [(prodA.Id, 12)], visitedAtUtc: Vn(16, 9));
        await app.InsertVisitAsync(rep.Id, near, visitedAtUtc: Vn(16, 9, 30));
        await app.InsertVisitAsync(rep.Id, near, lines: [(prodA.Id, 50)], visitedAtUtc: Vn(16, 9, 40), cancelled: true);
        using var _ = app.Clock.Freeze(Now);
        var html = await (await app.ClientAsync(rep.UserName!)).GetStringAsync("/field");
        Assert.Contains("data-stat=\"visited\">2<", html);
        Assert.Contains("data-stat=\"sold\">12<", html);
        Assert.Contains("data-stat=\"held\">88<", html);
        Assert.Contains("Đã bán", html);
    }

    [Fact]
    public async Task F3_form_prefills_outlet_and_orders_products()
    {
        var rep = await app.NewRepAsync();
        var p1 = await app.NewProductAsync("Sản phẩm A Một " + TestData.Unique());
        var p4 = await app.NewProductAsync("Bốn Sao " + TestData.Unique());
        var fresh = await app.NewProductAsync("Mới Ra " + TestData.Unique(), launchDate: Today.AddDays(-3));
        var outlet = await app.NewOutletAtAsync(rep.Id, phone: "0912334512");
        using (app.Clock.Freeze(Vn(10, 8))) await app.ReceiveAsync(rep, p1.Id, 50);
        await app.InsertVisitAsync(rep.Id, outlet, lines: [(p1.Id, 10)], visitedAtUtc: Vn(12, 9));
        using var _ = app.Clock.Freeze(Now);
        var r = await (await app.ClientAsync(rep.UserName!)).GetAsync($"/field/phieu-don/{outlet}");
        Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        var html = await r.Content.ReadAsStringAsync();
        foreach (var s in new[] { "Tạp hóa Hòa", "href=\"tel:0912334512\"", ">Bán<", ">Không bán<", "Như lần trước", "data-chips=\"5,10,20,50\"", "MỚI", "Lưu phiếu" })
            Assert.Contains(s, html);
        int At(Product p) => html.IndexOf($"data-name=\"{p.Name}\"", StringComparison.Ordinal);
        Assert.True(At(fresh) >= 0 && At(fresh) < At(p1) && At(p1) < At(p4));
        foreach (var js in new[] { "camera", "draft", "outbox", "visit-form" }) Assert.Matches($"src=\"/js/{js}[.a-z0-9]*\\.js\"", html);
        var capture = Assert.Single(Regex.Matches(html, "capture=\"[a-z]+\"[^>]*>"));
        Assert.Contains("hidden", capture.Value);
        Assert.DoesNotContain("FarFromOutlet", html);
        Assert.DoesNotContain("BR-", html);
        Assert.Contains("inputmode=\"numeric\"", html);
    }

    [Fact]
    public async Task BR50_form_of_other_reps_outlet_returns_404()
    {
        var a = await app.NewRepAsync();
        var b = await app.NewRepAsync();
        var outlet = await app.NewOutletAtAsync(a.Id);
        var r = await (await app.ClientAsync(b.UserName!)).GetAsync($"/field/phieu-don/{outlet}");
        Assert.Equal(HttpStatusCode.NotFound, r.StatusCode);
    }

    [Fact]
    public async Task F3_pick_page_search_without_diacritics()
    {
        var rep = await app.NewRepAsync();
        var outlet = await app.NewOutletAtAsync(rep.Id);
        var c = await app.ClientAsync(rep.UserName!);
        var html = await c.GetStringAsync("/field/phieu-don?q=tap+hoa");
        Assert.Contains("Tạp hóa Hòa", html);
        Assert.Contains($"href=\"/field/phieu-don/{outlet}\"", html);
        Assert.Contains("href=\"/field/phieu-don\"", await c.GetStringAsync("/field/toi"));
    }

    [Fact]
    public async Task BR212_form_shows_shop_stock_estimate()
    {
        var rep = await app.NewRepAsync();
        var prodA = await app.NewProductAsync("Sản phẩm A");
        var outlet = await app.NewOutletAtAsync(rep.Id, orderCycleDays: 14);
        await app.InsertVisitAsync(rep.Id, outlet, lines: [(prodA.Id, 50)], visitedAtUtc: Now.AddDays(-7));
        using var _ = app.Clock.Freeze(Now);
        var html = await (await app.ClientAsync(rep.UserName!)).GetStringAsync($"/field/phieu-don/{outlet}");
        Assert.Contains("Ước còn khoảng 25 bao", html);
    }

    [Fact]
    public async Task BR41_form_on_closed_day_says_closed_instead_of_form()
    {
        var rep = await app.NewRepAsync();
        var outlet = await app.NewOutletAtAsync(rep.Id);
        await app.CloseDayAsync(rep.Id, Today);
        using var _ = app.Clock.Freeze(Now);
        var html = await (await app.ClientAsync(rep.UserName!)).GetStringAsync($"/field/phieu-don/{outlet}");
        Assert.Contains("Ngày 16/12 đã chốt", html);
        Assert.DoesNotContain("data-visit-form", html);
    }
}
