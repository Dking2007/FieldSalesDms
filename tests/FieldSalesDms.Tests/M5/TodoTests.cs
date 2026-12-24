using System.Net;
using FieldSalesDms.Tests.M4;
using FieldSalesDms.Web.Domain;
using FieldSalesDms.Web.Services;
using Microsoft.EntityFrameworkCore;
using static FieldSalesDms.Tests.M4.M4Data;

namespace FieldSalesDms.Tests.M5;

/// <summary>Trang chủ Giám sát "Việc cần làm hôm nay" (Task 17).</summary>
[Collection(nameof(AppCollection))]
public class TodoTests(AppFixture app)
{
    /// <summary>
    /// Chuyển phân hiệu thử sang một tỉnh riêng không có xã nào: Giám sát phân hiệu mới thấy cả xã chưa vào khu vực của tỉnh mình,
    /// mà test khác (cùng CSDL) tạo nhiều xã Lạng Sơn như vậy, nên đếm chính xác chỉ được khi tách tỉnh.
    /// </summary>
    internal static Task IsolateAsync(AppFixture app, int branchId) => app.Db(async db =>
    {
        var u = TestData.Unique();
        var p = new Province { Code = "P" + u, Name = "Tỉnh thử " + u };
        db.Provinces.Add(p);
        await db.SaveChangesAsync();
        return await db.Branches.Where(b => b.Id == branchId).ExecuteUpdateAsync(x => x.SetProperty(b => b.ProvinceId, p.Id));
    });

    private async Task<(int Branch, int Commune, AppUser Rep, AppUser Sup)> Setup()
    {
        var b = await app.NewBranchAsync();
        await IsolateAsync(app, b);
        var rep = await app.NewRepAsync(b);
        var (_, commune) = await app.NewAreaAsync(b, rep.Id);
        return (b, commune, rep, await app.NewSupervisorAsync(b));
    }

    private async Task<IReadOnlyList<TodoGroup>> Todo(AppUser sup)
    {
        using var _ = app.Clock.Freeze(Now);
        return await app.AsUser<TodoService, IReadOnlyList<TodoGroup>>(sup.Id, (svc, _) => svc.ForSupervisorAsync());
    }

    private static TodoGroup? Of(IReadOnlyList<TodoGroup> g, TodoKind k) => g.SingleOrDefault(x => x.Kind == k);

    private async Task<int> Outlet(AppUser rep, int commune, string name, bool verified = true)
    {
        var (lat, lng) = VerificationTests.Spot();
        return await app.NewOutletAtAsync(rep.Id, commune, lat, lng, name, verified: verified);
    }

    private Task Request(int outletId, Guid repId, ChangeRequestKind kind, DateTime at) => app.Db(async db =>
    {
        db.OutletChangeRequests.Add(new OutletChangeRequest
        {
            OutletId = outletId, RequestedById = repId, RequestedAtUtc = at, Kind = kind, Status = ChangeRequestStatus.Pending,
            Changes = kind == ChangeRequestKind.Edit ? """{"OwnerName":{"Old":null,"New":"Chị Hoa"}}""" : "{}", Reason = kind == ChangeRequestKind.Close ? "Chủ chuyển nhà" : null,
        });
        return await db.SaveChangesAsync();
    });

    [Fact]
    public async Task Todo_counts_each_kind_within_supervisor_scope()
    {
        var (_, commune, rep, sup) = await Setup();
        var (_, communeB, repB, _) = await Setup();
        await Outlet(rep, commune, "Chưa xác minh 1", verified: false);
        await Outlet(rep, commune, "Chưa xác minh 2", verified: false);
        await Outlet(repB, communeB, "Bên kia chưa xác minh", verified: false);
        var edited = await Outlet(rep, commune, "Có đề xuất");
        await Request(edited, rep.Id, ChangeRequestKind.Edit, Now.AddHours(-2));
        await Request(await Outlet(repB, communeB, "Bên kia đề xuất"), repB.Id, ChangeRequestKind.Edit, Now.AddHours(-2));
        for (var i = 0; i < 3; i++) await PlanKit.EditOutlet(app, await Outlet(rep, commune, "Nguy cơ " + i), x => x.LifecycleStage = LifecycleStage.AtRisk);
        await PlanKit.EditOutlet(app, await Outlet(repB, communeB, "Bên kia nguy cơ"), x => x.LifecycleStage = LifecycleStage.Dormant);

        var g = await Todo(sup);
        Assert.Equal(2, Of(g, TodoKind.UnverifiedOutlets)!.Count);
        Assert.Equal(1, Of(g, TodoKind.PendingChangeRequests)!.Count);
        Assert.Equal(3, Of(g, TodoKind.AtRiskOutlets)!.Count);
        Assert.All(g, x => Assert.True(x.Count > 0 && x.Top.Count <= TodoService.TopCount));
        Assert.Null(Of(g, TodoKind.PendingClosures));
    }

