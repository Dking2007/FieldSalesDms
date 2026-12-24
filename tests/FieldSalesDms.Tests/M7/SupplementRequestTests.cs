using FieldSalesDms.Tests.M4;
using FieldSalesDms.Web.Domain;
using FieldSalesDms.Web.Jobs;
using FieldSalesDms.Web.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using static FieldSalesDms.Tests.M7.M7Kit;

namespace FieldSalesDms.Tests.M7;

/// <summary>Yêu cầu bổ sung (BR-71, BR-148): tạo hàng loạt, chuyên viên bổ sung đúng phần, đóng, trả lại, quá hạn. Năm 2032, tháng 7 trở đi (tháng 1–10 dành cho MonthLockTests).</summary>
[Collection(nameof(AppCollection))]
public class SupplementRequestTests(AppFixture app)
{
    private static readonly DateTime Now = Vn(2032, 11, 15, 9);
    private static DateOnly D(int day, int month = 11) => new(2032, month, day);

    private async Task<(AppUser Rep, int Outlet, int Product)> RepAsync()
    {
        var rep = await app.NewRepAsync();
        return (rep, await app.NewOutletAtAsync(rep.Id), (await app.NewProductAsync()).Id);
    }

    private Task<int> VisitAsync(AppUser rep, int outlet, int product, DateOnly day) =>
        app.InsertVisitAsync(rep.Id, outlet, lines: [(product, 30)], visitedAtUtc: Vn(day.Year, day.Month, day.Day));

    private async Task<IReadOnlyList<SupplementRequest>> RequestAsync(params ComplianceItemRef[] items) => await RequestDueAsync(null, items);

    private async Task<IReadOnlyList<SupplementRequest>> RequestDueAsync(DateOnly? due, params ComplianceItemRef[] items)
    {
        using var _ = app.Clock.Freeze(Now);
        return await app.AsUser<ComplianceService, IReadOnlyList<SupplementRequest>>(await app.UserIdAsync(Analyst), (c, s) => c.CreateRequestsAsync(s, items, null, due));
    }

    private async Task<string?> RespondAsync(AppUser rep, int id, SupplementResponse r)
    {
        using var _ = app.Clock.Freeze(Now);
        return await app.AsUser<ComplianceService, string?>(rep.Id, (c, s) => c.RespondAsync(s, id, r));
    }

    private Task<T> AsAnalyst<T>(Func<ComplianceService, UserScope, Task<T>> act) => AsAnalystAt(Now, act);

    private async Task<T> AsAnalystAt<T>(DateTime at, Func<ComplianceService, UserScope, Task<T>> act)
    {
        using var _ = app.Clock.Freeze(at);
        return await app.AsUser(await app.UserIdAsync(Analyst), act);
    }

    private static ComplianceItemRef Photo(AppUser rep, int visitId) => new(ComplianceIssue.MissingPhoto, rep.Id, "Visit", visitId.ToString());

    [Fact]
    public async Task BR71_bulk_create_skips_items_with_open_request()
    {
        var (rep, o, p) = await RepAsync();
        var v = new[] { await VisitAsync(rep, o, p, D(10)), await VisitAsync(rep, o, p, D(11)), await VisitAsync(rep, o, p, D(12)) };
        Assert.Single(await RequestAsync(Photo(rep, v[0])));

        var made = await RequestAsync(v.Select(x => Photo(rep, x)).ToArray());
        Assert.Equal(2, made.Count);
        Assert.All(made, r => Assert.Equal((SupplementStatus.Open, D(18), "Chụp bổ sung ảnh xác nhận tại điểm bán."), (r.Status, r.DueDate, r.Message)));
        Assert.Contains(made, r => r.Subject == "Phiếu đơn Tạp hóa Hòa · 11/11");
        Assert.Empty(await RequestAsync(v.Select(x => Photo(rep, x)).ToArray()));

        // Dòng hồ sơ thiếu biết yêu cầu đang mở
        var items = await AsAnalyst((c, s) => c.ScanAsync(s, new ComplianceQuery(D(1), D(14), RepId: rep.Id, Issue: ComplianceIssue.MissingPhoto)));
        Assert.All(items, i => Assert.NotNull(i.OpenRequestId));
    }

