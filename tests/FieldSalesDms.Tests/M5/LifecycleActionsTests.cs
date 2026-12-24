using System.Net;
using FieldSalesDms.Tests.M4;
using FieldSalesDms.Web.Domain;
using FieldSalesDms.Web.Services;
using FieldSalesDms.Web.Services.Lifecycle;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using static FieldSalesDms.Tests.M4.M4Data;

namespace FieldSalesDms.Tests.M5;

/// <summary>Thao tác vòng đời (BR-132, 136, 137, 138, 160): bán làm lên ngay, Ngủ đông bắt lý do, báo và xác nhận đóng cửa, lưu trữ, khôi phục, mở lại.</summary>
[Collection(nameof(AppCollection))]
public class LifecycleActionsTests(AppFixture app)
{
    /// <summary>Chuyên viên phân hiệu A, điểm bán ở xã thuộc khu vực của phân hiệu A, sản phẩm đã nhận 50 bao.</summary>
    private async Task<(AppUser Rep, int Outlet, Product P, AppUser Sup)> Setup(LifecycleStage stage = LifecycleStage.Prospect)
    {
        var rep = await app.NewRepAsync();
        var (_, commune) = await app.NewAreaAsync(app.BranchAId, rep.Id);
        var p = await app.NewProductAsync("Hàng " + TestData.Unique());
        var o = await app.NewOutletAtAsync(rep.Id, commune);
        if (stage != LifecycleStage.Prospect) await app.EditOutlet(o, x => x.LifecycleStage = stage);
        using (app.Clock.Freeze(Now.AddHours(-2))) await app.ReceiveAsync(rep, p.Id, 50);
        var sup = await app.NewSupervisorAsync(app.BranchAId);
        return (rep, o, p, sup);
    }

    private Task<Outlet> Get(int id) => app.Db(db => db.Outlets.AsNoTracking().SingleAsync(o => o.Id == id));

    private Task<List<OutletStageHistory>> History(int id) => app.Db(db => db.OutletStageHistories.Where(h => h.OutletId == id).OrderBy(h => h.Id).ToListAsync());

    private Task<T> As<T>(AppUser u, Func<OutletLifecycleService, UserScope, Task<T>> act) => app.AsUser(u.Id, act);

    [Theory]
    [InlineData(LifecycleStage.Prospect, LifecycleStage.New, false)]
    [InlineData(LifecycleStage.New, LifecycleStage.New, false)]
    [InlineData(LifecycleStage.Active, LifecycleStage.Active, false)]
    [InlineData(LifecycleStage.AtRisk, LifecycleStage.Active, false)]
    [InlineData(LifecycleStage.Dormant, LifecycleStage.Active, true)]
    [InlineData(LifecycleStage.Lost, LifecycleStage.Active, true)]
    [InlineData(LifecycleStage.Closed, LifecycleStage.Closed, false)]
    [InlineData(LifecycleStage.Archived, LifecycleStage.Archived, false)]
    public void BR160_stage_after_sale_goes_up_immediately(LifecycleStage from, LifecycleStage to, bool comeback) =>
        Assert.Equal((to, comeback), LifecycleRules.AfterSale(from));

    [Fact]
    public async Task BR160_sale_promotes_prospect_to_new_immediately()
    {
        var (rep, o, p, _) = await Setup();
        using var _ = app.Clock.Freeze(Now);
        var r = await app.SaveVisitAsync(rep, Sold(o, await app.VisitPhotoAsync(rep.Id), (p.Id, 10)));
        Assert.Equal(SaveOutcome.Created, r.Outcome);
        var x = await Get(o);
        Assert.Equal(LifecycleStage.New, x.LifecycleStage);
        Assert.Equal(Now, x.LastSaleAtUtc);
        Assert.Equal(Now, x.FirstSaleAtUtc);
        var h = Assert.Single(await History(o));
        Assert.Equal((LifecycleStage.Prospect, LifecycleStage.New, rep.Id, "Có đơn"), (h.FromStage, h.ToStage, h.ChangedById, h.Reason));
    }