    [Fact]
    public async Task Todo_at_risk_sorted_by_revenue_90d_desc()
    {
        var (_, commune, rep, sup) = await Setup();
        foreach (var (name, rev, stage) in new[] { ("Ít", 100_000m, LifecycleStage.AtRisk), ("Nhiều", 900_000m, LifecycleStage.Dormant), ("Vừa", 400_000m, LifecycleStage.AtRisk) })
            await PlanKit.EditOutlet(app, await Outlet(rep, commune, name), x => { x.LifecycleStage = stage; x.Revenue90d = rev; });
        await PlanKit.EditOutlet(app, await Outlet(rep, commune, "Đang mua"), x => { x.LifecycleStage = LifecycleStage.Active; x.Revenue90d = 5_000_000; });
        var top = Of(await Todo(sup), TodoKind.AtRiskOutlets)!.Top;
        Assert.Equal(["Nhiều", "Vừa", "Ít"], top.Select(t => t.Title));
        Assert.Contains("Ngủ đông", top[0].Detail);
    }

    [Fact]
    public async Task BR57_todo_overdue_change_requests_first()
    {
        var (_, commune, rep, sup) = await Setup();
        await Request(await Outlet(rep, commune, "Đề xuất mới"), rep.Id, ChangeRequestKind.Edit, Now.AddHours(-1));
        await Request(await Outlet(rep, commune, "Đề xuất cũ"), rep.Id, ChangeRequestKind.Edit, Now.AddDays(-5));
        var top = Of(await Todo(sup), TodoKind.PendingChangeRequests)!.Top;
        Assert.Equal(["Đề xuất cũ", "Đề xuất mới"], top.Select(t => t.Title));
        Assert.True(top[0].Overdue);
        Assert.False(top[1].Overdue);
    }

    [Fact]
    public async Task BR137_todo_lists_archive_suggestions()
    {
        var (_, commune, rep, sup) = await Setup();
        var o = await Outlet(rep, commune, "Tiềm năng lâu");
        await PlanKit.EditOutlet(app, o, x => { x.LifecycleStage = LifecycleStage.Prospect; x.ArchiveSuggestedOn = Today.AddDays(-2); });
        var archived = await Outlet(rep, commune, "Đã lưu trữ");
        await PlanKit.EditOutlet(app, archived, x => { x.LifecycleStage = LifecycleStage.Archived; x.ArchiveSuggestedOn = Today.AddDays(-2); });
        var g = Of(await Todo(sup), TodoKind.ArchiveSuggestions)!;
        var it = Assert.Single(g.Top);
        Assert.Equal((o, $"/admin/diem-ban/{o}"), (it.OutletId!.Value, it.Href));
    }

    [Fact]
    public async Task BR138_todo_lists_pending_closures()
    {
        var (_, commune, rep, sup) = await Setup();
        await Request(await Outlet(rep, commune, "Báo đóng mới"), rep.Id, ChangeRequestKind.Close, Now.AddHours(-3));
        await Request(await Outlet(rep, commune, "Báo đóng cũ"), rep.Id, ChangeRequestKind.Close, Now.AddDays(-4));
        var g = Of(await Todo(sup), TodoKind.PendingClosures)!;
        Assert.Equal(2, g.Count);
        Assert.Equal(["Báo đóng cũ", "Báo đóng mới"], g.Top.Select(t => t.Title));
        Assert.True(g.Top[0].Overdue);
        Assert.Equal("/admin/diem-ban/dong-cua", g.Href);
        Assert.Null(Of(await Todo(sup), TodoKind.PendingChangeRequests));
    }

    [Fact]
    public async Task BR181_area_without_primary_shows_in_todo()
    {
        var (b, _, _, sup) = await Setup();
        await app.NewAreaAsync(b); // không có người phụ trách chính
        var it = Assert.Single(Of(await Todo(sup), TodoKind.AreasWithoutPrimary)!.Top);
        Assert.StartsWith("KV ", it.Title);
    }

