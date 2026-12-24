using FieldSalesDms.Web.Domain;
using FieldSalesDms.Web.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace FieldSalesDms.Tests;

[Collection(nameof(AppCollection))]
public class ScopeTests(AppFixture app)
{
    private async Task As(string phone, Func<ScopeService, UserScope, Task> act)
    {
        await using var scope = app.ScopeAs(await app.UserIdAsync(phone));
        var svc = scope.ServiceProvider.GetRequiredService<ScopeService>();
        await act(svc, await svc.CurrentAsync());
    }

    [Fact]
    public Task BR50_rep_scope_is_self() => As("0912000007", async (svc, s) =>
        Assert.Equal("0912000007", (await svc.Users(s).SingleAsync()).UserName));

    [Fact]
    public Task BR51_supervisor_sees_whole_department_and_defaults_to_assigned_branch() => As("0912000006", async (svc, s) =>
    {
        Assert.True(s.AllBranches);
        var branches = await svc.Branches(s).Select(b => b.Id).ToListAsync();
        Assert.Contains(app.BranchAId, branches);
        Assert.Contains(app.BranchBId, branches);
        var users = await svc.Users(s).Select(u => u.UserName).ToListAsync();
        Assert.Contains("0912000007", users);
        Assert.Contains("0912000008", users);
        Assert.True(svc.CanSeeBranch(s, app.BranchBId));
        Assert.Equal([app.BranchAId], s.AssignedBranchIds);
        Assert.Equal(app.BranchAId, s.DefaultBranchId);
        Assert.Equal([app.BranchAId], s.ManagedBranchIds);
    });

    [Fact]
    public Task BR51_supervisor_without_branches_sees_all() => As("0912000002", async (svc, s) =>
    {
        Assert.True(s.AllBranches);
        Assert.Null(s.DefaultBranchId);
        Assert.Null(s.ManagedBranchIds);
        var branches = await svc.Branches(s).Select(b => b.Id).ToListAsync();
        Assert.Contains(app.BranchAId, branches);
        Assert.Contains(app.BranchBId, branches);
    });

    [Fact]
    public Task BR52_admin_sees_all_and_can_edit_catalog() => As("0912000001", (_, s) =>
    {
        Assert.True(s.AllBranches);
        Assert.True(s.CanEditCatalog);
        return Task.CompletedTask;
    });

    [Fact]
    public Task BR53_scope_filter_is_part_of_the_query() => As("0912000007", async (svc, s) =>
    {
        var q = svc.Users(s).Where(u => u.UserName == "0912000008");
        Assert.Contains("UserId", q.ToQueryString());
        Assert.Empty(await q.ToListAsync());
    });

    [Fact]
    public Task BR50_rep_has_no_default_branch_filter_and_stays_on_own_branch() => As("0912000007", (svc, s) =>
    {
        Assert.Null(s.DefaultBranchId);
        Assert.False(svc.CanSeeBranch(s, app.BranchBId));
        return Task.CompletedTask;
    });

    [Fact]
    public Task BR54_analyst_sees_all_but_cannot_edit_catalog() => As("0912000003", (_, s) =>
    {
        Assert.True(s.AllBranches);
        Assert.Throws<ForbiddenException>(s.EnsureCanEditCatalog);
        return Task.CompletedTask;
    });
}

public class BranchFilterTests
{
    private static readonly UserScope Supervisor = new(Guid.NewGuid(), AppRoles.Supervisor, null, null, new HashSet<string>(), [7]);
    private static readonly UserScope Admin = new(Guid.NewGuid(), AppRoles.Admin, null, null, new HashSet<string>());

    private static Microsoft.AspNetCore.Http.HttpRequest Request(string query)
    {
        var ctx = new Microsoft.AspNetCore.Http.DefaultHttpContext();
        ctx.Request.QueryString = new(query);
        return ctx.Request;
    }

    [Fact]
    public void BR51_branch_filter_defaults_to_assigned_branch_when_not_chosen() =>
        Assert.Equal(7, BranchFilter.Resolve(Request(""), "ph", null, Supervisor));

    [Fact]
    public void BR51_choosing_all_branches_keeps_whole_department() =>
        Assert.Null(BranchFilter.Resolve(Request("?ph="), "ph", null, Supervisor));

    [Fact]
    public void BR51_explicit_branch_wins_over_default() =>
        Assert.Equal(9, BranchFilter.Resolve(Request("?ph=9"), "ph", 9, Supervisor));

    [Fact]
    public void BR52_admin_has_no_default_branch() =>
        Assert.Null(BranchFilter.Resolve(Request(""), "ph", null, Admin));

    [Fact]
    public void BR51_supervisor_with_several_branches_starts_on_whole_department() =>
        Assert.Null(BranchFilter.Resolve(Request(""), "ph", null, Supervisor with { AssignedBranchIds = [7, 8] }));
}
