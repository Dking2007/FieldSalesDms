using System.Net;
using FieldSalesDms.Tests.M4;
using FieldSalesDms.Web.Domain;
using FieldSalesDms.Web.Services;
using Microsoft.EntityFrameworkCore;
using static FieldSalesDms.Tests.M7.M7Kit;

namespace FieldSalesDms.Tests.M7;

/// <summary>F13 Cần bổ sung trên điện thoại (BR-71). Hôm nay 15/07/2031.</summary>
[Collection(nameof(AppCollection))]
public class FieldSupplementTests(AppFixture app)
{
    private static readonly DateTime Now = Vn(2031, 7, 15, 9);

    private async Task<(AppUser Rep, int Outlet, int[] Visits)> RepAsync(int visits = 1)
    {
        var rep = await app.NewRepAsync();
        var outlet = await app.NewOutletAtAsync(rep.Id);
        var p = (await app.NewProductAsync()).Id;
        var ids = new List<int>();
        for (var i = 0; i < visits; i++) ids.Add(await app.InsertVisitAsync(rep.Id, outlet, lines: [(p, 10)], visitedAtUtc: Vn(2031, 7, 7 + i)));
        return (rep, outlet, ids.ToArray());
    }

    private async Task<SupplementRequest> RequestAsync(ComplianceIssue issue, AppUser rep, string type, string id)
    {
        using var _ = app.Clock.Freeze(Now);
        var analyst = await app.UserIdAsync(Analyst);
        return (await app.AsUser<ComplianceService, IReadOnlyList<SupplementRequest>>(analyst, (c, s) => c.CreateRequestsAsync(s, [new ComplianceItemRef(issue, rep.Id, type, id)]))).Single();
    }

    [Fact]
    public async Task F13_today_shows_badge_with_open_count()
    {
        var (rep, outlet, v) = await RepAsync(3);
        var a = await RequestAsync(ComplianceIssue.MissingPhoto, rep, "Visit", v[0].ToString());
        await RequestAsync(ComplianceIssue.MissingPhoto, rep, "Visit", v[1].ToString());
        var c3 = await RequestAsync(ComplianceIssue.LocationUnexplained, rep, "Visit", v[2].ToString());
        await RequestAsync(ComplianceIssue.OutletIncomplete, rep, "Outlet", outlet.ToString());
        await app.Db(db => db.SupplementRequests.Where(r => r.Id == a.Id).ExecuteUpdateAsync(x => x.SetProperty(r => r.Status, SupplementStatus.Returned).SetProperty(r => r.ReturnNote, "Ảnh mờ")));
        await app.Db(db => db.SupplementRequests.Where(r => r.Id == c3.Id).ExecuteUpdateAsync(x => x.SetProperty(r => r.Status, SupplementStatus.Responded)));

        using var _ = app.Clock.Freeze(Now);
        var c = await app.ClientAsync(rep.PhoneNumber!);
        var home = WebUtility.HtmlDecode(await c.GetStringAsync("/field"));
        Assert.Contains("Cần bổ sung (3)", home);
        var list = WebUtility.HtmlDecode(await c.GetStringAsync("/field/bo-sung"));
        Assert.Contains("Trả lại: Ảnh mờ", list);
        Assert.Contains("Bổ sung ngay", list);
        Assert.Contains("Hạn 18/07", list);
    }

    [Fact]
    public async Task F13_detail_shows_only_requested_input()
    {
        var (rep, _, v) = await RepAsync();
        var req = await RequestAsync(ComplianceIssue.LocationUnexplained, rep, "Visit", v[0].ToString());
        using var _ = app.Clock.Freeze(Now);
        var c = await app.ClientAsync(rep.PhoneNumber!);
        var html = WebUtility.HtmlDecode(await c.GetStringAsync($"/field/bo-sung/{req.Id}"));
        Assert.Contains("Giải trình", html);
        Assert.DoesNotContain("data-cam-open", html);
        Assert.DoesNotContain("data-sign", html);
    }

    [Fact]
    public async Task F13_rep_cannot_open_other_reps_request()
    {
        var (rep, _, v) = await RepAsync();
        var other = await app.NewRepAsync();
        var req = await RequestAsync(ComplianceIssue.MissingPhoto, rep, "Visit", v[0].ToString());
        using var _ = app.Clock.Freeze(Now);
        var c = await app.ClientAsync(other.PhoneNumber!);
        Assert.Equal(HttpStatusCode.NotFound, (await c.GetAsync($"/field/bo-sung/{req.Id}")).StatusCode);
    }

    [Fact]
    public async Task F13_respond_posts_and_sets_responded()
    {
        var (rep, _, v) = await RepAsync();
        var req = await RequestAsync(ComplianceIssue.LocationUnexplained, rep, "Visit", v[0].ToString());
        using var _ = app.Clock.Freeze(Now);
        var c = await app.ClientAsync(rep.PhoneNumber!);
        var url = $"/field/bo-sung/{req.Id}";

        var empty = await TestHttp.PostFormAsync(c, url, new() { ["Explanation"] = "" });
        Assert.Contains("Yêu cầu này cần ghi giải trình.", WebUtility.HtmlDecode(await empty.Content.ReadAsStringAsync()));

        var ok = await TestHttp.PostFormAsync(c, url, new() { ["Explanation"] = "Chủ hẹn gặp ở chợ" });
        Assert.Equal(HttpStatusCode.Redirect, ok.StatusCode);
        Assert.Equal("/field/bo-sung", ok.Headers.Location!.OriginalString);
        var saved = await app.Db(db => db.SupplementRequests.SingleAsync(r => r.Id == req.Id));
        Assert.Equal((SupplementStatus.Responded, "Chủ hẹn gặp ở chợ"), (saved.Status, saved.ResponseNote));
        Assert.Contains("Đã gửi phần bổ sung", WebUtility.HtmlDecode(await c.GetStringAsync("/field/bo-sung")));
    }

    [Fact]
    public async Task F13_outlet_info_goes_through_change_request()
    {
        var (rep, outlet, _) = await RepAsync(0);
        var req = await RequestAsync(ComplianceIssue.OutletIncomplete, rep, "Outlet", outlet.ToString());
        using var _ = app.Clock.Freeze(Now);
        var c = await app.ClientAsync(rep.PhoneNumber!);
        var url = $"/field/bo-sung/{req.Id}";
        var form = WebUtility.HtmlDecode(await c.GetStringAsync(url));
        Assert.Contains("Giám sát sẽ duyệt", form);
        var ok = await TestHttp.PostFormAsync(c, url, new() { ["Name"] = "Tạp hóa Hòa", ["Phone"] = "0912345670" });
        Assert.Equal(HttpStatusCode.Redirect, ok.StatusCode);
        Assert.True(await app.Db(db => db.OutletChangeRequests.AnyAsync(x => x.OutletId == outlet)));
    }
}
