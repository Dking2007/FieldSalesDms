using FieldSalesDms.Tests.M4;
using FieldSalesDms.Web.Domain;
using Microsoft.EntityFrameworkCore;

namespace FieldSalesDms.Tests.M5;

/// <summary>Bảng mới của M5: thông báo, thói quen mua, lịch sử giai đoạn.</summary>
[Collection(nameof(AppCollection))]
public class SchemaTests(AppFixture app)
{
    [Fact]
    public async Task Schema_m5_tables_exist_and_round_trip()
    {
        var rep = await app.NewRepAsync();
        var outlet = await app.NewOutletAtAsync(rep.Id);
        var b2 = await app.NewBranchAsync();
        var id = await app.NewAnnouncementAsync("Lịch nghỉ Tết " + TestData.Unique(), branchIds: [app.BranchAId, b2], status: AnnouncementStatus.Draft);
        await app.Db(db =>
        {
            db.OutletHabits.Add(new OutletHabit { OutletId = outlet, ProductMix = "[{\"productId\":1,\"pct\":60}]", UsualQuantities = "[]", SuccessRate90d = 75.5m, PreferredDaypart = Daypart.Morning, ComputedAtUtc = DateTime.UtcNow });
            db.OutletStageHistories.Add(new OutletStageHistory { OutletId = outlet, FromStage = LifecycleStage.Active, ToStage = LifecycleStage.AtRisk, ChangedAtUtc = DateTime.UtcNow, Reason = "Chạy đêm" });
            db.HabitSignals.Add(new HabitSignal { OutletId = outlet, Kind = HabitSignalKind.CycleStretch, OpenedOn = new(2026, 12, 15), Detail = "{\"days\":30}" });
            return db.SaveChangesAsync();
        });

        var a = await app.Db(db => db.Announcements.Include(x => x.Branches).SingleAsync(x => x.Id == id));
        Assert.Equal(2, a.Branches.Count);
        Assert.Equal(AnnouncementStatus.Draft, a.Status);
        var habit = await app.Db(db => db.OutletHabits.SingleAsync(h => h.OutletId == outlet));
        Assert.Contains("\"pct\": 60", habit.ProductMix); // jsonb chuẩn hóa khoảng trắng
        Assert.Equal(75.5m, habit.SuccessRate90d);
        Assert.Equal(LifecycleStage.AtRisk, (await app.Db(db => db.OutletStageHistories.SingleAsync(h => h.OutletId == outlet))).ToStage);
        var o = await app.Db(db => db.Outlets.SingleAsync(x => x.Id == outlet));
        Assert.False(o.HasCurrentNewProduct);
        Assert.Equal(0, o.UnsoldVisitCount);
    }

    [Fact]
    public async Task BR82_announcement_read_is_unique_per_user()
    {
        var rep = await app.NewRepAsync();
        var id = await app.NewAnnouncementAsync("Tin " + TestData.Unique(), branchIds: [await app.NewBranchAsync()]);
        await Assert.ThrowsAsync<DbUpdateException>(() => app.Db(db =>
        {
            db.AnnouncementReads.Add(new AnnouncementRead { AnnouncementId = id, UserId = rep.Id, ViewedAtUtc = DateTime.UtcNow });
            db.AnnouncementReads.Add(new AnnouncementRead { AnnouncementId = id, UserId = rep.Id, ViewedAtUtc = DateTime.UtcNow });
            return db.SaveChangesAsync();
        }));
    }

    [Fact]
    public async Task BR61_announcement_changes_are_audited()
    {
        var title = "Tin công ty " + TestData.Unique();
        var id = await app.NewAnnouncementAsync(title, branchIds: [await app.NewBranchAsync()], status: AnnouncementStatus.Draft);
        await app.Db(async db =>
        {
            var a = await db.Announcements.SingleAsync(x => x.Id == id);
            a.Title = title + " (sửa)";
            return await db.SaveChangesAsync();
        });
        var logs = await app.Db(db => db.AuditLogs.Where(l => l.Entity == nameof(Announcement) && l.Action == AuditAction.Update).OrderByDescending(l => l.Id).Take(20).ToListAsync());
        Assert.Contains(logs, l => l.NewValues!.Contains("(sửa)"));
    }
}
