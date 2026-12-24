using System.Net;
using FieldSalesDms.Web.Data;
using FieldSalesDms.Web.Domain;
using FieldSalesDms.Web.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace FieldSalesDms.Tests;

/// <summary>Mỗi test dùng phân hiệu riêng vì một xã chỉ thuộc một khu vực trong phân hiệu.</summary>
[Collection(nameof(AppCollection))]
public class SalesAreaTests(AppFixture app)
{
    private const string Supervisor = "0912000002";
    private static readonly DateOnly Dec1 = new(2026, 12, 1);
    private readonly string _u = TestData.Unique();

    private async Task Run(Func<SalesAreaService, UserScope, AppDbContext, Func<string, int>, Task> act, string phone = Supervisor)
    {
        await using var scope = app.ScopeAs(await app.UserIdAsync(phone));
        var sp = scope.ServiceProvider;
        var db = sp.GetRequiredService<AppDbContext>();
        var communes = await db.Communes.ToListAsync();
        await act(sp.GetRequiredService<SalesAreaService>(), await sp.GetRequiredService<ScopeService>().CurrentAsync(), db,
            name => communes.First(c => c.Name == name).Id);
    }

    [Fact]
    public Task BR153_commune_belongs_to_at_most_one_area_in_branch() => Run(async (svc, s, _, id) =>
    {
        var (branch, name) = (await app.NewBranchAsync(), "Vũ Lăng – Vũ Lễ " + _u);
        var first = (await svc.SaveAsync(s, new(null, name, branch, 1, true, [id("Vũ Lễ"), id("Tân Lập")]))).Value;
        var r = await svc.SaveAsync(s, new(null, "Khác " + _u, branch, 2, true, [id("Vũ Lễ")]));
        Assert.Equal($"Xã Vũ Lễ đã thuộc khu vực {name}.", r.Errors["CommuneIds"]);

        // Lưu lại chính nó, bỏ một xã thì xã đó được tự do
        Assert.True((await svc.SaveAsync(s, new(first, name, branch, 1, true, [id("Tân Lập")]))).Ok);
        Assert.True((await svc.SaveAsync(s, new(null, "Khác " + _u, branch, 2, true, [id("Vũ Lễ")]))).Ok);
    });

    [Fact]
    public Task BR153_commune_must_be_in_branch_province() => Run(async (svc, s, _, id) =>
        Assert.Equal("Xã Kim Sơn không thuộc tỉnh của phân hiệu này.",
            (await svc.SaveAsync(s, new(null, "Lạc tỉnh " + _u, app.BranchAId, 1, true, [id("Kim Sơn")]))).Errors["CommuneIds"]));

    [Fact]
    public Task BR153_area_and_primary_rep_of_commune_lookup() => Run(async (svc, s, db, _) =>
    {
        var branch = await app.NewBranchAsync();
        var commune = await app.NewCommuneAsync();
        var rep = await app.NewUserAsync(AppRoles.Rep, branch);
        var area = (await svc.SaveAsync(s, new(null, "KV " + _u, branch, 1, true, [commune]))).Value;
        Assert.Equal(area, (await svc.AreaOfCommuneAsync(commune))!.Id);
        Assert.Null(await svc.PrimaryRepOfCommuneAsync(commune, Dec1));
        Assert.Null(await svc.AssignAsync(s, area, rep.Id, AreaRole.Primary, Dec1));
        Assert.Equal(rep.Id, await svc.PrimaryRepOfCommuneAsync(commune, Dec1));
        Assert.Null(await svc.PrimaryRepOfCommuneAsync(commune, Dec1.AddDays(-1)));
        Assert.Equal(area, (await svc.ActiveAreaOfRepAsync(rep.Id, Dec1))!.SalesAreaId);
    });

    [Fact]
    public Task BR179_one_primary_per_area_and_one_area_per_rep() => Run(async (svc, s, _, id) =>
    {
        var branch = await app.NewBranchAsync();
        var (rep, other) = (await app.NewUserAsync(AppRoles.Rep, branch), await app.NewUserAsync(AppRoles.Rep, branch));
        var a1 = (await svc.SaveAsync(s, new(null, "KV1 " + _u, branch, 1, true, [id("Vũ Lễ")]))).Value;
        var a2 = (await svc.SaveAsync(s, new(null, "KV2 " + _u, branch, 2, true, [id("Hưng Vũ")]))).Value;
        Assert.Null(await svc.AssignAsync(s, a1, rep.Id, AreaRole.Primary, Dec1));
        Assert.Equal("Khu vực này đã có người phụ trách chính.", await svc.AssignAsync(s, a1, other.Id, AreaRole.Primary, Dec1.AddDays(9)));
        Assert.Equal("Chuyên viên này đang phụ trách khu vực khác.", await svc.AssignAsync(s, a2, rep.Id, AreaRole.Primary, Dec1));
        // Giao từ ngày trước đó cũng chồng lên lần giao đang có
        Assert.Equal("Khu vực này đã có người phụ trách chính.", await svc.AssignAsync(s, a1, other.Id, AreaRole.Primary, Dec1.AddDays(-9)));
    });

