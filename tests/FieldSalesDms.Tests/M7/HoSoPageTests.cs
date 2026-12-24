using System.Net;
using FieldSalesDms.Tests.M4;
using FieldSalesDms.Web.Domain;
using FieldSalesDms.Web.Services;
using Microsoft.EntityFrameworkCore;
using static FieldSalesDms.Tests.M7.M7Kit;

namespace FieldSalesDms.Tests.M7;

/// <summary>Màn Hồ sơ cần xử lý (A20, A21, A15). Hôm nay 15/06/2031, mỗi test một phân hiệu mới để chỉ thấy dữ liệu của mình.</summary>
[Collection(nameof(AppCollection))]
public class HoSoPageTests(AppFixture app)
{
    private static readonly DateTime Now = Vn(2031, 6, 15, 9);
    private const string Url = "/admin/ho-so";

    private async Task<(AppUser Rep, int Branch, int[] Visits)> ScenarioAsync(int visits = 2)
    {
        var branch = await app.NewBranchAsync();
        var rep = await app.NewRepAsync(branch);
        var outlet = await app.NewOutletAtAsync(rep.Id);
        var p = (await app.NewProductAsync()).Id;
        var ids = new List<int>();
        for (var i = 0; i < visits; i++) ids.Add(await app.InsertVisitAsync(rep.Id, outlet, lines: [(p, 10)], visitedAtUtc: Vn(2031, 6, 10 + i)));
        return (rep, branch, ids.ToArray());
    }

    private static async Task<HttpResponseMessage> PostPicksAsync(HttpClient c, string url, IEnumerable<string> picks, string tokenUrl)
    {
        var form = picks.Select(p => new KeyValuePair<string, string>("pick", p)).Append(new("han", "2031-06-18")).ToList();
        var req = new HttpRequestMessage(HttpMethod.Post, url) { Content = new FormUrlEncodedContent(form) };
        req.Headers.Add("RequestVerificationToken", await TestHttp.TokenAsync(c, tokenUrl));
        req.Headers.Add("HX-Request", "true");
        return await c.SendAsync(req);
    }

    [Fact]
    public async Task A20_analyst_home_redirects_to_missing_documents()
    {
        var (_, branch, _) = await ScenarioAsync(1);
        using var _ = app.Clock.Freeze(Now);
        var c = await app.ClientAsync(Analyst);
        var r = await c.GetAsync("/admin");
        Assert.Equal(HttpStatusCode.Redirect, r.StatusCode);
        Assert.Equal(Url, r.Headers.Location!.OriginalString);

        var html = WebUtility.HtmlDecode(await c.GetStringAsync($"{Url}?phanHieu={branch}"));
        Assert.Contains("Hồ sơ cần xử lý", html);
        Assert.Contains("Thiếu ảnh check-in", html);
        Assert.DoesNotContain("C1", html);
        Assert.Contains("Gửi yêu cầu cho người đã chọn", html);
    }

    [Fact]
    public async Task A20_bulk_request_creates_requests_and_marks_rows()
    {
        var (rep, branch, visits) = await ScenarioAsync();
        using var _ = app.Clock.Freeze(Now);
        var c = await app.ClientAsync(Analyst);
        var picks = visits.Select(v => new ComplianceItemRef(ComplianceIssue.MissingPhoto, rep.Id, "Visit", v.ToString()).Encode());
        var r = await PostPicksAsync(c, $"{Url}?handler=Request&tab=thieu&phanHieu={branch}", picks, $"{Url}?phanHieu={branch}");
        var html = WebUtility.HtmlDecode(await r.Content.ReadAsStringAsync());
        Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        Assert.Contains("Đã gửi 2 yêu cầu cho 1 người, hạn bổ sung 18/06.", html);
        Assert.Contains("Đã gửi yêu cầu", html);
        Assert.Equal(2, await app.Db(db => db.SupplementRequests.CountAsync(x => x.RepId == rep.Id && x.Status == SupplementStatus.Open)));

        // Tab Đã yêu cầu thấy cả hai
        var list = WebUtility.HtmlDecode(await c.GetStringAsync($"{Url}?tab=da-yeu-cau&phanHieu={branch}"));
        Assert.Contains("Phiếu đơn Tạp hóa Hòa · 10/06", list);
        Assert.Contains("Còn 3 ngày", list);
    }