    [Fact]
    public async Task BR71_rep_adds_photo_on_closed_day_but_cannot_change_lines()
    {
        var (rep, o, p) = await RepAsync();
        var visit = await VisitAsync(rep, o, p, new DateOnly(2032, 12, 10));
        var other = await VisitAsync(rep, o, p, new DateOnly(2032, 12, 11));
        await app.CloseDayAsync(rep.Id, new DateOnly(2032, 12, 10));
        var reqs = await RequestAsync(Photo(rep, visit), Photo(rep, other));
        var (first, second) = (reqs.Single(r => r.EntityId == visit.ToString()), reqs.Single(r => r.EntityId == other.ToString()));

        var photo = await app.VisitPhotoAsync(rep.Id);
        Assert.Null(await RespondAsync(rep, first.Id, new SupplementResponse(PhotoId: photo)));
        var saved = await app.Db(db => db.Visits.Where(v => v.Id == visit).Select(v => new { v.PhotoId, Qty = v.Lines.Sum(l => l.Quantity) }).SingleAsync());
        Assert.Equal((photo, 30), (saved.PhotoId, saved.Qty));
        Assert.Equal(SupplementStatus.Responded, await app.Db(db => db.SupplementRequests.Where(r => r.Id == first.Id).Select(r => r.Status).SingleAsync()));
        var key = Visit.Key(await app.Db(db => db.Visits.Where(v => v.Id == visit).Select(v => v.ClientId).SingleAsync()));
        Assert.True(await app.Db(db => db.AuditLogs.AnyAsync(l => l.Entity == "Visit" && l.Key == key && l.Reason == ComplianceService.RespondedReason)));

        // Sửa số lượng vẫn bị chặn với chuyên viên (BR-41)
        using (app.Clock.Freeze(Now))
        {
            var edit = await app.AsUser<VisitService, VisitSaveResult>(rep.Id, (v, s) => v.UpdateAsync(s, visit, M4Data.Sold(o, photo, (p, 20))));
            Assert.NotEqual(SaveOutcome.Updated, edit.Outcome);
        }
        Assert.Equal(30, await app.Db(db => db.VisitLines.Where(l => l.VisitId == visit).SumAsync(l => l.Quantity)));

        // Tháng đã chốt sổ thì không bổ sung được nữa (BR-75)
        await using var _ = await app.CloseMonthAsync(2032, 12);
        var photo2 = await app.VisitPhotoAsync(rep.Id);
        await Assert.ThrowsAsync<MonthLockedException>(() => RespondAsync(rep, second.Id, new SupplementResponse(PhotoId: photo2)));
        Assert.Null(await app.Db(db => db.Visits.Where(v => v.Id == other).Select(v => v.PhotoId).SingleAsync()));
    }

    [Fact]
    public async Task BR71_response_kind_must_match_request()
    {
        var (rep, o, p) = await RepAsync();
        var visit = await VisitAsync(rep, o, p, D(9));
        var req = Assert.Single(await RequestAsync(new ComplianceItemRef(ComplianceIssue.LocationUnexplained, rep.Id, "Visit", visit.ToString())));

        Assert.Equal("Yêu cầu này cần ghi giải trình.", await RespondAsync(rep, req.Id, new SupplementResponse(PhotoId: await app.VisitPhotoAsync(rep.Id))));
        Assert.Null(await RespondAsync(rep, req.Id, new SupplementResponse(Explanation: "Chủ hẹn gặp ở chợ")));
        Assert.Equal("Chủ hẹn gặp ở chợ", await app.Db(db => db.Visits.Where(v => v.Id == visit).Select(v => v.Explanation).SingleAsync()));
    }

    [Fact]
    public async Task BR71_rep_signs_missing_day_close()
    {
        var (rep, o, p) = await RepAsync();
        await VisitAsync(rep, o, p, D(5));
        var req = Assert.Single(await RequestAsync(new ComplianceItemRef(ComplianceIssue.DayNotClosed, rep.Id, "DayClose", "2032-11-05")));

        Assert.Equal("Yêu cầu này cần ký tay.", await RespondAsync(rep, req.Id, new SupplementResponse(Note: "Đã ký")));
        Assert.Null(await RespondAsync(rep, req.Id, new SupplementResponse(SignaturePng: "data:image/png;base64," + Convert.ToBase64String(TestImages.Png(200, 80)))));
        var close = await app.Db(db => db.DayCloses.SingleAsync(c => c.RepId == rep.Id && c.BusinessDate == D(5)));
        Assert.True(close.IsLate);
        Assert.NotNull(close.SignaturePhotoId);
    }

    [Fact]
    public async Task BR71_rep_cannot_respond_to_other_reps_request()
    {
        var (rep, o, p) = await RepAsync();
        var other = await app.NewRepAsync();
        var req = Assert.Single(await RequestAsync(Photo(rep, await VisitAsync(rep, o, p, D(9)))));
        await Assert.ThrowsAsync<ForbiddenException>(() => RespondAsync(other, req.Id, new SupplementResponse(PhotoId: Guid.NewGuid())));
    }

