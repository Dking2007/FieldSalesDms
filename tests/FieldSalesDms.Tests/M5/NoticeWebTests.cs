using System.Net;
using FieldSalesDms.Tests.M4;
using FieldSalesDms.Web.Domain;
using Microsoft.EntityFrameworkCore;
using static FieldSalesDms.Tests.M4.M4Data;

namespace FieldSalesDms.Tests.M5;

/// <summary>Thông báo qua trang web: F10, màn chặn "Đã hiểu" (BR-81).</summary>
[Collection(nameof(AppCollection))]
public class NoticeWebTests(AppFixture app)
{
    private const string Required = "/field/thong-bao/bat-buoc";

    private async Task<(int A, AppUser RepA, AppUser RepB)> Setup()
    {
        var a = await app.NewBranchAsync();
        return (a, await app.NewRepAsync(a), await app.NewRepAsync(await app.NewBranchAsync()));
    }

    private static async Task<HttpResponseMessage> Ack(HttpClient c, int id) =>
        await c.PostAsync(Required, new FormUrlEncodedContent(new Dictionary<string, string> { ["id"] = id.ToString(), ["__RequestVerificationToken"] = await TestHttp.TokenAsync(c, Required) }));

    [Fact]
    public async Task BR81_required_notice_to_branch_A_blocks_rep_A_not_rep_B()
    {
        var (a, repA, repB) = await Setup();
        var title = "Ưu tiên chào Sản phẩm B " + TestData.Unique();
        var id = await app.NewAnnouncementAsync(title, branchIds: [a], requireAck: true);
        var ca = await app.ClientAsync(repA.UserName!);
        var r = await ca.GetAsync("/field");
        Assert.Equal(HttpStatusCode.Redirect, r.StatusCode);
        Assert.Equal(Required, r.Headers.Location!.OriginalString);
        var page = await ca.GetStringAsync(Required);
        Assert.Contains(title, page);
        Assert.Contains("Đã hiểu", page);

        var cb = await app.ClientAsync(repB.UserName!);
        Assert.Equal(HttpStatusCode.OK, (await cb.GetAsync("/field")).StatusCode);

        var post = await Ack(ca, id);
        Assert.Equal(HttpStatusCode.Redirect, post.StatusCode);
        Assert.Equal("/field", post.Headers.Location!.OriginalString);
        Assert.Equal(HttpStatusCode.OK, (await ca.GetAsync("/field")).StatusCode);
        Assert.NotNull((await app.Db(db => db.AnnouncementReads.SingleAsync(x => x.AnnouncementId == id && x.UserId == repA.Id))).AcknowledgedAtUtc);
    }

    [Fact]
    public async Task BR81_post_and_htmx_requests_are_not_redirected()
    {
        var (a, repA, _) = await Setup();
        await app.NewAnnouncementAsync("Chờ xác nhận " + TestData.Unique(), branchIds: [a], requireAck: true);
        var c = await app.ClientAsync(repA.UserName!);
        Assert.Equal(HttpStatusCode.OK, (await c.GetAsync(Required)).StatusCode);
        var hx = new HttpRequestMessage(HttpMethod.Get, "/field?handler=List");
        hx.Headers.Add("HX-Request", "true");
        Assert.NotEqual(HttpStatusCode.Redirect, (await c.SendAsync(hx)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await c.GetAsync("/field/vi-tri")).StatusCode);
    }

    [Fact]
    public async Task BR81_expired_notice_no_longer_blocks()
    {
        var (a, repA, _) = await Setup();
        await app.NewAnnouncementAsync("Đã hết hạn " + TestData.Unique(), branchIds: [a], requireAck: true, publishedAtUtc: DateTime.UtcNow.AddDays(-5), expiresAtUtc: DateTime.UtcNow.AddMinutes(-1));
        var c = await app.ClientAsync(repA.UserName!);
        Assert.Equal(HttpStatusCode.OK, (await c.GetAsync("/field")).StatusCode);
        var r = await c.GetAsync(Required);
        Assert.Equal("/field", r.Headers.Location!.OriginalString); // không còn gì để xác nhận thì về Hôm nay
    }

    [Fact]
    public async Task BR81_two_required_notices_are_acknowledged_oldest_first()
    {
        var (a, repA, _) = await Setup();
        var first = await app.NewAnnouncementAsync("Thứ nhất " + TestData.Unique(), branchIds: [a], requireAck: true, publishedAtUtc: DateTime.UtcNow.AddDays(-2));
        var second = await app.NewAnnouncementAsync("Thứ hai " + TestData.Unique(), branchIds: [a], requireAck: true, publishedAtUtc: DateTime.UtcNow.AddDays(-1));
        var c = await app.ClientAsync(repA.UserName!);
        Assert.Contains("Còn 1 thông báo nữa", await c.GetStringAsync(Required));
        var r = await Ack(c, first);
        Assert.Equal(Required, r.Headers.Location!.OriginalString);
        Assert.Equal("/field", (await Ack(c, second)).Headers.Location!.OriginalString);
    }

    [Fact]
    public async Task F10_lists_notice_bold_until_opened_and_today_shows_strip()
    {
        var (a, repA, _) = await Setup();
        var title = "Lịch nghỉ Tết " + TestData.Unique();
        var id = await app.NewAnnouncementAsync(title, branchIds: [a], body: "Nghỉ từ 28 tháng Chạp.");
        var c = await app.ClientAsync(repA.UserName!);
        Assert.Contains("Thông báo mới (", await c.GetStringAsync("/field"));
        var list = await c.GetStringAsync("/field/thong-bao");
        Assert.Contains($"href=\"/field/thong-bao/{id}\" class=\"unread\"", list);
        Assert.Contains(title, list);
        Assert.Contains("Tin công ty", list);
        var detail = await c.GetStringAsync($"/field/thong-bao/{id}");
        Assert.Contains("Nghỉ từ 28 tháng Chạp.", detail);
        Assert.DoesNotContain("f-ack", detail); // không bắt buộc thì không có nút Đã hiểu
        Assert.Contains($"href=\"/field/thong-bao/{id}\" class=\"\"", await c.GetStringAsync("/field/thong-bao"));
    }

    [Fact]
    public async Task F10_detail_of_other_branch_notice_is_404_and_office_is_refused()
    {
        var (a, _, repB) = await Setup();
        var id = await app.NewAnnouncementAsync("Riêng A " + TestData.Unique(), branchIds: [a]);
        var c = await app.ClientAsync(repB.UserName!);
        Assert.Equal(HttpStatusCode.NotFound, (await c.GetAsync($"/field/thong-bao/{id}")).StatusCode);
        var office = await app.ClientAsync("0912000002");
        var r = await office.GetAsync("/field/thong-bao");
        Assert.Equal(HttpStatusCode.Redirect, r.StatusCode);
        Assert.StartsWith("/account/access-denied", r.Headers.Location!.PathAndQuery);
    }
}