    [Fact]
    public async Task BR160_not_sold_visit_does_not_change_stage()
    {
        var (rep, o, _, _) = await Setup();
        using var _ = app.Clock.Freeze(Now);
        await app.SaveVisitAsync(rep, NotSold(o, await app.ReasonIdAsync("Còn hàng"), await app.VisitPhotoAsync(rep.Id)));
        Assert.Equal(LifecycleStage.Prospect, (await Get(o)).LifecycleStage);
        Assert.Empty(await History(o));
    }

    [Fact]
    public async Task BR132_sale_at_lost_outlet_returns_active_with_comeback_immediately()
    {
        var (rep, o, p, _) = await Setup(LifecycleStage.Lost);
        using var _ = app.Clock.Freeze(Now);
        await app.SaveVisitAsync(rep, Sold(o, await app.VisitPhotoAsync(rep.Id), (p.Id, 10)));
        var x = await Get(o);
        Assert.Equal(LifecycleStage.Active, x.LifecycleStage);
        Assert.Equal(Today.AddDays(30), x.ComebackUntil);
        Assert.Equal("Quay lại", Assert.Single(await History(o)).Reason);
    }

    [Fact]
    public async Task BR130_sale_at_at_risk_outlet_returns_active_and_clears_pending()
    {
        var (rep, o, p, _) = await Setup(LifecycleStage.AtRisk);
        await app.EditOutlet(o, x => (x.PendingStage, x.PendingSinceUtc) = (LifecycleStage.Dormant, Now.AddDays(-1)));
        using var _ = app.Clock.Freeze(Now);
        await app.SaveVisitAsync(rep, Sold(o, await app.VisitPhotoAsync(rep.Id), (p.Id, 10)));
        var x = await Get(o);
        Assert.Equal(LifecycleStage.Active, x.LifecycleStage);
        Assert.Null(x.PendingStage);
        Assert.Null(x.PendingSinceUtc);
        Assert.Null(x.ComebackUntil);
    }

    [Fact]
    public async Task BR136_dormant_outlet_visit_requires_reason()
    {
        var (rep, o, p, _) = await Setup(LifecycleStage.Dormant);
        using var _ = app.Clock.Freeze(Now);
        var missing = await app.SaveVisitAsync(rep, Sold(o, await app.VisitPhotoAsync(rep.Id), (p.Id, 10)));
        Assert.Equal(SaveOutcome.Rejected, missing.Outcome);
        Assert.Equal("Điểm này lâu không lấy hàng, chọn lý do trước khi lưu.", missing.Error);
        Assert.Equal("NoSaleReasonId", missing.Field);
        Assert.Equal(0, await app.Db(db => db.Visits.CountAsync(v => v.OutletId == o)));

        var reason = await app.ReasonIdAsync("Còn hàng");
        var ok = await app.SaveVisitAsync(rep, Sold(o, await app.VisitPhotoAsync(rep.Id), (p.Id, 10)) with { NoSaleReasonId = reason });
        Assert.Equal(SaveOutcome.Created, ok.Outcome);
        Assert.Equal(reason, await app.Db(db => db.Visits.Where(v => v.Id == ok.VisitId).Select(v => v.NoSaleReasonId).SingleAsync()));
        Assert.Equal(LifecycleStage.Active, (await Get(o)).LifecycleStage);
    }

    [Fact]
    public async Task BR136_dormant_flag_shown_on_visit_form()
    {
        var (rep, o, _, _) = await Setup(LifecycleStage.Dormant);
        var form = await app.AsUser<SmartEntryService, VisitFormModel?>(rep.Id, (svc, s) => svc.BuildFormAsync(s, o, null, null));
        Assert.True(form!.RequiresReason);
        using var _ = app.Clock.Freeze(Now);
        var c = await app.ClientAsync(rep.UserName!);
        var html = await c.GetStringAsync($"/field/phieu-don/{o}");
        Assert.Contains("data-requires-reason=\"1\"", html);
        Assert.Contains("Điểm này lâu không lấy hàng", html);
    }

