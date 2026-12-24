using FieldSalesDms.Web.Domain;
using FieldSalesDms.Web.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using static FieldSalesDms.Tests.M4.M4Data;

namespace FieldSalesDms.Tests.M5;

/// <summary>Phạm vi hệ thống cho job đêm (UserScope.System, quy ước chung §2) và điểm đã gộp (BR-57).</summary>
[Collection(nameof(AppCollection))]
public class ScopeSystemTests(AppFixture app)
{
    [Fact]
    public async Task BR53_system_scope_sees_all_branches_and_needs_no_user()
    {
        var (_, communeA) = await app.NewAreaAsync(app.BranchAId);
        var (_, communeB) = await app.NewAreaAsync(app.BranchBId);
        var rep = await app.NewRepAsync();
        var a = await app.NewOutletAtAsync(rep.Id, communeA);
        var b = await app.NewOutletAtAsync(rep.Id, communeB);

        using var scope = app.Factory.Services.CreateScope(); // không có người đăng nhập
        var svc = scope.ServiceProvider.GetRequiredService<ScopeService>();
        await Assert.ThrowsAsync<ForbiddenException>(svc.CurrentAsync);
        var seen = await svc.Outlets(UserScope.System).Where(o => o.Id == a || o.Id == b).CountAsync();
        Assert.Equal(2, seen);
        Assert.False(UserScope.System.IsRep);
        Assert.True(UserScope.System.IsSystem);
    }

    [Fact]
    public async Task BR51_supervisor_of_branch_A_sees_branch_B_outlet_but_rep_does_not()
    {
        var (_, communeB) = await app.NewAreaAsync(app.BranchBId);
        var rep = await app.NewRepAsync(app.BranchBId);
        var b = await app.NewOutletAtAsync(rep.Id, communeB);
        var sup = await app.NewSupervisorAsync(app.BranchAId);
        Assert.True(await app.AsUser<ScopeService, bool>(sup.Id, (svc, s) => svc.Outlets(s).AnyAsync(o => o.Id == b)));
        var repA = await app.NewRepAsync(app.BranchAId);
        Assert.False(await app.AsUser<ScopeService, bool>(repA.Id, (svc, s) => svc.Outlets(s).AnyAsync(o => o.Id == b)));
    }

    [Fact]
    public async Task BR57_scope_outlets_excludes_merged()
    {
        var rep = await app.NewRepAsync();
        var keep = await app.NewOutletAtAsync(rep.Id);
        var merged = await app.NewOutletAtAsync(rep.Id);
        await app.Db(db => db.Outlets.Where(o => o.Id == merged).ExecuteUpdateAsync(x => x.SetProperty(o => o.MergedIntoId, keep)));
        var ids = await app.AsUser<ScopeService, List<int>>(rep.Id, (svc, s) => svc.Outlets(s).Select(o => o.Id).ToListAsync());
        Assert.Contains(keep, ids);
        Assert.DoesNotContain(merged, ids);
        using var scope = app.Factory.Services.CreateScope();
        Assert.False(await scope.ServiceProvider.GetRequiredService<ScopeService>().Outlets(UserScope.System).AnyAsync(o => o.Id == merged));
    }
}