    [Fact]
    public Task BR180_secondary_requires_setting() => Run(async (svc, s, db, _) =>
    {
        var branch = await app.NewBranchAsync();
        var (rep, helper) = (await app.NewUserAsync(AppRoles.Rep, branch), await app.NewUserAsync(AppRoles.Rep, branch));
        var area = (await svc.SaveAsync(s, new(null, "KV " + _u, branch, 1, true, []))).Value;
        Assert.Null(await svc.AssignAsync(s, area, rep.Id, AreaRole.Primary, Dec1));
        Assert.Equal("Chưa bật cho phép nhiều chuyên viên một khu vực.", await svc.AssignAsync(s, area, helper.Id, AreaRole.Secondary, Dec1));
        var setting = await db.Settings.SingleAsync(x => x.Key == "AllowMultiRepPerArea");
        setting.Value = "true";
        await db.SaveChangesAsync();
        try { Assert.Null(await svc.AssignAsync(s, area, helper.Id, AreaRole.Secondary, Dec1)); }
        finally { setting.Value = "false"; await db.SaveChangesAsync(); }
    });

    [Fact]
    public Task BR216_area_only_for_rep_of_same_branch() => Run(async (svc, s, _, _) =>
    {
        var area = (await svc.SaveAsync(s, new(null, "KV " + _u, await app.NewBranchAsync(), 1, true, []))).Value;
        Assert.Equal("Chỉ giao khu vực cho chuyên viên cùng phân hiệu.", await svc.AssignAsync(s, area, await app.UserIdAsync("0912000008"), AreaRole.Primary, Dec1));
        Assert.Equal("Chọn một chuyên viên đang làm việc.", await svc.AssignAsync(s, area, s.UserId, AreaRole.Primary, Dec1));
    });

    [Fact]
    public async Task BR51_supervisor_a_sees_and_edits_branch_b_areas()
    {
        var name = "KV B " + _u;
        var id = 0;
        await Run(async (svc, s, _, _) => id = (await svc.SaveAsync(s, new(null, name, app.BranchBId, 1, true, []))).Value);
        await Run(async (svc, s, _, _) =>
        {
            Assert.Contains(await svc.ListAsync(s), a => a.Name == name);
            var edited = await svc.SaveAsync(s, new(id, "Sửa " + _u, app.BranchBId, 1, true, []));
            Assert.True(edited.Ok, edited.Error);
        }, "0912000006");
    }

    [Fact]
    public async Task Supervisor_creates_area_through_form_and_assigns_rep()
    {
        var c = await app.ClientAsync(Supervisor);
        var branch = await app.NewBranchAsync();
        var rep = await app.NewUserAsync(AppRoles.Rep, branch);
        int[] ids = [];
        await Run((_, _, _, id) => { ids = [id("Vũ Lễ"), id("Hưng Vũ")]; return Task.CompletedTask; });
        Assert.Contains("Vũ Lễ", await c.GetStringAsync($"/admin/catalog/areas?edit=0&branch={branch}"));

        var token = await TestHttp.TokenAsync(c, "/admin/catalog/areas");
        FormUrlEncodedContent Form(string name) => new(
        [
            new("Input.Name", name), new("Input.BranchId", branch.ToString()), new("Input.SortOrder", "1"), new("Input.IsActive", "true"),
            new("Input.CommuneIds", ids[0].ToString()), new("Input.CommuneIds", ids[1].ToString()), new("__RequestVerificationToken", token),
        ]);
        Assert.Equal(HttpStatusCode.Redirect, (await c.PostAsync("/admin/catalog/areas?handler=Save", Form("Khu " + _u))).StatusCode);
        var html = WebUtility.HtmlDecode(await c.GetStringAsync("/admin/catalog/areas"));
        Assert.Contains("Khu " + _u, html);
        Assert.Contains("2 xã", html);
        var dup = await c.PostAsync("/admin/catalog/areas?handler=Save", Form("Khu 2 " + _u));
        Assert.Contains($"đã thuộc khu vực Khu {_u}.", WebUtility.HtmlDecode(await dup.Content.ReadAsStringAsync()));

        var area = 0;
        await Run(async (_, _, db, _) => area = await db.SalesAreas.Where(a => a.Name == "Khu " + _u).Select(a => a.Id).SingleAsync());
        Assert.Contains("Giao khu vực", WebUtility.HtmlDecode(await c.GetStringAsync($"/admin/catalog/areas?edit={area}")));
        var r = await TestHttp.PostFormAsync(c, "/admin/catalog/areas?handler=Assign",
            new() { ["areaId"] = area.ToString(), ["repId"] = rep.Id.ToString(), ["role"] = "Primary", ["from"] = "2026-12-01" });
        Assert.Equal(HttpStatusCode.Redirect, r.StatusCode);
        Assert.Contains(rep.FullName, WebUtility.HtmlDecode(await c.GetStringAsync("/admin/catalog/areas")));
        var audit = WebUtility.HtmlDecode(await (await app.ClientAsync("0912000001")).GetStringAsync("/admin/audit"));
        Assert.Contains($"Chuyên viên: {rep.FullName}", audit);
        Assert.Contains("<span class=\"muted\">trống</span><span> → </span><span>Hưng Vũ, Vũ Lễ</span>", audit); // cột Xã, phường: cũ → mới (A14, M8)
    }
}
