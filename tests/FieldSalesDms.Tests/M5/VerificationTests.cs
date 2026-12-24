using System.Net;
using System.Text.Json;
using FieldSalesDms.Tests.M4;
using FieldSalesDms.Web.Domain;
using FieldSalesDms.Web.Services;
using Microsoft.EntityFrameworkCore;
using static FieldSalesDms.Tests.M4.M4Data;

namespace FieldSalesDms.Tests.M5;

/// <summary>A19: xác minh điểm bán mới, gộp điểm trùng, duyệt đề xuất sửa (BR-57), báo đóng cửa ở văn phòng (BR-138).</summary>
[Collection(nameof(AppCollection))]
public class VerificationTests(AppFixture app)
{
    private static int _spot;

    /// <summary>Tọa độ riêng cho từng test để điểm của test khác (cùng CSDL) không thành ứng viên trùng.</summary>
    public static (double Lat, double Lng) Spot()
    {
        var n = Interlocked.Increment(ref _spot) + Random.Shared.Next(0, 1000) * 50;
        return (22.0 + n % 400 * 0.01, 106.0 + n / 400 * 0.01);
    }

    /// <summary>Phân hiệu mới có một khu vực một xã, chuyên viên phụ trách và Giám sát riêng.</summary>
    private async Task<(int Branch, int Commune, AppUser Rep, AppUser Sup)> Setup()
    {
        var b = await app.NewBranchAsync();
        var rep = await app.NewRepAsync(b);
        var (_, commune) = await app.NewAreaAsync(b, rep.Id);
        return (b, commune, rep, await app.NewSupervisorAsync(b));
    }

    private Task<T> As<T>(AppUser u, Func<OutletVerificationService, UserScope, Task<T>> act) => app.AsUser(u.Id, act);

    private Task<List<AuditLog>> Logs(string code) => app.Db(db => db.AuditLogs.Where(a => a.Entity == "Outlet" && a.Key == code && a.NewValues != null).ToListAsync());

    private Task<Outlet> Get(int id) => app.Db(db => db.Outlets.AsNoTracking().SingleAsync(o => o.Id == id));

    private async Task<int> Request(int outletId, Guid repId, Dictionary<string, Dictionary<string, string?>> changes, DateTime? at = null) =>
        await app.Db(async db =>
        {
            var r = new OutletChangeRequest
            {
                OutletId = outletId, RequestedById = repId, RequestedAtUtc = at ?? app.Clock.UtcNow, Status = ChangeRequestStatus.Pending,
                Changes = JsonSerializer.Serialize(changes),
            };
            db.OutletChangeRequests.Add(r);
            await db.SaveChangesAsync();
            return r.Id;
        });

    private static Dictionary<string, Dictionary<string, string?>> Change(string field, string? old, string? @new) => new() { [field] = new() { ["Old"] = old, ["New"] = @new } };

    // ---------- Hàm thuần ----------

    [Fact]
    public void BR57_duplicate_same_phone_any_distance()
    {
        var a = new OutletGeo(1, "Tạp hóa Hoa", "0912.345.678", null, 21.0, 105.0);
        var b = new OutletGeo(2, "Quán Lan", "+84 912 345 678", null, 21.045, 105.0); // ~5 km
        Assert.Equal(DuplicateReason.SamePhone, DuplicateRules.Match(a, b));
        Assert.Equal(DuplicateReason.SamePhone, DuplicateRules.Match(a, b with { Phone = null, SecondaryPhone = "0912345678", Lat = null }));
    }

    [Fact]
    public void BR57_duplicate_similar_name_within_300m()
    {
        var a = new OutletGeo(1, "Tạp hóa Thắm", null, null, 21.0, 105.0);
        var near = new OutletGeo(2, "Tap hoa Tham", null, null, 21.00072, 105.0); // ~80 m
        var far = near with { Lat = 21.00315 }; // ~350 m
        Assert.Equal(DuplicateReason.SimilarNameNearby, DuplicateRules.Match(a, near));
        Assert.Null(DuplicateRules.Match(a, far));
        Assert.Null(DuplicateRules.Match(a, near with { Name = "Đại lý Phương Nam" }));
        Assert.Equal("tham", DuplicateRules.NormalizeName("  Tạp  hóa   Thắm "));
        Assert.Equal(1, DuplicateRules.Levenshtein("tham", "thom"));
        Assert.Equal("Trùng số điện thoại, cách nhau 80 m", DuplicateRules.Describe(DuplicateReason.SamePhone, 80.2));
    }

