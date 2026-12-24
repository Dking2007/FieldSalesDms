using FieldSalesDms.Tests.M4;
using FieldSalesDms.Web.Domain;
using FieldSalesDms.Web.Services;
using Microsoft.EntityFrameworkCore;
using static FieldSalesDms.Tests.M4.M4Data;

namespace FieldSalesDms.Tests.M5;

/// <summary>Thông báo (BR-80..82) gọi thẳng AnnouncementService. Thông báo bắt buộc luôn gửi phân hiệu mới để không chặn test khác.</summary>
[Collection(nameof(AppCollection))]
public class AnnouncementTests(AppFixture app)
{
    private Task<T> AsRep<T>(AppUser rep, Func<AnnouncementService, UserScope, Task<T>> act) => app.AsUser(rep.Id, act);

    private async Task<(int A, int B, AppUser RepA, AppUser RepB)> TwoBranches()
    {
        var a = await app.NewBranchAsync();
        var b = await app.NewBranchAsync();
        return (a, b, await app.NewRepAsync(a), await app.NewRepAsync(b));
    }

    [Fact]
    public async Task BR80_empty_target_means_whole_department()
    {
        var (_, _, repA, repB) = await TwoBranches();
        var id = await app.NewAnnouncementAsync("Toàn phòng " + TestData.Unique());
        Assert.Contains(await AsRep(repA, (svc, s) => svc.ListForRepAsync(s)), n => n.Id == id);
        Assert.Contains(await AsRep(repB, (svc, s) => svc.ListForRepAsync(s)), n => n.Id == id);
    }

    [Fact]
    public async Task BR80_branch_target_hides_notice_from_other_branch()
    {
        var (a, _, repA, repB) = await TwoBranches();
        var id = await app.NewAnnouncementAsync("Riêng A " + TestData.Unique(), branchIds: [a]);
        Assert.Contains(await AsRep(repA, (svc, s) => svc.ListForRepAsync(s)), n => n.Id == id);
        Assert.DoesNotContain(await AsRep(repB, (svc, s) => svc.ListForRepAsync(s)), n => n.Id == id);
        Assert.Null(await AsRep(repB, (svc, s) => svc.GetForRepAsync(s, id)));
    }

    [Fact]
    public async Task BR81_pending_ack_only_for_target_branch_and_unexpired()
    {
        var (a, _, repA, repB) = await TwoBranches();
        using (app.Clock.Freeze(Now))
        {
            var id = await app.NewAnnouncementAsync("Bắt buộc " + TestData.Unique(), branchIds: [a], requireAck: true, expiresAtUtc: Now.AddDays(1));
            Assert.Equal(id, Assert.Single(await AsRep(repA, (svc, s) => svc.PendingAckAsync(s))).Id);
            Assert.Empty(await AsRep(repB, (svc, s) => svc.PendingAckAsync(s)));
            Assert.True(await AsRep(repA, (svc, s) => svc.HasPendingAckAsync(s)));
        }
        using (app.Clock.Freeze(Now.AddDays(2)))
        {
            Assert.Empty(await AsRep(repA, (svc, s) => svc.PendingAckAsync(s)));
            Assert.False(await AsRep(repA, (svc, s) => svc.HasPendingAckAsync(s)));
        }
    }

    [Fact]
    public async Task BR81_draft_and_future_publish_do_not_block()
    {
        var (a, _, repA, _) = await TwoBranches();
        using var _ = app.Clock.Freeze(Now);
        var draft = await app.NewAnnouncementAsync("Nháp " + TestData.Unique(), branchIds: [a], requireAck: true, status: AnnouncementStatus.Draft);
        var future = await app.NewAnnouncementAsync("Mai mới hiện " + TestData.Unique(), branchIds: [a], requireAck: true, publishedAtUtc: Now.AddDays(1), expiresAtUtc: Now.AddDays(5));
        Assert.False(await AsRep(repA, (svc, s) => svc.HasPendingAckAsync(s)));
        Assert.DoesNotContain(await AsRep(repA, (svc, s) => svc.ListForRepAsync(s)), n => n.Id == draft || n.Id == future);
    }

    [Fact]
    public async Task BR82_view_then_ack_records_both_times_once()
    {
        var (a, _, repA, _) = await TwoBranches();
        int id;
        using (app.Clock.Freeze(Vn(16, 7, 0))) id = await app.NewAnnouncementAsync("Xem rồi hiểu " + TestData.Unique(), branchIds: [a], requireAck: true);
        using (app.Clock.Freeze(Vn(16, 7, 30))) await AsRep(repA, async (svc, s) => { await svc.MarkViewedAsync(s, id); return 0; });
        using (app.Clock.Freeze(Vn(16, 7, 40))) await AsRep(repA, async (svc, s) => { await svc.MarkViewedAsync(s, id); return 0; });
        using (app.Clock.Freeze(Vn(16, 7, 45))) Assert.Null(await AsRep(repA, (svc, s) => svc.AcknowledgeAsync(s, id)));
        using (app.Clock.Freeze(Vn(16, 7, 50))) Assert.Null(await AsRep(repA, (svc, s) => svc.AcknowledgeAsync(s, id)));

        var read = Assert.Single(await app.Db(db => db.AnnouncementReads.Where(r => r.AnnouncementId == id).ToListAsync()));
        Assert.Equal(Vn(16, 7, 30), read.ViewedAtUtc);
        Assert.Equal(Vn(16, 7, 45), read.AcknowledgedAtUtc);
    }

    [Fact]
    public async Task BR82_list_puts_unviewed_first_and_counts_unviewed()
    {
        var (a, _, repA, _) = await TwoBranches();
        using var _ = app.Clock.Freeze(Now);
        var older = await app.NewAnnouncementAsync("Cũ " + TestData.Unique(), branchIds: [a], publishedAtUtc: Now.AddDays(-3));
        var newer = await app.NewAnnouncementAsync("Mới " + TestData.Unique(), branchIds: [a], publishedAtUtc: Now.AddDays(-1));
        await AsRep(repA, async (svc, s) => { await svc.MarkViewedAsync(s, newer); return 0; });
        var list = (await AsRep(repA, (svc, s) => svc.ListForRepAsync(s))).Where(n => n.Id == older || n.Id == newer).ToList();
        Assert.Equal([older, newer], list.Select(n => n.Id));
        Assert.False(list[0].Viewed);
        Assert.True(list[1].Viewed);
        var unviewedAll = await AsRep(repA, (svc, s) => svc.UnviewedCountAsync(s));
        Assert.True(unviewedAll >= 1);
    }

    [Fact]
    public async Task BR81_other_branch_rep_cannot_acknowledge()
    {
        var (a, _, _, repB) = await TwoBranches();
        var id = await app.NewAnnouncementAsync("Riêng A " + TestData.Unique(), branchIds: [a], requireAck: true);
        Assert.Equal(AnnouncementService.NotFound, await AsRep(repB, (svc, s) => svc.AcknowledgeAsync(s, id)));
        Assert.False(await app.Db(db => db.AnnouncementReads.AnyAsync(r => r.AnnouncementId == id)));
    }
}
