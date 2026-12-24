using FieldSalesDms.Tests.M4;
using FieldSalesDms.Web.Domain;
using Microsoft.EntityFrameworkCore;

namespace FieldSalesDms.Tests.M6b;

/// <summary>Bảng phiên tháng (BR-171, 172). Phiên khóa theo tháng trong CSDL dùng chung nên mỗi test một tháng riêng của năm 2040.</summary>
[Collection(nameof(AppCollection))]
public class MonthSessionSchemaTests(AppFixture app)
{
    private const int Y = 2040;

    private Task<int> AddSessionAsync(int month, SessionStatus status = SessionStatus.Preparing) => app.Db(async db =>
    {
        var s = new MonthSession { Year = Y, Month = month, Status = status, CreatedAtUtc = DateTime.UtcNow };
        db.MonthSessions.Add(s);
        await db.SaveChangesAsync();
        return s.Id;
    });

    [Fact]
    public async Task BR171_one_session_per_month_unique()
    {
        await AddSessionAsync(1);
        await Assert.ThrowsAsync<DbUpdateException>(() => AddSessionAsync(1));
    }

    [Fact]
    public async Task BR172_directive_order_unique_within_session()
    {
        var id = await AddSessionAsync(2);
        await app.Db(db =>
        {
            db.SessionDirectives.Add(new SessionDirective { SessionId = id, Order = 1, Text = "Giữ điểm sắp mất", OwnerRole = AppRoles.Supervisor, Metric = "Manual" });
            return db.SaveChangesAsync();
        });
        await Assert.ThrowsAsync<DbUpdateException>(() => app.Db(db =>
        {
            db.SessionDirectives.Add(new SessionDirective { SessionId = id, Order = 1, Text = "Trùng thứ tự", OwnerRole = AppRoles.Admin, Metric = "Manual" });
            return db.SaveChangesAsync();
        }));
    }

    [Fact]
    public async Task BR171_session_change_is_audited()
    {
        var id = await AddSessionAsync(3);
        await app.Db(async db =>
        {
            var s = await db.MonthSessions.SingleAsync(x => x.Id == id);
            s.Status = SessionStatus.Open;
            return await db.SaveChangesAsync();
        });
        var logs = await app.Db(db => db.AuditLogs.Where(l => l.Entity == nameof(MonthSession) && l.Key == $"03/{Y}").ToListAsync());
        Assert.Contains(logs, l => l.Action == AuditAction.Insert);
        Assert.Contains(logs, l => l.Action == AuditAction.Update && l.NewValues!.Contains("Open"));
    }

    [Fact]
    public async Task BR173_opening_stock_unique_per_rep_and_product()
    {
        var id = await AddSessionAsync(4);
        var rep = await app.NewRepAsync();
        var p = (await app.NewProductAsync()).Id;
        await app.Db(db =>
        {
            db.SessionOpeningStocks.Add(new SessionOpeningStock { SessionId = id, RepId = rep.Id, ProductId = p, Qty = 10, IsProvisional = true, ComputedAtUtc = DateTime.UtcNow });
            db.SessionAcks.Add(new SessionAck { SessionId = id, RepId = rep.Id, SeenAtUtc = DateTime.UtcNow });
            return db.SaveChangesAsync();
        });
        await Assert.ThrowsAsync<DbUpdateException>(() => app.Db(db =>
        {
            db.SessionOpeningStocks.Add(new SessionOpeningStock { SessionId = id, RepId = rep.Id, ProductId = p, Qty = 5, ComputedAtUtc = DateTime.UtcNow });
            return db.SaveChangesAsync();
        }));
    }
}