    // ---------- Xác minh ----------

    [Fact]
    public async Task BR57_new_rep_outlet_is_active_and_unverified_until_verified()
    {
        var (_, commune, rep, sup) = await Setup();
        var (lat, lng) = Spot();
        var o = await app.NewOutletAtAsync(rep.Id, commune, lat, lng, "Tạp hóa Mới " + TestData.Unique());
        var sugg = await app.AsUser<OutletLifecycleService, IReadOnlyList<Web.Services.Lifecycle.VisitSuggestion>>(rep.Id, (svc, s) => svc.SuggestVisitsAsync(s, rep.Id, Today));
        Assert.Contains(sugg, x => x.OutletId == o);
        Assert.False((await Get(o)).IsVerified);
        Assert.Contains(await As(sup, (svc, s) => svc.ListUnverifiedAsync(s)), x => x.Id == o);

        Assert.Null(await As(sup, (svc, s) => svc.VerifyAsync(s, o)));
        var x = await Get(o);
        Assert.True(x.IsVerified);
        Assert.Equal(sup.Id, x.VerifiedById);
        Assert.Contains(await Logs(x.Code), a => a.UserId == sup.Id && a.NewValues!.Contains("IsVerified"));
        Assert.DoesNotContain(await As(sup, (svc, s) => svc.ListUnverifiedAsync(s)), y => y.Id == o);
    }

    [Fact]
    public async Task BR57_unverified_list_shows_candidates_with_reason()
    {
        var (_, commune, rep, sup) = await Setup();
        var (lat, lng) = Spot();
        var phone = TestData.Phone();
        var old = await app.NewOutletAtAsync(rep.Id, commune, lat, lng, "Tạp hóa Thắm Hùng", phone: phone, verified: true);
        var fresh = await app.NewOutletAtAsync(rep.Id, commune, lat + 0.00072, lng, "Tạp hóa Thắm", phone: phone);
        var row = Assert.Single(await As(sup, (svc, s) => svc.ListUnverifiedAsync(s)), x => x.Id == fresh);
        var c = Assert.Single(row.Candidates);
        Assert.Equal((old, DuplicateReason.SamePhone), (c.OutletId, c.Reason));
        Assert.Equal("Trùng số điện thoại, cách nhau 80 m", c.ReasonText);
    }

    // ---------- Gộp ----------

    [Fact]
    public async Task BR57_merge_moves_visits_and_hides_source_everywhere()
    {
        var (_, commune, rep, sup) = await Setup();
        var (lat, lng) = Spot();
        var p = await app.NewProductAsync("Hàng gộp " + TestData.Unique(), launchDate: Today.AddDays(-20));
        var src = await app.NewOutletAtAsync(rep.Id, commune, lat, lng, "Tạp hóa Thắm", phone: TestData.Phone());
        var dst = await app.NewOutletAtAsync(rep.Id, commune, lat + 0.0005, lng, "Tạp hóa Thắm Hùng", verified: true);
        for (var i = 1; i <= 3; i++) await app.AddVisitAsync(src, rep.Id, Today.AddDays(-i * 3), (p.Id, 10));
        await app.PlanAsync(rep.Id, Today.AddDays(1), [commune], [src, dst]);
        await app.PlanAsync(rep.Id, Today.AddDays(2), [commune], [src]);

        Assert.Null(await As(sup, (svc, s) => svc.MergeAsync(s, src, dst, "cùng một cửa hàng")));

        Assert.Equal(3, await app.Db(db => db.Visits.CountAsync(v => v.OutletId == dst)));
        Assert.Equal(0, await app.Db(db => db.Visits.CountAsync(v => v.OutletId == src)));
        Assert.Equal(0, await app.Db(db => db.PlanDayOutlets.CountAsync(x => x.OutletId == src)));
        Assert.Equal(2, await app.Db(db => db.PlanDayOutlets.CountAsync(x => x.OutletId == dst)));
        var s1 = await Get(src);
        var d1 = await Get(dst);
        Assert.Equal((dst, LifecycleStage.Archived), (s1.MergedIntoId, s1.LifecycleStage));
        Assert.Equal(s1.Phone, d1.Phone); // ô trống của đích lấy từ nguồn
        Assert.NotNull(d1.LastSaleAtUtc); // đích được tính lại từ phiếu vừa chuyển sang
        Assert.Contains("Gộp vào", (await app.Db(db => db.OutletStageHistories.SingleAsync(h => h.OutletId == src))).Reason);
        Assert.True(await app.Db(db => db.AuditLogs.AnyAsync(a => a.Entity == "Outlet" && a.Key == s1.Code && a.Reason == "Gộp điểm trùng: cùng một cửa hàng")));

        Assert.False(await app.AsUser<ScopeService, bool>(sup.Id, (svc, s) => svc.Outlets(s).AnyAsync(o => o.Id == src)));
        var sugg = await app.AsUser<OutletLifecycleService, IReadOnlyList<Web.Services.Lifecycle.VisitSuggestion>>(rep.Id, (svc, s) => svc.SuggestVisitsAsync(s, rep.Id, Today));
        Assert.DoesNotContain(sugg, x => x.OutletId == src);
        var cov = await app.AsUser<CoverageService, CoverageRow>(sup.Id, (svc, s) => svc.ForRepAsync(s, p.Id, rep.Id, Today));
        Assert.Equal((1, 1), (cov.Bought, cov.ActiveOutlets));
    }

