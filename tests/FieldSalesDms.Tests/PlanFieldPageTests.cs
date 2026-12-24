using System.Net;
using FieldSalesDms.Web.Domain;
using FieldSalesDms.Web.Services;
using static FieldSalesDms.Tests.PlanKit;

namespace FieldSalesDms.Tests;

[Collection(nameof(AppCollection))]
public class PlanFieldPageTests(AppFixture app)
{
    private const string Week = "/field/ke-hoach?tuan=2026-12-21";

    [Fact]
    public async Task Me_menu_link_points_to_real_page()
    {
        var rep = await app.NewRepAsync();
        var c = await app.ClientAsync(rep.UserName!);
        Assert.Contains("href=\"/field/toi\"", await c.GetStringAsync("/field"));
        var me = await c.GetStringAsync("/field/toi");
        Assert.Contains("href=\"/field/ke-hoach\"", me);
        Assert.Contains("Chưa lập", me);
    }

    [Fact]
    public async Task BR10_F7_shows_six_days_monday_to_saturday()
    {
        var rep = await app.NewRepAsync();
        var c = await app.ClientAsync(rep.UserName!);
        using var _ = app.Clock.Freeze(Vn(12, 20));
        var html = await c.GetStringAsync(Week);
        foreach (var d in WeekMath.WorkDays(W52)) Assert.Contains(WeekMath.DayLabel(d), html);
        Assert.DoesNotContain("27/12", html);
        Assert.Contains("Kế hoạch tuần 52", html);
        Assert.Contains("Chép tuần trước", html);
        Assert.Contains("Trình kế hoạch", html);
        Assert.Contains("Chưa lập", html);
        Assert.DoesNotContain("Duyệt", html);
        // Mặc định Chủ nhật mở tuần sau
        Assert.Contains("21–26/12", await c.GetStringAsync("/field/ke-hoach"));
    }