    [Fact]
    public async Task BR138_rep_reports_closure_requires_photo()
    {
        var (rep, o, _, _) = await Setup(LifecycleStage.Active);
        Assert.Equal("Cần chụp ảnh cửa hàng đã đóng.", await As<string?>(rep, (svc, s) => svc.ReportClosureAsync(s, o, null, "Chủ chuyển nhà")));

        var photo = await app.NewPhotoAsync(rep.Id, PhotoKind.Other);
        Assert.Null(await As<string?>(rep, (svc, s) => svc.ReportClosureAsync(s, o, photo, "Chủ chuyển nhà")));
        var req = await app.Db(db => db.OutletChangeRequests.SingleAsync(r => r.OutletId == o));
        Assert.Equal((ChangeRequestKind.Close, ChangeRequestStatus.Pending, photo, "Chủ chuyển nhà"), (req.Kind, req.Status, req.PhotoId, req.Reason));
        Assert.Equal(LifecycleStage.Active, (await Get(o)).LifecycleStage);
        Assert.Equal("Đã báo đóng cửa, đang chờ Giám sát xác nhận.",
            await As<string?>(rep, async (svc, s) => await svc.ReportClosureAsync(s, o, await app.NewPhotoAsync(rep.Id, PhotoKind.Other), null)));
        // ảnh đã gắn vào đề xuất không dùng lại được
        using var scope = app.Factory.Services.CreateScope();
        Assert.True(await scope.ServiceProvider.GetRequiredService<PhotoService>().IsAttachedAsync(photo));
    }

    [Fact]
    public async Task BR138_other_rep_cannot_report_closure()
    {
        var (_, o, _, _) = await Setup(LifecycleStage.Active);
        var other = await app.NewRepAsync();
        var photo = await app.NewPhotoAsync(other.Id, PhotoKind.Other);
        Assert.Equal("Không tìm thấy điểm bán.", await As<string?>(other, (svc, s) => svc.ReportClosureAsync(s, o, photo, null)));
    }

    private async Task<int> ReportAsync(AppUser rep, int o)
    {
        var photo = await app.NewPhotoAsync(rep.Id, PhotoKind.Other);
        Assert.Null(await As<string?>(rep, (svc, s) => svc.ReportClosureAsync(s, o, photo, "Nghỉ bán")));
        return await app.Db(db => db.OutletChangeRequests.Where(r => r.OutletId == o && r.Kind == ChangeRequestKind.Close).Select(r => r.Id).SingleAsync());
    }

    [Fact]
    public async Task BR138_supervisor_confirms_closure_sets_closed_and_history()
    {
        var (rep, o, _, sup) = await Setup(LifecycleStage.Active);
        var req = await ReportAsync(rep, o);
        var pending = await As<IReadOnlyList<ClosureRequest>>(sup, (svc, s) => svc.PendingClosuresAsync(s));
        Assert.Contains(pending, x => x.RequestId == req && x.OutletId == o && x.Reason == "Nghỉ bán");

        Assert.Null(await As<string?>(sup, (svc, s) => svc.ConfirmClosureAsync(s, req, "Đã gọi chủ điểm")));
        var x = await Get(o);
        Assert.Equal(LifecycleStage.Closed, x.LifecycleStage);
        Assert.NotNull(x.ClosedAtUtc);
        Assert.Equal("Nghỉ bán", x.ClosedReason);
        var h = Assert.Single(await History(o));
        Assert.Equal((LifecycleStage.Active, LifecycleStage.Closed, sup.Id), (h.FromStage, h.ToStage, h.ChangedById));
        var r = await app.Db(db => db.OutletChangeRequests.SingleAsync(y => y.Id == req));
        Assert.Equal((ChangeRequestStatus.Approved, sup.Id), (r.Status, r.ReviewedById));
        var logs = await app.Db(db => db.AuditLogs.Where(a => a.Entity == nameof(Outlet) && a.Key == x.Code).Select(a => a.NewValues).ToListAsync());
        Assert.Contains(logs, v => v != null && v.Contains("Closed"));
        Assert.Equal("Đề xuất này đã được xử lý.", await As<string?>(sup, (svc, s) => svc.ConfirmClosureAsync(s, req, null)));
    }