    [Fact]
    public async Task BR57_cannot_merge_into_self_or_already_merged()
    {
        var (_, commune, rep, sup) = await Setup();
        var (lat, lng) = Spot();
        var a = await app.NewOutletAtAsync(rep.Id, commune, lat, lng, "Tạp hóa A1");
        var b = await app.NewOutletAtAsync(rep.Id, commune, lat, lng, "Tạp hóa A2");
        var c = await app.NewOutletAtAsync(rep.Id, commune, lat, lng, "Tạp hóa A3");
        Assert.Equal(OutletVerificationService.SameOutlet, await As(sup, (svc, s) => svc.MergeAsync(s, a, a, null)));
        Assert.Null(await As(sup, (svc, s) => svc.MergeAsync(s, a, b, null)));
        Assert.Equal(OutletVerificationService.AlreadyMerged, await As(sup, (svc, s) => svc.MergeAsync(s, c, a, null)));
        Assert.Equal(OutletVerificationService.AlreadyMerged, await As(sup, (svc, s) => svc.MergeAsync(s, a, c, null)));
    }

    [Fact]
    public async Task BR51_supervisor_merges_outlets_across_branches()
    {
        var (_, commune, rep, sup) = await Setup();
        var (_, communeB, repB, _) = await Setup();
        var (lat, lng) = Spot();
        var mine = await app.NewOutletAtAsync(rep.Id, commune, lat, lng, "Tạp hóa Của A");
        var other = await app.NewOutletAtAsync(repB.Id, communeB, lat, lng, "Tạp hóa Của B");
        Assert.Null(await As(sup, (svc, s) => svc.MergeAsync(s, other, mine, "Trùng điểm")));
        Assert.Equal(mine, (await Get(other)).MergedIntoId);
        var analyst = await app.NewUserAsync(AppRoles.Analyst);
        Assert.Equal(OutletVerificationService.NoPermission, await As(analyst, (svc, s) => svc.VerifyAsync(s, mine)));
    }

    // ---------- Đề xuất sửa ----------

    [Fact]
    public async Task BR57_change_request_keeps_old_info_until_approved()
    {
        var (_, commune, rep, sup) = await Setup();
        var (lat, lng) = Spot();
        var (oldPhone, newPhone) = (TestData.Phone(), TestData.Phone());
        var o = await app.NewOutletAtAsync(rep.Id, commune, lat, lng, "Tạp hóa Đổi Số", phone: oldPhone, verified: true);
        var err = await app.AsUser<OutletService, string?>(rep.Id, (svc, s) => svc.ProposeChangeAsync(s, o, new Dictionary<string, string?> { ["Phone"] = newPhone }));
        Assert.Null(err);
        Assert.Equal(oldPhone, (await Get(o)).Phone);
        var view = Assert.Single(await As(sup, (svc, s) => svc.ListChangeRequestsAsync(s, ChangeRequestKind.Edit)), v => v.OutletId == o);
        var ch = Assert.Single(view.Changes);
        Assert.Equal(("Số điện thoại", oldPhone, newPhone, oldPhone, false), (ch.Label, ch.Old, ch.New, ch.Current, view.HasConflict));

        Assert.Null(await As(sup, (svc, s) => svc.ApproveChangeAsync(s, view.Id, null)));
        var x = await Get(o);
        Assert.Equal(newPhone, x.Phone);
        Assert.Contains(newPhone, x.SearchText);
        Assert.Equal(ChangeRequestStatus.Approved, await app.Db(db => db.OutletChangeRequests.Where(r => r.Id == view.Id).Select(r => r.Status).SingleAsync()));
        Assert.Contains(await Logs(x.Code), a => a.NewValues!.Contains(newPhone));
        Assert.Equal(OutletVerificationService.RequestHandled, await As(sup, (svc, s) => svc.ApproveChangeAsync(s, view.Id, null)));
    }

