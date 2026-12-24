using System.Net;
using FieldSalesDms.Tests.M4;
using FieldSalesDms.Web.Domain;
using FieldSalesDms.Web.Services;
using Microsoft.EntityFrameworkCore;
using static FieldSalesDms.Tests.M4.M4Data;

namespace FieldSalesDms.Tests.M5;

/// <summary>A17 Thông báo phía văn phòng: soạn, đăng, gỡ, theo dõi (BR-80, BR-82), quyền theo việc (BR-213).</summary>
[Collection(nameof(AppCollection))]
public class NoticeOfficeTests(AppFixture app)
{
    private static AnnouncementInput Input(string title, int[] branches, bool must = false, DateOnly? expires = null, int? id = null, string body = "Nội dung.") =>
        new(id, title, body, AnnouncementType.CompanyNews, null, branches, must, expires ?? Today.AddDays(7));

    private Task<T> As<T>(Guid user, Func<AnnouncementService, UserScope, Task<T>> act) => app.AsUser(user, act);

    [Fact]
    public async Task BR51_supervisor_can_target_any_branch_of_department()
    {
        var a = await app.NewBranchAsync();
        var b = await app.NewBranchAsync();
        var sup = await app.NewSupervisorAsync(a);
        var r = await As(sup.Id, (svc, s) => svc.SaveDraftAsync(s, Input("Gửi phân hiệu khác " + TestData.Unique(), [b])));
        Assert.True(r.Ok, r.Error);
        Assert.Equal([b], await app.Db(db => db.AnnouncementBranches.Where(x => x.AnnouncementId == r.Value).Select(x => x.BranchId).ToListAsync()));
    }

    [Fact]
    public async Task BR51_compose_preselects_supervisor_assigned_branch()
    {
        var a = await app.NewBranchAsync();
        var b = await app.NewBranchAsync();
        var sup = await app.NewSupervisorAsync(a);
        var page = await (await app.ClientAsync(sup.UserName!)).GetStringAsync("/admin/san-pham/thong-bao/soan");
        Assert.Matches($"value=\"{a}\" checked", page);
        Assert.DoesNotMatch($"value=\"{b}\" checked", page);
        Assert.Contains("Không chọn phân hiệu nào là gửi toàn phòng.", page);
    }

    [Fact]
    public async Task BR80_supervisor_without_branches_can_send_to_whole_department()
    {
        var all = await app.UserIdAsync("0912000002");
        var r = await As(all, (svc, s) => svc.SaveDraftAsync(s, Input("Nháp toàn phòng " + TestData.Unique(), [])));
        Assert.True(r.Ok, r.Error);
        Assert.False(await app.Db(db => db.AnnouncementBranches.AnyAsync(x => x.AnnouncementId == r.Value)));
    }

    [Fact]
    public async Task BR80_publish_requires_title_body_and_future_expiry()
    {
        var a = await app.NewBranchAsync();
        var sup = await app.NewSupervisorAsync(a);
        using var _ = app.Clock.Freeze(Now);
        var id = (await As(sup.Id, (svc, s) => svc.SaveDraftAsync(s, new AnnouncementInput(null, "", "", AnnouncementType.Urgent, null, [a], true, Today.AddDays(-1))))).Value;
        var r = await As(sup.Id, (svc, s) => svc.PublishAsync(s, id));
        Assert.False(r.Ok);
        Assert.Equal(["Body", "ExpiresOn", "Title"], r.Errors.Keys.Order());
        Assert.Equal(AnnouncementStatus.Draft, await app.Db(db => db.Announcements.Where(x => x.Id == id).Select(x => x.Status).SingleAsync()));

        await As(sup.Id, (svc, s) => svc.SaveDraftAsync(s, Input("Khẩn " + TestData.Unique(), [a], must: true, expires: Today, id: id)));
        Assert.True((await As(sup.Id, (svc, s) => svc.PublishAsync(s, id))).Ok);
        var saved = await app.Db(db => db.Announcements.SingleAsync(x => x.Id == id));
        Assert.Equal((AnnouncementStatus.Published, Now), (saved.Status, saved.PublishedAtUtc));
        Assert.Equal(Vn(17, 0), saved.ExpiresAtUtc); // hiện đến hết ngày 16/12 giờ Việt Nam
    }