    [Fact]
    public async Task BR138_supervisor_rejects_closure_with_note()
    {
        var (rep, o, _, sup) = await Setup(LifecycleStage.Active);
        var req = await ReportAsync(rep, o);
        Assert.Equal("Phải ghi lý do.", await As<string?>(sup, (svc, s) => svc.RejectClosureAsync(s, req, " ")));
        Assert.Null(await As<string?>(sup, (svc, s) => svc.RejectClosureAsync(s, req, "Vẫn mở cửa buổi chiều")));
        Assert.Equal(LifecycleStage.Active, (await Get(o)).LifecycleStage);
        Assert.Equal(ChangeRequestStatus.Rejected, await app.Db(db => db.OutletChangeRequests.Where(y => y.Id == req).Select(y => y.Status).SingleAsync()));
    }

    [Fact]
    public async Task BR51_supervisor_of_other_branch_can_confirm_closure()
    {
        var (rep, o, _, _) = await Setup(LifecycleStage.Active);
        var req = await ReportAsync(rep, o);
        var otherSup = await app.NewSupervisorAsync(await app.NewBranchAsync());
        Assert.Null(await As<string?>(otherSup, (svc, s) => svc.ConfirmClosureAsync(s, req, null)));
        Assert.NotEqual(LifecycleStage.Active, (await Get(o)).LifecycleStage);
    }

    [Fact]
    public async Task BR138_rep_cannot_confirm_closure_by_default()
    {
        var (rep, o, _, _) = await Setup(LifecycleStage.Active);
        var req = await ReportAsync(rep, o);
        Assert.Equal(OutletLifecycleService.NoPermission, await As<string?>(rep, (svc, s) => svc.ConfirmClosureAsync(s, req, null)));
    }

    [Fact]
    public async Task BR138_closed_outlet_can_be_reopened_with_reason_and_stage_recomputed()
    {
        var (rep, o, p, sup) = await Setup(LifecycleStage.Active);
        await app.AddVisitAsync(o, rep.Id, Today.AddDays(-3), (p.Id, 10));
        await app.EditOutlet(o, x => (x.LifecycleStage, x.ClosedAtUtc, x.ClosedReason) = (LifecycleStage.Closed, Now.AddDays(-1), "Nghỉ bán"));
        Assert.Equal("Phải ghi lý do.", await As<string?>(sup, (svc, s) => svc.ReopenAsync(s, o, "")));
        using var _ = app.Clock.Freeze(Now);
        Assert.Null(await As<string?>(sup, (svc, s) => svc.ReopenAsync(s, o, "Mở lại sau sửa nhà")));
        var x = await Get(o);
        Assert.Equal(LifecycleStage.New, x.LifecycleStage);
        Assert.Null(x.ClosedAtUtc);
        Assert.Null(x.ClosedReason);
        var h = Assert.Single(await History(o));
        Assert.Equal((LifecycleStage.Closed, LifecycleStage.New, "Mở lại sau sửa nhà"), (h.FromStage, h.ToStage, h.Reason));
        Assert.Equal(150_000m, x.Revenue90d);
    }