    [Fact]
    public async Task BR57_reject_requires_note_and_keeps_outlet()
    {
        var (_, commune, rep, sup) = await Setup();
        var o = await app.NewOutletAtAsync(rep.Id, commune, name: "Tạp hóa Giữ Tên", verified: true);
        var id = await Request(o, rep.Id, Change("Name", "Tạp hóa Giữ Tên", "Tạp hóa Tên Mới"));
        Assert.Equal(OutletVerificationService.NeedNote, await As(sup, (svc, s) => svc.RejectChangeAsync(s, id, "  ")));
        Assert.Null(await As(sup, (svc, s) => svc.RejectChangeAsync(s, id, "Chủ điểm không đổi tên")));
        Assert.Equal("Tạp hóa Giữ Tên", (await Get(o)).Name);
        var r = await app.Db(db => db.OutletChangeRequests.SingleAsync(x => x.Id == id));
        Assert.Equal((ChangeRequestStatus.Rejected, "Chủ điểm không đổi tên", sup.Id), (r.Status, r.ReviewNote, r.ReviewedById));
    }

    [Fact]
    public async Task BR57_conflict_when_outlet_changed_after_request()
    {
        var (_, commune, rep, sup) = await Setup();
        var o = await app.NewOutletAtAsync(rep.Id, commune, name: "Tạp hóa Cũ", verified: true);
        var id = await Request(o, rep.Id, Change("Name", "Tạp hóa Cũ", "Tạp hóa Theo Đề Xuất"));
        await app.EditOutlet(o, x => x.Name = "Tạp hóa Văn Phòng Sửa");
        var view = Assert.Single(await As(sup, (svc, s) => svc.ListChangeRequestsAsync(s, ChangeRequestKind.Edit)), v => v.Id == id);
        Assert.True(view.HasConflict);
        Assert.Equal("Tạp hóa Văn Phòng Sửa", view.Changes[0].Current);
        Assert.Equal(OutletVerificationService.Conflict, await As(sup, (svc, s) => svc.ApproveChangeAsync(s, id, null)));
        Assert.Equal("Tạp hóa Văn Phòng Sửa", (await Get(o)).Name);
        Assert.Null(await As(sup, (svc, s) => svc.ApproveChangeAsync(s, id, null, force: true)));
        Assert.Equal("Tạp hóa Theo Đề Xuất", (await Get(o)).Name);
    }

    [Fact]
    public async Task BR57_change_request_overdue_after_3_days()
    {
        var (_, commune, rep, sup) = await Setup();
        var o = await app.NewOutletAtAsync(rep.Id, commune, name: "Tạp hóa Chờ Lâu", verified: true);
        var fresh = await Request(o, rep.Id, Change("OwnerName", null, "Bà Lan"), Now.AddDays(-1));
        var old = await Request(o, rep.Id, Change("Address", null, "Chợ Trung tâm"), Now.AddDays(-3).AddMinutes(-1));
        using var _ = app.Clock.Freeze(Now);
        var list = (await As(sup, (svc, s) => svc.ListChangeRequestsAsync(s, ChangeRequestKind.Edit))).Where(v => v.OutletId == o).ToList();
        Assert.Equal([old, fresh], list.Select(v => v.Id));
        Assert.True(list[0].IsOverdue);
        Assert.False(list[1].IsOverdue);
    }

    // ---------- Trang ----------

    [Fact]
    public async Task A19_analyst_gets_access_denied()
    {
        var c = await app.ClientAsync("0912000003");
        foreach (var url in new[] { "/admin/diem-ban/cho-xac-minh", "/admin/diem-ban/de-xuat", "/admin/diem-ban/dong-cua" })
        {
            var r = await c.GetAsync(url);
            Assert.Equal(HttpStatusCode.Redirect, r.StatusCode);
            Assert.StartsWith("/account/access-denied", r.Headers.Location!.PathAndQuery);
        }
        var rep = await app.ClientAsync("0912000004");
        Assert.StartsWith("/account/access-denied", (await rep.GetAsync("/admin/diem-ban/cho-xac-minh")).Headers.Location!.PathAndQuery);
    }

