using FieldSalesDms.Tests.M4;
using FieldSalesDms.Tests.M7;
using FieldSalesDms.Web.Domain;
using FieldSalesDms.Web.Jobs;
using Microsoft.EntityFrameworkCore;
using static FieldSalesDms.Tests.M6b.M6bKit;

namespace FieldSalesDms.Tests.M6b;

/// <summary>MonthSessionJob lúc 00:00 giờ Việt Nam (BR-172). Năm 2049.</summary>
[Collection(nameof(AppCollection))]
public class MonthSessionJobTests(AppFixture app)
{
    private const int Y = 2049;

    private Task<JobRunStatus> RunAsync(DateOnly day) => app.SystemAsync<JobRunner, JobRunStatus>(r => r.RunAsync("MonthSessionJob", day, default));

    [Fact]
    public async Task BR172_job_at_midnight_vn_opens_new_session_and_closes_old()
    {
        await app.AddSessionAsync(Y, 11, SessionStatus.Open);
        await app.AddSessionAsync(Y, 12, SessionStatus.Preparing, publishedAtUtc: Vn(Y, 11, 25));
        var sc = await StockScenario.CreateAsync(app, Y, 11, count: false);
        using var _ = app.Clock.Freeze(new DateTime(Y, 11, 30, 17, 0, 30, DateTimeKind.Utc));
        Assert.Equal(JobRunStatus.Finished, await RunAsync(new DateOnly(Y, 12, 1)));
        Assert.Equal(SessionStatus.Open, (await app.SessionAsync(Y, 12))!.Status);
        Assert.Equal(SessionStatus.Closing, (await app.SessionAsync(Y, 11))!.Status);
        var o = (await sc.OpeningAsync())!;
        Assert.Equal((180, true), (o.Qty, o.IsProvisional));
    }

    [Fact]
    public async Task BR172_job_is_idempotent()
    {
        using var _ = app.Clock.Freeze(Vn(Y, 3, 1, 0, 5));
        Assert.Equal(JobRunStatus.Finished, await RunAsync(new DateOnly(Y, 3, 1)));
        var first = (await app.SessionAsync(Y, 3))!;
        Assert.Equal(JobRunStatus.Finished, await RunAsync(new DateOnly(Y, 3, 1)));
        var again = (await app.SessionAsync(Y, 3))!;
        Assert.Equal((first.Id, first.Status, first.OpenedAtUtc), (again.Id, again.Status, again.OpenedAtUtc));
        Assert.Equal(1, await app.Db(db => db.MonthSessions.CountAsync(s => s.Year == Y && s.Month == 3)));
    }

    [Fact]
    public async Task BR172_job_refreshes_directive_actuals_daily()
    {
        var id = await app.AddSessionAsync(Y, 5, SessionStatus.Open);
        await app.Db(db =>
        {
            db.SessionDirectives.Add(new SessionDirective { SessionId = id, Order = 1, Text = "Nhận hàng", OwnerRole = AppRoles.Admin, Metric = "ReceivedQty", TargetValue = 100 });
            return db.SaveChangesAsync();
        });
        var rep = await app.NewRepAsync();
        var p = (await app.NewProductAsync()).Id;
        await app.InsertReceiptAsync(rep, new DateOnly(Y, 5, 6), p, qty: 70);
        using (app.Clock.Freeze(Vn(Y, 5, 8, 0, 5))) await RunAsync(new DateOnly(Y, 5, 8));
        Assert.Equal(70m, (await app.SessionAsync(Y, 5))!.Directives.Single().ActualValue);
        await app.InsertReceiptAsync(rep, new DateOnly(Y, 5, 8), p, qty: 40);
        using (app.Clock.Freeze(Vn(Y, 5, 9, 0, 5))) await RunAsync(new DateOnly(Y, 5, 9));
        Assert.Equal(110m, (await app.SessionAsync(Y, 5))!.Directives.Single().ActualValue);
    }
}