    [Fact]
    public async Task BR11_F7_submit_with_empty_day_shows_vietnamese_error()
    {
        var rep = await app.NewRepAsync();
        var commune = await app.NewCommuneAsync();
        var c = await app.ClientAsync(rep.UserName!);
        using var _ = app.Clock.Freeze(Vn(12, 20));
        foreach (var d in WeekMath.WorkDays(W52).Where(d => d != D(24))) await app.SetDayOk(rep, d, PlanDayType.Field, commune);
        var r = await TestHttp.PostFormAsync(c, "/field/ke-hoach?handler=Submit&tuan=2026-12-21", [], "/field/ke-hoach");
        Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        Assert.Contains("Thứ Năm 24/12 chưa chọn xã/phường", await r.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task F7_copy_last_week_then_submit_over_http()
    {
        var rep = await app.NewRepAsync();
        var commune = await app.NewCommuneAsync();
        using (app.Clock.Freeze(Vn(12, 13)))
            await app.FillWeek(rep, D(14), commune);
        var c = await app.ClientAsync(rep.UserName!);
        using var _ = app.Clock.Freeze(Vn(12, 20, 20, 30));
        var copy = await TestHttp.PostFormAsync(c, "/field/ke-hoach?handler=Copy&tuan=2026-12-21", [], "/field/ke-hoach");
        Assert.Equal(HttpStatusCode.SeeOther, copy.StatusCode);
        var submit = await TestHttp.PostFormAsync(c, "/field/ke-hoach?handler=Submit&tuan=2026-12-21", [], "/field/ke-hoach");
        Assert.Equal(HttpStatusCode.SeeOther, submit.StatusCode);
        var html = await c.GetStringAsync(submit.Headers.Location!.ToString());
        Assert.Contains("Đã trình lúc Chủ nhật 20:30", html);
        Assert.DoesNotContain(">Trình kế hoạch<", html);
        Assert.DoesNotContain(">Chép tuần trước<", html);
    }

    [Fact]
    public async Task BR12_F7_day_page_lists_commune_and_suggestions()
    {
        var (rep, other) = (await app.NewRepAsync(), await app.NewRepAsync());
        var tanLap = await app.NewCommuneAsync("Tân Lập");
        var mine = "Tạp hóa Của Tôi " + TestData.Unique();
        var theirs = "Tạp hóa Người Khác " + TestData.Unique();
        var o1 = await app.NewOutletAsync(mine, rep: rep.Id, communeId: tanLap);
        await app.NewOutletAsync(theirs, rep: other.Id, communeId: tanLap);
        var c = await app.ClientAsync(rep.UserName!);
        using var _ = app.Clock.Freeze(Vn(12, 20));

        var save = await TestHttp.PostFormAsync(c, "/field/ke-hoach/ngay?handler=Save&d=2026-12-21",
            new() { ["type"] = "Field", ["communeIds"] = tanLap.ToString() }, "/field/ke-hoach/ngay?d=2026-12-21");
        Assert.Equal(HttpStatusCode.SeeOther, save.StatusCode);
        var page = await c.GetStringAsync("/field/ke-hoach/ngay?d=2026-12-21");
        Assert.Contains(await app.CommuneName(tanLap), page);
        Assert.Contains(mine, page);
        Assert.Contains("Chưa ghé lần nào", page);
        Assert.DoesNotContain(theirs, page);

        var partial = await c.GetStringAsync($"/field/ke-hoach/ngay?handler=Suggestions&d=2026-12-21&xa={tanLap}");
        Assert.Contains(mine, partial);
        Assert.DoesNotContain(theirs, partial);

        var toggle = await TestHttp.PostFormAsync(c, "/field/ke-hoach/ngay?handler=ToggleOutlet&d=2026-12-21",
            new() { ["outletId"] = o1.ToString(), ["xa"] = tanLap.ToString() }, "/field/ke-hoach/ngay?d=2026-12-21");
        Assert.Contains("Đã chọn", await toggle.Content.ReadAsStringAsync());
        Assert.Equal([o1], (await app.LoadPlan(rep.Id, W52)).Days.Single(d => d.Date == D(21)).Outlets.Select(o => o.OutletId));
        Assert.Contains("1 điểm bán", await c.GetStringAsync(Week));
    }

    [Fact]
    public async Task BR12_F7_commune_search_ignores_diacritics()
    {
        var rep = await app.NewRepAsync();
        var tanLap = await app.NewCommuneAsync("Tân Lập");
        var name = await app.CommuneName(tanLap);
        var c = await app.ClientAsync(rep.UserName!);
        using var _ = app.Clock.Freeze(Vn(12, 20));
        var q = Uri.EscapeDataString(TextSearch.Fold(name));
        var html = await c.GetStringAsync($"/field/ke-hoach/ngay?handler=Communes&d=2026-12-22&q={q}");
        Assert.Contains(name, html);
        Assert.Contains("name=\"communeIds\"", html);
    }

    [Fact]
    public async Task BR14_F7_past_day_link_is_not_editable()
    {
        var rep = await app.NewRepAsync();
        var commune = await app.NewCommuneAsync();
        using (app.Clock.Freeze(Vn(12, 20)))
            await app.FillWeek(rep, W52, commune);
        var c = await app.ClientAsync(rep.UserName!);
        using var _ = app.Clock.Freeze(Vn(12, 23));
        var html = await c.GetStringAsync(Week);
        Assert.DoesNotContain("href=\"/field/ke-hoach/ngay?d=2026-12-23\"", html);
        Assert.DoesNotContain("href=\"/field/ke-hoach/ngay?d=2026-12-22\"", html);
        Assert.Contains("href=\"/field/ke-hoach/ngay?d=2026-12-24\"", html);
        var r = await TestHttp.PostFormAsync(c, "/field/ke-hoach/ngay?handler=Save&d=2026-12-23",
            new() { ["type"] = "Off" }, "/field/ke-hoach/ngay?d=2026-12-24");
        Assert.Contains(PlanService.PastDay, await r.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task BR55_office_user_cannot_open_F7()
    {
        foreach (var phone in new[] { "0912000002", "0912000001", "0912000003" })
        {
            var c = await app.ClientAsync(phone);
            foreach (var url in new[] { "/field/ke-hoach", "/field/ke-hoach/ngay?d=2026-12-24", "/field/toi" })
            {
                var r = await c.GetAsync(url);
                Assert.Equal(HttpStatusCode.Redirect, r.StatusCode);
                Assert.StartsWith("/account/access-denied", r.Headers.Location!.PathAndQuery);
            }
        }
    }
}