    [Fact]
    public async Task BR80_published_notice_cannot_be_edited_only_withdrawn()
    {
        var a = await app.NewBranchAsync();
        var sup = await app.NewSupervisorAsync(a);
        var id = await app.NewAnnouncementAsync("Đã đăng " + TestData.Unique(), branchIds: [a]);
        var r = await As(sup.Id, (svc, s) => svc.SaveDraftAsync(s, Input("Sửa sau khi đăng", [a], id: id)));
        Assert.False(r.Ok);
    }

    [Fact]
    public async Task BR82_tracking_lists_only_target_reps_with_times()
    {
        var a = await app.NewBranchAsync();
        var b = await app.NewBranchAsync();
        AppUser r1 = await app.NewRepAsync(a), r2 = await app.NewRepAsync(a), r3 = await app.NewRepAsync(a), other = await app.NewRepAsync(b);
        await app.NewRepAsync(a, AccountStatus.Locked); // tài khoản khóa không tính
        var id = await app.NewAnnouncementAsync("Theo dõi " + TestData.Unique(), branchIds: [a], requireAck: true);
        await As(r1.Id, (svc, s) => svc.AcknowledgeAsync(s, id));
        await As(r2.Id, async (svc, s) => { await svc.MarkViewedAsync(s, id); return 0; });

        var sup = await app.NewSupervisorAsync(a);
        var t = (await As(sup.Id, (svc, s) => svc.GetTrackingAsync(s, id)))!;
        Assert.Equal((3, 2, 1), (t.Targets, t.Viewed, t.Acknowledged));
        Assert.DoesNotContain(t.Rows, x => x.RepId == other.Id);
        Assert.Equal(r3.Id, t.Rows[0].RepId); // chưa đọc lên đầu
        Assert.NotNull(t.Rows.Single(x => x.RepId == r1.Id).AcknowledgedAtUtc);
        Assert.Equal(r3.PhoneNumber, t.Rows[0].Phone);

        var row = Assert.Single(await As(sup.Id, (svc, s) => svc.ListForOfficeAsync(s)), x => x.Id == id);
        Assert.Equal((3, 1), (row.Targets, row.Done));
    }

    [Fact]
    public async Task BR82_withdraw_stops_blocking_immediately()
    {
        var a = await app.NewBranchAsync();
        var rep = await app.NewRepAsync(a);
        var sup = await app.NewSupervisorAsync(a);
        var id = await app.NewAnnouncementAsync("Gỡ " + TestData.Unique(), branchIds: [a], requireAck: true);
        Assert.True(await As(rep.Id, (svc, s) => svc.HasPendingAckAsync(s)));
        Assert.Null(await As(sup.Id, (svc, s) => svc.WithdrawAsync(s, id)));
        Assert.False(await As(rep.Id, (svc, s) => svc.HasPendingAckAsync(s)));
    }

    [Fact]
    public async Task BR51_supervisor_of_other_branch_sees_and_withdraws_department_notice()
    {
        var a = await app.NewBranchAsync();
        var supB = await app.NewSupervisorAsync(await app.NewBranchAsync());
        var id = await app.NewAnnouncementAsync("Của A " + TestData.Unique(), branchIds: [a]);
        Assert.NotNull(await As(supB.Id, (svc, s) => svc.GetTrackingAsync(s, id)));
        Assert.Null(await As(supB.Id, (svc, s) => svc.WithdrawAsync(s, id)));
    }

    // ---- Trang web ----

    [Fact]
    public async Task A17_rep_cannot_open_office_notice_pages()
    {
        var c = await app.ClientAsync("0912000007");
        foreach (var url in new[] { "/admin/san-pham/thong-bao", "/admin/san-pham/thong-bao/soan" })
        {
            var r = await c.GetAsync(url);
            Assert.Equal(HttpStatusCode.Redirect, r.StatusCode);
            Assert.StartsWith("/account/access-denied", r.Headers.Location!.PathAndQuery);
        }
    }