    [Fact]
    public async Task BR82_todo_lists_unread_required_notices_with_counts()
    {
        var (b, _, _, sup) = await Setup();
        await app.NewRepAsync(b);
        int id;
        using (app.Clock.Freeze(Now)) id = await app.NewAnnouncementAsync("Bắt buộc đọc " + TestData.Unique(), [b], requireAck: true);
        using (app.Clock.Freeze(Now)) await app.NewAnnouncementAsync("Không bắt buộc " + TestData.Unique(), [b]);
        var g = Of(await Todo(sup), TodoKind.UnreadRequiredNotices)!;
        var it = Assert.Single(g.Top, t => t.Href == $"/admin/san-pham/thong-bao/{id}");
        Assert.Equal("2/2 người chưa xác nhận", it.Detail);
        Assert.DoesNotContain(g.Top, t => t.Title.StartsWith("Không bắt buộc"));
    }

    [Fact]
    public async Task Todo_plans_not_submitted_only_after_deadline()
    {
        var (_, _, rep, sup) = await Setup();
        var thisWeek = new DateOnly(2026, 12, 14);
        await app.Db(async db =>
        {
            db.WeeklyPlans.Add(new WeeklyPlan { RepId = rep.Id, WeekStart = thisWeek, Status = PlanStatus.Submitted, SubmittedAtUtc = Now.AddDays(-3) });
            return await db.SaveChangesAsync();
        });
        async Task<int> CountAt(DateTime utc)
        {
            using var _ = app.Clock.Freeze(utc);
            var g = await app.AsUser<TodoService, IReadOnlyList<TodoGroup>>(sup.Id, (svc, _) => svc.ForSupervisorAsync());
            return Of(g, TodoKind.PlansNotSubmitted)?.Count ?? 0;
        }
        Assert.Equal(0, await CountAt(Vn(20, 23))); // Chủ nhật 20/12 23:00
        Assert.Equal(1, await CountAt(Vn(21, 0, 5))); // Thứ Hai 21/12 00:05
    }

    [Fact]
    public async Task BR51_todo_opens_on_assigned_branch_and_all_branches_shows_other_branch()
    {
        var (_, commune, rep, sup) = await Setup();
        var (_, communeB, repB, _) = await Setup();
        var mine = "Của mình " + TestData.Unique();
        var other = "Bên kia " + TestData.Unique();
        await Outlet(rep, commune, mine, verified: false);
        await Outlet(repB, communeB, other, verified: false);
        var c = await app.ClientAsync(sup.UserName!);
        var home = WebUtility.HtmlDecode(await c.GetStringAsync("/admin"));
        Assert.Contains(mine, home);
        Assert.DoesNotContain(other, home);
        Assert.Contains("Tất cả phân hiệu", home);
        int Unverified(IReadOnlyList<TodoGroup> g) => g.Single(x => x.Kind == TodoKind.UnverifiedOutlets).Count;
        var own = await app.AsUser<TodoService, IReadOnlyList<TodoGroup>>(sup.Id, (svc, _) => svc.ForSupervisorAsync());
        var all = await app.AsUser<TodoService, IReadOnlyList<TodoGroup>>(sup.Id, (svc, _) => svc.ForSupervisorAsync(null));
        Assert.Equal(1, Unverified(own));
        Assert.True(Unverified(all) > Unverified(own));
    }

    [Fact]
    public async Task Supervisor_home_shows_todo_and_admin_home_unchanged()
    {
        var (_, commune, rep, sup) = await Setup();
        var name = "Nhà chờ xác minh " + TestData.Unique();
        await Outlet(rep, commune, name, verified: false);
        var html = WebUtility.HtmlDecode(await (await app.ClientAsync(sup.UserName!)).GetStringAsync("/admin"));
        Assert.Contains("Việc cần làm hôm nay", html);
        Assert.Contains("Phân hiệu", html);
        Assert.Contains(name, html);
        Assert.Contains("Xác minh", html);
        Assert.DoesNotContain("Giao ghé", html);

        var admin = WebUtility.HtmlDecode(await (await app.ClientAsync("0912000001")).GetStringAsync("/admin"));
        Assert.Contains("Điều hành", admin);
        Assert.DoesNotContain("Việc cần làm hôm nay", admin);
        var analyst = WebUtility.HtmlDecode(await (await app.ClientAsync("0912000003")).GetStringAsync("/admin/ho-so"));
        Assert.DoesNotContain("Việc cần làm hôm nay", analyst);
    }
}
