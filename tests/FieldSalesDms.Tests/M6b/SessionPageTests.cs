using System.Globalization;
using System.Net;
using System.Text.RegularExpressions;
using FieldSalesDms.Tests.M4;
using FieldSalesDms.Tests.M6;
using FieldSalesDms.Tests.M7;
using FieldSalesDms.Web.Domain;
using FieldSalesDms.Web.Services;
using static FieldSalesDms.Tests.M6b.M6bKit;

namespace FieldSalesDms.Tests.M6b;

/// <summary>Màn Phiên tháng và trình chuẩn bị 4 bước (screens.md mục E, BR-172..174). Năm 2051, mỗi test tháng riêng.</summary>
[Collection(nameof(AppCollection))]
public class SessionPageTests(AppFixture app)
{
    private const int Y = 2051;
    private const string Rep = "0912000004";

    private static async Task<HttpResponseMessage> PostAsync(HttpClient c, string url, Dictionary<string, string> form, string tokenUrl)
    {
        form["__RequestVerificationToken"] = await TestHttp.TokenAsync(c, tokenUrl);
        return await c.PostAsync(url, new FormUrlEncodedContent(form));
    }

    private static async Task<string> HtmlAsync(HttpClient c, string url)
    {
        var r = await c.GetAsync(url);
        Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        return WebUtility.HtmlDecode(await r.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task Session_page_renders_current_session_for_three_office_roles()
    {
        using var _ = app.Clock.Freeze(Vn(Y, 3, 10));
        foreach (var phone in new[] { Admin, Supervisor, Analyst })
        {
            var html = await HtmlAsync(await app.ClientAsync(phone), "/admin/phien-thang");
            Assert.Contains("Phiên tháng 3/2051", html);
            Assert.Contains("Hàng theo chuyên viên trong phiên", html);
            Assert.Contains("Vừa nhận hàng", html);
        }
        M6Kit.AssertDenied(await (await app.ClientAsync(Rep)).GetAsync("/admin/phien-thang"));
        Assert.Equal(HttpStatusCode.OK, (await (await app.ClientAsync(Admin)).GetAsync($"/admin/phien-thang/{Y}/q1")).StatusCode);
    }

    [Fact]
    public async Task BR172_supervisor_and_analyst_cannot_post_publish_or_directive()
    {
        var id = await app.AddSessionAsync(Y, 5, SessionStatus.Preparing);
        using var _ = app.Clock.Freeze(Vn(Y, 4, 20));
        foreach (var phone in new[] { Supervisor, Analyst })
        {
            var c = await app.ClientAsync(phone);
            M6Kit.AssertDenied(await PostAsync(c, $"/admin/phien-thang/{Y}/5/chuan-bi?handler=Publish", [], "/admin/phien-thang"));
            M6Kit.AssertDenied(await PostAsync(c, $"/admin/phien-thang/{Y}/5/chuan-bi?handler=Directive",
                new() { ["text"] = "Giữ điểm", ["ownerRole"] = AppRoles.Supervisor, ["metric"] = "Manual" }, "/admin/phien-thang"));
            M6Kit.AssertDenied(await c.GetAsync($"/admin/phien-thang/{Y}/5/chuan-bi"));
        }
        var s = (await app.SessionAsync(Y, 5))!;
        Assert.Null(s.PublishedAtUtc);
        Assert.Empty(s.Directives);
    }

    [Fact]
    public async Task BR174_acceptance_new_receipt_appears_on_session_page_of_three_roles()
    {
        var rep = await app.NewRepAsync(app.BranchAId);
        var p = (await app.NewProductAsync()).Id;
        using var _ = app.Clock.Freeze(Vn(Y, 4, 8));
        var before = app.Clock.UtcNow.AddSeconds(-1).Ticks;
        await app.ReceiveAsync(rep, (p, 500));
        foreach (var phone in new[] { Admin, SupervisorA, Analyst })
        {
            var html = await HtmlAsync(await app.ClientAsync(phone), $"/admin/phien-thang/{Y}/4?handler=Receipts&after={before}");
            Assert.Contains(rep.FullName, html);
            Assert.Contains("500 bao", html);
        }
    }

    [Fact]
    public async Task BR172_prepare_wizard_steps_and_reference_label()
    {
        using var _ = app.Clock.Freeze(Vn(Y, 6, 20));
        var c = await app.ClientAsync(Admin);
        var r = await PostAsync(c, "/admin/phien-thang?handler=Prepare", [], "/admin/phien-thang");
        Assert.Equal(HttpStatusCode.Redirect, r.StatusCode);
        Assert.Equal($"/admin/phien-thang/{Y}/7/chuan-bi", r.Headers.Location!.OriginalString);
        for (var step = 1; step <= 4; step++)
        {
            var html = await HtmlAsync(c, $"/admin/phien-thang/{Y}/7/chuan-bi?buoc={step}");
            Assert.DoesNotContain("chỉ tiêu", html, StringComparison.OrdinalIgnoreCase);
            if (step == 3) Assert.Contains("Chỉ để tham khảo, không giao xuống", html);
            if (step == 1) Assert.Contains("Nhìn lại Phiên tháng 6/2051", html);
        }
        Assert.Equal(SessionStatus.Preparing, (await app.SessionAsync(Y, 7))!.Status);
    }

    [Fact]
    public async Task BR172_prepare_and_publish_end_to_end()
    {
        using (app.Clock.Freeze(Vn(Y, 8, 20)))
        {
            var c = await app.ClientAsync(Admin);
            await PostAsync(c, "/admin/phien-thang?handler=Prepare", [], "/admin/phien-thang");
            var url = $"/admin/phien-thang/{Y}/9/chuan-bi";
            Assert.Equal(HttpStatusCode.Redirect, (await PostAsync(c, url + "?handler=Directive",
                new() { ["text"] = "Nhận đủ hàng Tết", ["ownerRole"] = AppRoles.Admin, ["metric"] = "ReceivedQty", ["targetValue"] = "18000" }, url + "?buoc=2")).StatusCode);
            Assert.Equal(HttpStatusCode.Redirect, (await PostAsync(c, url + "?handler=Directive",
                new() { ["text"] = "Giữ điểm sắp mất", ["ownerRole"] = AppRoles.Supervisor, ["ownerBranchId"] = app.BranchAId.ToString(), ["metric"] = "Manual", ["targetValue"] = "35.5" }, url + "?buoc=2")).StatusCode);
            Assert.Equal(HttpStatusCode.Redirect, (await PostAsync(c, url + "?handler=Publish", [], url + "?buoc=4")).StatusCode);
        }
        var s = (await app.SessionAsync(Y, 9))!;
        Assert.NotNull(s.PublishedAtUtc);
        Assert.Equal(SessionStatus.Preparing, s.Status);
        Assert.Equal([18000m, 35.5m], s.Directives.OrderBy(d => d.Order).Select(d => d.TargetValue!.Value));
        using (app.Clock.Freeze(new DateTime(Y, 8, 31, 17, 0, 0, DateTimeKind.Utc))) await app.EnsureAsync();
        Assert.Equal(SessionStatus.Open, (await app.SessionAsync(Y, 9))!.Status);
    }

    [Fact]
    public async Task Session_year_view_sums_months()
    {
        var rep = await app.NewRepAsync();
        var o = await app.NewOutletAtAsync(rep.Id);
        var p = (await app.NewProductAsync()).Id;
        await app.InsertVisitAsync(rep.Id, o, lines: [(p, 120)], visitedAtUtc: Vn(Y, 1, 12));
        await app.InsertVisitAsync(rep.Id, o, lines: [(p, 80)], visitedAtUtc: Vn(Y, 2, 14));
        using var _ = app.Clock.Freeze(Vn(Y, 12, 20));
        var html = await HtmlAsync(await app.ClientAsync(Admin), $"/admin/phien-thang/{Y}");
        var total = await app.AsAsync<ReportService, SalesTotals>(Admin, (svc, s) => svc.TotalsAsync(s, new DateOnly(Y, 1, 1), new DateOnly(Y, 12, 31)));
        var shown = Regex.Match(html, "data-total>([0-9.]+)<").Groups[1].Value;
        Assert.Equal(total.Quantity.ToString("N0", CultureInfo.GetCultureInfo("vi-VN")), shown);
        Assert.True(total.Quantity >= 200);
    }

    [Fact]
    public async Task Session_week_view_daily_rows()
    {
        var rep = await app.NewRepAsync();
        var o = await app.NewOutletAtAsync(rep.Id);
        var p = (await app.NewProductAsync()).Id;
        var monday = new DateOnly(Y, 10, 9); // Thứ Hai
        Assert.Equal(DayOfWeek.Monday, monday.DayOfWeek);
        var week = ISOWeek.GetWeekOfYear(monday.ToDateTime(TimeOnly.MinValue));
        await app.InsertVisitAsync(rep.Id, o, lines: [(p, 10)], visitedAtUtc: Vn(Y, 10, 10, 9));
        await app.InsertVisitAsync(rep.Id, o, lines: [(p, 15)], visitedAtUtc: Vn(Y, 10, 10, 15));
        await app.InsertVisitAsync(rep.Id, o, visitedAtUtc: Vn(Y, 10, 12));
        using var _ = app.Clock.Freeze(Vn(Y, 10, 20));
        var html = await HtmlAsync(await app.ClientAsync(Admin), $"/admin/phien-thang/{Y}/10/tuan/{week}");
        Assert.Equal(6, Regex.Matches(html, "data-day=").Count); // T2–T7
        var tue = Regex.Match(html, "data-day=\"2051-10-10\">([\\s\\S]*?)</tr>").Groups[1].Value;
        Assert.Contains("T3 10/10", tue);
        var cells = Regex.Matches(tue, "<td class=\"num\">([^<]*)</td>").Select(m => m.Groups[1].Value).ToList();
        Assert.True(int.Parse(cells[0]) >= 2);
        Assert.True(int.Parse(cells[1].Replace(".", "")) >= 25);
    }

    [Fact]
    public async Task BR173_opening_shows_provisional_label()
    {
        var rep = await app.NewRepAsync();
        await app.InsertReceiptAsync(rep, new DateOnly(Y, 10, 25), (await app.NewProductAsync()).Id, qty: 40);
        using var _ = app.Clock.Freeze(Vn(Y, 11, 10));
        var html = await HtmlAsync(await app.ClientAsync(Admin), $"/admin/phien-thang/{Y}/11?q={Uri.EscapeDataString(rep.FullName!)}");
        var row = Regex.Match(html, $"<td>{Regex.Escape(rep.FullName)}</td>[\\s\\S]*?</tr>").Value;
        Assert.Contains("tạm", row);
        Assert.Contains("Chưa xem", row);
    }
}