    [Fact]
    public async Task A17_analyst_sees_list_without_compose_button()
    {
        var c = await app.ClientAsync("0912000003");
        var r = await c.GetAsync("/admin/san-pham/thong-bao");
        Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        var html = await r.Content.ReadAsStringAsync();
        Assert.Contains("Thông báo", html);
        Assert.DoesNotContain("/admin/san-pham/thong-bao/soan", html);
        var compose = await c.GetAsync("/admin/san-pham/thong-bao/soan");
        Assert.StartsWith("/account/access-denied", compose.Headers.Location!.PathAndQuery);
    }

    [Fact]
    public async Task A17_analyst_granted_send_permission_can_compose()
    {
        var analyst = await app.NewUserAsync(AppRoles.Analyst);
        var admin = await app.UserIdAsync("0912000001");
        await app.Db(db =>
        {
            db.UserPermissions.Add(new UserPermission { UserId = analyst.Id, Permission = Perm.AnnouncementsSend, Granted = true, Reason = "Làm thay Giám sát", CreatedById = admin });
            return db.SaveChangesAsync();
        });
        var c = await app.ClientAsync(analyst.UserName!);
        var resp = await c.GetAsync("/admin/san-pham/thong-bao/soan");
        var body = await resp.Content.ReadAsStringAsync(); Assert.True(resp.StatusCode == HttpStatusCode.OK, body[..Math.Min(3000, body.Length)]);
    }

    [Fact]
    public async Task A17_supervisor_publishes_and_rep_is_blocked()
    {
        var a = await app.NewBranchAsync();
        var sup = await app.NewSupervisorAsync(a);
        var rep = await app.NewRepAsync(a);
        var c = await app.ClientAsync(sup.UserName!);
        var page = await c.GetStringAsync("/admin/san-pham/thong-bao/soan");
        Assert.Contains("Chuyên viên sẽ thấy", page);
        var title = "Ưu tiên chào Sản phẩm B " + TestData.Unique();
        var r = await c.PostAsync("/admin/san-pham/thong-bao/soan?handler=Publish", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["Input.Type"] = "NewProduct", ["Input.BranchIds"] = a.ToString(), ["Input.Title"] = title, ["Input.Body"] = "Giá bán 12.000đ một bao.", ["Input.RequireAck"] = "true",
            ["Input.ExpiresOn"] = app.Clock.UtcNow.AddHours(7).AddDays(3).ToString("yyyy-MM-dd"),
            ["__RequestVerificationToken"] = await TestHttp.TokenAsync(c, "/admin/san-pham/thong-bao/soan"),
        }));
        Assert.Equal(HttpStatusCode.Redirect, r.StatusCode);
        var id = await app.Db(db => db.Announcements.Where(x => x.Title == title).Select(x => x.Id).SingleAsync());
        Assert.Equal($"/admin/san-pham/thong-bao/{id}", r.Headers.Location!.OriginalString);
        Assert.Equal([a], await app.Db(db => db.AnnouncementBranches.Where(x => x.AnnouncementId == id).Select(x => x.BranchId).ToListAsync()));
        var track = await c.GetStringAsync($"/admin/san-pham/thong-bao/{id}");
        Assert.Contains("0 / 1", track);
        Assert.Contains(rep.PhoneNumber!, track);
        // Thẻ ở danh sách có hàng ô chữ viết tắt người nhận, xám khi chưa xác nhận (từ bảng đã xem, không có số mới)
        var list = WebUtility.HtmlDecode(await c.GetStringAsync("/admin/san-pham/thong-bao"));
        Assert.Contains($"{rep.FullName}: chưa xác nhận", list);

        var rc = await app.ClientAsync(rep.UserName!);
        var blocked = await rc.GetAsync("/field");
        Assert.Equal("/field/thong-bao/bat-buoc", blocked.Headers.Location!.OriginalString);
        Assert.Contains("Gỡ thông báo", track);
    }

    [Fact]
    public async Task A17_supervisor_menu_points_to_products_and_notices()
    {
        var c = await app.ClientAsync("0912000006");
        var html = await c.GetStringAsync("/admin/san-pham/thong-bao");
        Assert.Contains("href=\"/admin/san-pham\"", html);
        Assert.Contains("href=\"/admin/san-pham/thong-bao\" aria-current=\"page\"", html);
        Assert.DoesNotContain("BR-", html);
    }
}