    [Fact]
    public async Task BR71_close_and_return_flow()
    {
        var (rep, o, p) = await RepAsync();
        var req = Assert.Single(await RequestAsync(Photo(rep, await VisitAsync(rep, o, p, D(9)))));
        Assert.Equal(ComplianceService.OnlyRespondedCanReturn, await AsAnalyst((c, s) => c.ReturnAsync(s, req.Id, "Ảnh vẫn mờ")));
        Assert.Null(await RespondAsync(rep, req.Id, new SupplementResponse(PhotoId: await app.VisitPhotoAsync(rep.Id))));

        Assert.Equal(ComplianceService.NeedReturnNote, await AsAnalyst((c, s) => c.ReturnAsync(s, req.Id, " ")));
        var later = Vn(2032, 11, 20, 9);
        Assert.Null(await AsAnalystAt(later, (c, s) => c.ReturnAsync(s, req.Id, "Ảnh vẫn mờ")));
        var back = await app.Db(db => db.SupplementRequests.SingleAsync(r => r.Id == req.Id));
        Assert.Equal((SupplementStatus.Returned, "Ảnh vẫn mờ", D(23)), (back.Status, back.ReturnNote, back.DueDate));
        Assert.False(back.IsOverdue(D(23)));
        Assert.True(back.IsOverdue(D(24)));

        Assert.Null(await RespondAsync(rep, req.Id, new SupplementResponse(PhotoId: await app.VisitPhotoAsync(rep.Id))));
        Assert.Null(await AsAnalyst((c, s) => c.CloseAsync(s, req.Id)));
        Assert.Equal(SupplementStatus.Closed, await app.Db(db => db.SupplementRequests.Where(r => r.Id == req.Id).Select(r => r.Status).SingleAsync()));
        Assert.Equal(ComplianceService.AlreadyClosed, await AsAnalyst((c, s) => c.CloseAsync(s, req.Id)));
    }

    [Fact]
    public async Task BR71_supervisor_cannot_create_requests_by_default()
    {
        var (rep, o, p) = await RepAsync();
        var visit = await VisitAsync(rep, o, p, D(9));
        var sup = await app.UserIdAsync(Supervisor);
        await Assert.ThrowsAsync<ForbiddenException>(() =>
            app.AsUser<ComplianceService, IReadOnlyList<SupplementRequest>>(sup, (c, s) => c.CreateRequestsAsync(s, [Photo(rep, visit)])));
    }

    [Fact]
    public async Task BR148_escalate_after_due_plus_3_days()
    {
        var rep = await app.NewRepAsync(await app.NewBranchAsync()); // phân hiệu riêng: Giám sát chỉ thấy yêu cầu của test này
        var (o, p) = (await app.NewOutletAtAsync(rep.Id), (await app.NewProductAsync()).Id);
        var visit = await VisitAsync(rep, o, p, D(1, 11));
        SupplementRequest req;
        using (app.Clock.Freeze(Vn(2032, 11, 5, 9)))
            req = Assert.Single(await app.AsUser<ComplianceService, IReadOnlyList<SupplementRequest>>(await app.UserIdAsync(Analyst),
                (c, s) => c.CreateRequestsAsync(s, [Photo(rep, visit)], null, D(10))));

        async Task RunJobAsync(DateOnly day)
        {
            using var _ = app.Clock.Freeze(Vn(day.Year, day.Month, day.Day, 1, 30));
            await using var scope = app.Factory.Services.CreateAsyncScope();
            await new ComplianceJob(scope.ServiceProvider.GetRequiredService<ComplianceService>(), NullLogger<ComplianceJob>.Instance).RunAsync(day, default);
        }
        Task<DateTime?> EscalatedAsync() => app.Db(db => db.SupplementRequests.Where(r => r.Id == req.Id).Select(r => r.EscalatedAtUtc).SingleAsync());

        await RunJobAsync(D(13));
        Assert.Null(await EscalatedAsync());
        await RunJobAsync(D(14));
        var first = await EscalatedAsync();
        Assert.NotNull(first);
        await RunJobAsync(D(15));
        Assert.Equal(first, await EscalatedAsync());

        // Giám sát thấy trong Việc cần làm
        var sup = await app.NewSupervisorAsync(rep.BranchId!.Value);
        var todo = await app.AsUser<TodoService, IReadOnlyList<TodoGroup>>(sup.Id, (t, _) => t.ForSupervisorAsync());
        var g = Assert.Single(todo, x => x.Kind == TodoKind.OverdueSupplements);
        Assert.Contains(g.Top, i => i.Title == rep.FullName);
    }
}
