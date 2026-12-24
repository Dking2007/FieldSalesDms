using FieldSalesDms.Web.Data;
using FieldSalesDms.Web.Domain;
using FieldSalesDms.Web.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace FieldSalesDms.Tests.M4;

[Collection(nameof(AppCollection))]
public class SchemaTests(AppFixture app)
{
    private static bool IsUniqueViolation(DbUpdateException e) => e.InnerException is PostgresException { SqlState: "23505" };

    [Fact]
    public async Task BR199_visit_client_id_is_unique_per_rep()
    {
        var (a, b) = (await app.NewRepAsync(), await app.NewRepAsync());
        var (oa, ob) = (await app.NewOutletAtAsync(a.Id), await app.NewOutletAtAsync(b.Id));
        var client = Guid.NewGuid();
        await app.InsertVisitAsync(a.Id, oa, clientId: client);

        var e = await Assert.ThrowsAsync<DbUpdateException>(() => app.InsertVisitAsync(a.Id, oa, clientId: client));
        Assert.True(IsUniqueViolation(e));
        await app.InsertVisitAsync(b.Id, ob, clientId: client); // khác chuyên viên, cùng mã máy: lưu được
    }

    [Fact]
    public async Task BR40_one_day_close_per_rep_per_day()
    {
        var rep = await app.NewRepAsync();
        await app.CloseDayAsync(rep.Id, M4Data.Today);
        var e = await Assert.ThrowsAsync<DbUpdateException>(() => app.CloseDayAsync(rep.Id, M4Data.Today));
        Assert.True(IsUniqueViolation(e));
        await app.CloseDayAsync(rep.Id, M4Data.Today.AddDays(-1));
    }

    [Fact]
    public async Task BR21_on_hand_excludes_cancelled_and_needs_fix_visits()
    {
        var rep = await app.NewRepAsync();
        var prodA = await app.NewProductAsync("Sản phẩm A");
        var outlet = await app.NewOutletAtAsync(rep.Id);
        using (app.Clock.Freeze(M4Data.Now.AddHours(-1))) await app.ReceiveAsync(rep, prodA.Id, 30);

        await app.InsertVisitAsync(rep.Id, outlet, lines: [(prodA.Id, 5)], visitedAtUtc: M4Data.Now);
        await app.InsertVisitAsync(rep.Id, outlet, lines: [(prodA.Id, 7)], visitedAtUtc: M4Data.Now, cancelled: true);
        await app.InsertVisitAsync(rep.Id, outlet, lines: [(prodA.Id, 9)], visitedAtUtc: M4Data.Now, status: VisitStatus.NeedsFix);

        using var scope = app.Factory.Services.CreateScope();
        var stock = scope.ServiceProvider.GetRequiredService<StockService>();
        Assert.Equal(25, (await stock.GetOnHandAsync(rep.Id))[prodA.Id]);
        Assert.Equal(30, (await stock.GetOnHandAsync(rep.Id, M4Data.Now.AddMinutes(-1)))[prodA.Id]);
    }

    [Fact]
    public async Task BR21_flow_sold_column_counts_saved_visits()
    {
        var rep = await app.NewRepAsync();
        var prodA = await app.NewProductAsync("Sản phẩm A");
        var outlet = await app.NewOutletAtAsync(rep.Id);
        using var _ = app.Clock.Freeze(M4Data.Now);
        await app.ReceiveAsync(rep, prodA.Id, 100);
        await app.InsertVisitAsync(rep.Id, outlet, lines: [(prodA.Id, 15)], visitedAtUtc: M4Data.Now);

        await using var scope = app.ScopeAs(await app.UserIdAsync("0912000001"), AppRoles.Admin);
        var sp = scope.ServiceProvider;
        var rows = await sp.GetRequiredService<StockService>().GetFlowAsync(await sp.GetRequiredService<ScopeService>().CurrentAsync(), M4Data.Today, M4Data.Today);
        var row = rows.Single(r => r.RepId == rep.Id && r.ProductId == prodA.Id);
        Assert.Equal((100, 15, 85), (row.Received, row.Sold, row.Current));
    }

    [Fact]
    public async Task BR61_visit_insert_writes_audit_log()
    {
        var rep = await app.NewRepAsync();
        var outlet = await app.NewOutletAtAsync(rep.Id);
        var client = Guid.NewGuid();
        await app.InsertVisitAsync(rep.Id, outlet, clientId: client);
        var key = "PD-" + client.ToString("N")[..8];
        Assert.True(await app.Db(db => db.AuditLogs.AnyAsync(l => l.Entity == "Visit" && l.Key == key && l.Action == AuditAction.Insert)));
    }
}