    [Fact]
    public async Task A19_queue_opens_on_assigned_branch_and_all_branches_shows_other()
    {
        var (_, commune, rep, sup) = await Setup();
        var (_, communeB, repB, _) = await Setup();
        var (lat, lng) = Spot();
        var mine = "Tạp hóa Của Mình " + TestData.Unique();
        var other = "Tạp hóa Bên Kia " + TestData.Unique();
        await app.NewOutletAtAsync(rep.Id, commune, lat, lng, mine);
        await app.NewOutletAtAsync(repB.Id, communeB, lat, lng, other);
        var c = await app.ClientAsync(sup.UserName!);
        var r = await c.GetAsync("/admin/diem-ban/cho-xac-minh");
        Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        var html = WebUtility.HtmlDecode(await r.Content.ReadAsStringAsync());
        Assert.Contains(mine, html);
        Assert.DoesNotContain(other, html);
        Assert.Contains("Xác minh", html);
        var all = WebUtility.HtmlDecode(await c.GetStringAsync("/admin/diem-ban/cho-xac-minh?phanHieu="));
        Assert.Contains(mine, all);
        Assert.Contains(other, all);
    }

    [Fact]
    public async Task A19_supervisor_verifies_and_merges_through_pages()
    {
        var (_, commune, rep, sup) = await Setup();
        var (lat, lng) = Spot();
        var a = await app.NewOutletAtAsync(rep.Id, commune, lat, lng, "Tạp hóa Trang " + TestData.Unique());
        var b = await app.NewOutletAtAsync(rep.Id, commune, lat, lng, "Tạp hóa Trang Hai " + TestData.Unique());
        var c = await app.ClientAsync(sup.UserName!);
        var url = "/admin/diem-ban/cho-xac-minh";
        var r = await TestHttp.PostFormAsync(c, url + "?handler=Verify", new() { ["id"] = a.ToString() }, url);
        Assert.True(r.IsSuccessStatusCode);
        Assert.True((await Get(a)).IsVerified);
        r = await TestHttp.PostFormAsync(c, url + "?handler=Merge", new() { ["sourceId"] = b.ToString(), ["targetId"] = a.ToString(), ["reason"] = "trùng" }, url);
        Assert.True(r.IsSuccessStatusCode);
        Assert.Equal(a, (await Get(b)).MergedIntoId);
    }

    [Fact]
    public async Task BR138_office_confirms_and_rejects_closure_requests_on_page()
    {
        var (_, commune, rep, sup) = await Setup();
        var o1 = await app.NewOutletAtAsync(rep.Id, commune, name: "Tạp hóa Đóng " + TestData.Unique(), verified: true);
        var o2 = await app.NewOutletAtAsync(rep.Id, commune, name: "Tạp hóa Chưa Đóng " + TestData.Unique(), verified: true);
        foreach (var o in new[] { o1, o2 })
        {
            var photo = await app.NewPhotoAsync(rep.Id, PhotoKind.Other);
            Assert.Null(await app.AsUser<OutletLifecycleService, string?>(rep.Id, (svc, s) => svc.ReportClosureAsync(s, o, photo, "Chủ nghỉ bán")));
        }
        var ids = await app.Db(db => db.OutletChangeRequests.Where(r => r.OutletId == o1 || r.OutletId == o2).OrderBy(r => r.OutletId).Select(r => r.Id).ToListAsync());
        var c = await app.ClientAsync(sup.UserName!);
        var url = "/admin/diem-ban/dong-cua";
        var html = WebUtility.HtmlDecode(await c.GetStringAsync(url));
        Assert.Contains("Chủ nghỉ bán", html);
        Assert.True((await TestHttp.PostFormAsync(c, url + "?handler=Confirm", new() { ["id"] = ids[0].ToString(), ["note"] = "" }, url)).IsSuccessStatusCode);
        var rej = await TestHttp.PostFormAsync(c, url + "?handler=Reject", new() { ["id"] = ids[1].ToString(), ["note"] = "" }, url);
        Assert.Contains("Phải ghi lý do.", WebUtility.HtmlDecode(await rej.Content.ReadAsStringAsync()));
        Assert.True((await TestHttp.PostFormAsync(c, url + "?handler=Reject", new() { ["id"] = ids[1].ToString(), ["note"] = "Vẫn mở cửa" }, url)).IsSuccessStatusCode);
        Assert.Equal(LifecycleStage.Closed, (await Get(o1)).LifecycleStage);
        Assert.NotEqual(LifecycleStage.Closed, (await Get(o2)).LifecycleStage);
    }
}