    [Fact]
    public async Task A20_supervisor_sees_but_cannot_request()
    {
        var (rep, branch, visits) = await ScenarioAsync(1);
        using var _ = app.Clock.Freeze(Now);
        var c = await app.ClientAsync(Supervisor);
        var html = WebUtility.HtmlDecode(await c.GetStringAsync($"{Url}?phanHieu={branch}"));
        Assert.Contains("Thiếu ảnh check-in", html);
        Assert.DoesNotContain("name=\"pick\"", html);

        var r = await PostPicksAsync(c, $"{Url}?handler=Request", [new ComplianceItemRef(ComplianceIssue.MissingPhoto, rep.Id, "Visit", visits[0].ToString()).Encode()], Url);
        Assert.Equal(HttpStatusCode.Forbidden, r.StatusCode);
        Assert.False(await app.Db(db => db.SupplementRequests.AnyAsync(x => x.RepId == rep.Id)));

        // Chuyên viên không vào được
        var rc = await app.ClientAsync(rep.PhoneNumber!);
        Assert.NotEqual(HttpStatusCode.OK, (await rc.GetAsync(Url)).StatusCode);
    }

    [Fact]
    public async Task A21_overdue_tab_lists_overdue_in_red()
    {
        var (rep, branch, visits) = await ScenarioAsync(1);
        var analyst = await app.UserIdAsync(Analyst);
        using (app.Clock.Freeze(Vn(2031, 6, 10, 9)))
            await app.AsUser<ComplianceService, IReadOnlyList<SupplementRequest>>(analyst,
                (svc, s) => svc.CreateRequestsAsync(s, [new ComplianceItemRef(ComplianceIssue.MissingPhoto, rep.Id, "Visit", visits[0].ToString())], null, new DateOnly(2031, 6, 12)));
        using var _ = app.Clock.Freeze(Now);
        var c = await app.ClientAsync(Analyst);
        var html = WebUtility.HtmlDecode(await c.GetStringAsync($"{Url}?tab=qua-han&phanHieu={branch}"));
        Assert.Contains("badge-late", html);
        Assert.Contains("Quá hạn 3 ngày", html);
        Assert.Contains(rep.FullName, html);
    }

    [Fact]
    public async Task A21_close_and_return_from_detail()
    {
        var (rep, branch, visits) = await ScenarioAsync(1);
        var analyst = await app.UserIdAsync(Analyst);
        int id;
        using (app.Clock.Freeze(Now))
        {
            id = (await app.AsUser<ComplianceService, IReadOnlyList<SupplementRequest>>(analyst,
                (svc, s) => svc.CreateRequestsAsync(s, [new ComplianceItemRef(ComplianceIssue.MissingPhoto, rep.Id, "Visit", visits[0].ToString())]))).Single().Id;
            var photo = await app.VisitPhotoAsync(rep.Id);
            Assert.Null(await app.AsUser<ComplianceService, string?>(rep.Id, (svc, s) => svc.RespondAsync(s, id, new SupplementResponse(PhotoId: photo))));
        }
        using var _ = app.Clock.Freeze(Now);
        var c = await app.ClientAsync(Analyst);
        var detail = WebUtility.HtmlDecode(await c.GetStringAsync($"{Url}?tab=da-yeu-cau&loc=da-bo-sung&phanHieu={branch}&id={id}"));
        Assert.Contains("Chuyên viên đã bổ sung", detail);
        Assert.Contains("Đạt, đóng yêu cầu", detail);

        var bad = await TestHttp.PostFormAsync(c, $"{Url}?handler=Return&id={id}&tab=da-yeu-cau&loc=da-bo-sung", new() { ["lyDo"] = "" }, Url);
        Assert.Contains(ComplianceService.NeedReturnNote, WebUtility.HtmlDecode(await bad.Content.ReadAsStringAsync()));
        var ok = await TestHttp.PostFormAsync(c, $"{Url}?handler=Close&id={id}&tab=da-yeu-cau", new(), Url);
        Assert.Contains("Đã đóng yêu cầu.", WebUtility.HtmlDecode(await ok.Content.ReadAsStringAsync()));
        Assert.Equal(SupplementStatus.Closed, await app.Db(db => db.SupplementRequests.Where(x => x.Id == id).Select(x => x.Status).SingleAsync()));
    }

    [Fact]
    public async Task A15_branch_tab_shows_heat_table()
    {
        var (_, branch, _) = await ScenarioAsync(1);
        using var _ = app.Clock.Freeze(Now);
        var c = await app.ClientAsync(Analyst);
        var html = WebUtility.HtmlDecode(await c.GetStringAsync($"{Url}?tab=phan-hieu&phanHieu={branch}"));
        Assert.Contains("Sạch hồ sơ", html);
        Assert.Contains("0%", html);
        Assert.Contains("Thiếu ảnh check-in", html);
    }
}