    [Fact]
    public async Task BR137_supervisor_archives_suggested_prospect()
    {
        var (_, o, _, sup) = await Setup();
        await app.EditOutlet(o, x => x.ArchiveSuggestedOn = Today);
        Assert.Equal("Phải ghi lý do.", await As<string?>(sup, (svc, s) => svc.ArchiveAsync(s, o, null)));
        Assert.Null(await As<string?>(sup, (svc, s) => svc.ArchiveAsync(s, o, "Ghé 3 lần không mua")));
        var x = await Get(o);
        Assert.Equal(LifecycleStage.Archived, x.LifecycleStage);
        Assert.Null(x.ArchiveSuggestedOn);
        var h = Assert.Single(await History(o));
        Assert.Equal((LifecycleStage.Prospect, LifecycleStage.Archived, sup.Id), (h.FromStage, h.ToStage, h.ChangedById));
    }

    [Fact]
    public async Task BR137_cannot_archive_buying_outlet()
    {
        var (_, o, _, sup) = await Setup(LifecycleStage.Active);
        Assert.Equal("Chỉ lưu trữ được điểm Tiềm năng chưa mua hàng.", await As<string?>(sup, (svc, s) => svc.ArchiveAsync(s, o, "Không mua")));
        Assert.Equal(LifecycleStage.Active, (await Get(o)).LifecycleStage);
    }

    [Fact]
    public async Task BR137_restore_recomputes_stage_from_sales()
    {
        var (rep, o, p, sup) = await Setup(LifecycleStage.Archived);
        for (var i = 0; i < 4; i++) await app.AddVisitAsync(o, rep.Id, Today.AddDays(-2 - 7 * i), (p.Id, 10));
        using var _ = app.Clock.Freeze(Now);
        Assert.Equal("Điểm bán này không ở trạng thái lưu trữ.", await As<string?>(sup, async (svc, s) =>
        {
            var other = await app.NewOutletAtAsync(rep.Id, (await Get(o)).CommuneId);
            return await svc.RestoreAsync(s, other, "Thử");
        }));
        Assert.Null(await As<string?>(sup, (svc, s) => svc.RestoreAsync(s, o, "Chủ mới mua lại")));
        var x = await Get(o);
        Assert.Equal(LifecycleStage.Active, x.LifecycleStage);
        Assert.Equal(7, x.OrderCycleDays);
        var h = Assert.Single(await History(o));
        Assert.Equal((LifecycleStage.Archived, LifecycleStage.Active), (h.FromStage, h.ToStage));
    }

    [Fact]
    public async Task BR138_field_card_has_close_button_and_close_page_saves_request()
    {
        var (rep, o, _, _) = await Setup(LifecycleStage.Active);
        using var _ = app.Clock.Freeze(Now);
        var c = await app.ClientAsync(rep.UserName!);
        var card = await c.GetStringAsync($"/field/diem-ban/{o}");
        Assert.Contains($"href=\"/field/diem-ban/{o}/dong-cua\"", card);
        var page = await c.GetAsync($"/field/diem-ban/{o}/dong-cua");
        Assert.Equal(HttpStatusCode.OK, page.StatusCode);
        Assert.Contains("Báo đóng cửa", await page.Content.ReadAsStringAsync());

        var noPhoto = await TestHttp.PostFormAsync(c, $"/field/diem-ban/{o}/dong-cua", new() { ["Reason"] = "Nghỉ bán" });
        Assert.Contains("Cần chụp ảnh cửa hàng đã đóng.", WebUtility.HtmlDecode(await noPhoto.Content.ReadAsStringAsync()));
        var photo = await app.NewPhotoAsync(rep.Id, PhotoKind.Other);
        var ok = await TestHttp.PostFormAsync(c, $"/field/diem-ban/{o}/dong-cua", new() { ["Reason"] = "Nghỉ bán", ["PhotoId"] = photo.ToString() });
        Assert.Contains("Đã báo đóng cửa", WebUtility.HtmlDecode(await ok.Content.ReadAsStringAsync()));
        Assert.Equal(1, await app.Db(db => db.OutletChangeRequests.CountAsync(r => r.OutletId == o && r.Kind == ChangeRequestKind.Close)));
    }
}
