using FieldSalesDms.Web.Domain;
using FieldSalesDms.Web.Services;
using Microsoft.Extensions.DependencyInjection;

namespace FieldSalesDms.Tests.M6;

/// <summary>Quyền xem điểm KPI, hồ sơ, hành trình (BR-118, 126, 213). Mặc định theo bảng BR-213, thêm trường hợp "bật quyền thì xem được".</summary>
[Collection(nameof(AppCollection))]
public class KpiAccessTests(AppFixture app)
{
    private async Task<T> AsAsync<T>(Guid userId, Func<KpiAccess, UserScope, Task<T>> act)
    {
        await using var scope = app.Factory.Services.CreateAsyncScope();
        var s = await scope.ServiceProvider.GetRequiredService<ScopeService>().ForUserAsync(userId);
        return await act(scope.ServiceProvider.GetRequiredService<KpiAccess>(), s);
    }

    private async Task GrantAsync(Guid userId, string perm, DateOnly? expiresOn)
    {
        var admin = await app.UserIdAsync("0912000001");
        await KpiScenario.Db(app, async db =>
        {
            db.UserPermissions.Add(new UserPermission { UserId = userId, Permission = perm, Granted = true, ExpiresOn = expiresOn, Reason = "Thử", CreatedAtUtc = DateTime.UtcNow, CreatedById = admin });
            await db.SaveChangesAsync();
            return 0;
        });
    }

    private DateOnly Today => app.Clock.BusinessDate(app.Clock.UtcNow);

    [Fact]
    public async Task BR118_only_admin_sees_scores_by_default()
    {
        var b = await app.NewBranchAsync();
        var rep = await app.NewRepAsync(b);
        var sup = await app.NewSupervisorAsync(b);
        Assert.True(await AsAsync(await app.UserIdAsync("0912000001"), (a, s) => a.CanViewScoresAsync(s, rep.Id)));
        Assert.False(await AsAsync(sup.Id, (a, s) => a.CanViewScoresAsync(s, rep.Id)));
        Assert.True(await AsAsync(await app.UserIdAsync("0912000001"), (a, s) => Task.FromResult(a.CanEditKpiSettings(s))));
        Assert.False(await AsAsync(sup.Id, (a, s) => Task.FromResult(a.CanEditKpiSettings(s))));
    }

    [Fact]
    public async Task BR118_supervisor_sees_scores_when_kpi_view_granted()
    {
        var b = await app.NewBranchAsync();
        var rep = await app.NewRepAsync(b);
        var other = await app.NewRepAsync(await app.NewBranchAsync());
        var sup = await app.NewSupervisorAsync(b);
        await GrantAsync(sup.Id, Perm.KpiView, null);
        Assert.True(await AsAsync(sup.Id, (a, s) => a.CanViewScoresAsync(s, rep.Id)));
        Assert.True(await AsAsync(sup.Id, (a, s) => a.CanViewScoresAsync(s, other.Id))); // Giám sát xem cả phòng (BR-51)
        Assert.False(await AsAsync(sup.Id, (a, s) => Task.FromResult(a.CanEditKpiSettings(s))));
    }

    [Fact]
    public async Task BR118_analyst_and_rep_never_see_scores()
    {
        var rep = await app.NewRepAsync();
        var analyst = await app.NewUserAsync(AppRoles.Analyst);
        Assert.False(await AsAsync(analyst.Id, (a, s) => a.CanViewScoresAsync(s, rep.Id)));
        Assert.False(await AsAsync(rep.Id, (a, s) => a.CanViewScoresAsync(s, rep.Id)));
        Assert.False(await AsAsync(rep.Id, (a, s) => a.CanViewRepProfileAsync(s, rep.Id)));
    }

    [Fact]
    public async Task BR51_BR126_supervisor_sees_travel_of_whole_department_but_not_without_permission()
    {
        var b = await app.NewBranchAsync();
        var mine = await app.NewRepAsync(b);
        var other = await app.NewRepAsync(await app.NewBranchAsync());
        var sup = await app.NewSupervisorAsync(b);
        Assert.True(await AsAsync(sup.Id, (a, s) => a.CanViewTravelAsync(s, mine.Id)));
        Assert.True(await AsAsync(sup.Id, (a, s) => a.CanViewTravelAsync(s, other.Id)));
        Assert.True(await AsAsync(sup.Id, (a, s) => a.CanViewRepProfileAsync(s, mine.Id)));
        Assert.True(await AsAsync(sup.Id, (a, s) => a.CanViewRepProfileAsync(s, other.Id)));
        Assert.True(await AsAsync(sup.Id, (a, s) => Task.FromResult(a.CanViewLiveMap(s))));
        // Phạm vi rộng ra nhưng quyền không nới: bớt travel.view thì không xem hành trình ai cả (BR-126, BR-213)
        await app.GrantAsync(sup.Id, Perm.TravelView, granted: false);
        Assert.False(await AsAsync(sup.Id, (a, s) => a.CanViewTravelAsync(s, other.Id)));
        Assert.False(await AsAsync(sup.Id, (a, s) => a.CanViewTravelAsync(s, mine.Id)));
    }

    [Fact]
    public async Task BR126_analyst_never_sees_travel()
    {
        var rep = await app.NewRepAsync();
        var analyst = await app.NewUserAsync(AppRoles.Analyst);
        Assert.False(await AsAsync(analyst.Id, (a, s) => a.CanViewTravelAsync(s, rep.Id)));
        Assert.False(await AsAsync(analyst.Id, (a, s) => a.CanViewRepProfileAsync(s, rep.Id)));
        Assert.False(await AsAsync(analyst.Id, (a, s) => Task.FromResult(a.CanViewLiveMap(s))));
    }

    [Fact]
    public async Task BR213_analyst_with_expiring_travel_grant_sees_travel_until_expiry()
    {
        var rep = await app.NewRepAsync();
        var analyst = await app.NewUserAsync(AppRoles.Analyst);
        await GrantAsync(analyst.Id, Perm.TravelView, Today.AddDays(3));
        Assert.True(await AsAsync(analyst.Id, (a, s) => a.CanViewTravelAsync(s, rep.Id)));
        using (app.Clock.Freeze(app.Clock.StartOfDayUtc(Today.AddDays(4)).AddHours(3)))
            Assert.False(await AsAsync(analyst.Id, (a, s) => a.CanViewTravelAsync(s, rep.Id)));
    }
}
