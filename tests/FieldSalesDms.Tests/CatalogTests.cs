using System.Net;
using FieldSalesDms.Web.Data;
using FieldSalesDms.Web.Domain;
using FieldSalesDms.Web.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace FieldSalesDms.Tests;

[Collection(nameof(AppCollection))]
public class CatalogTests(AppFixture app)
{
    private const string Admin = "0912000001", Supervisor = "0912000002", Analyst = "0912000003";
    private readonly string _u = TestData.Unique();

    private async Task As(string phone, Func<CatalogService, UserScope, AppDbContext, Task> act)
    {
        await using var scope = app.ScopeAs(await app.UserIdAsync(phone));
        var sp = scope.ServiceProvider;
        await act(sp.GetRequiredService<CatalogService>(), await sp.GetRequiredService<ScopeService>().CurrentAsync(), sp.GetRequiredService<AppDbContext>());
    }

    private async Task<int> LangSon()
    {
        using var scope = app.Factory.Services.CreateScope();
        return await scope.ServiceProvider.GetRequiredService<AppDbContext>().Provinces.Where(p => p.Name == "Lạng Sơn").Select(p => p.Id).SingleAsync();
    }

    private static async Task<string> Html(HttpClient c, string url) => WebUtility.HtmlDecode(await c.GetStringAsync(url));

    [Fact]
    public Task BR31_default_no_sale_reasons_seeded() => As(Supervisor, async (svc, _, _) =>
    {
        var reasons = await svc.ActiveReasonsAsync();
        Assert.Empty(new[] { "Còn hàng", "Đóng cửa", "Chủ vắng", "Chê giá", "Dùng hàng đối thủ", "Khác" }.Except(reasons.Select(r => r.Name)));
        Assert.True(reasons.Single(r => r.Name == "Khác").RequiresNote);
    });

    [Fact]
    public Task BR58_deactivated_reason_disappears_for_everyone_immediately() => As(Supervisor, async (svc, s, _) =>
    {
        var name = "Lý do thử " + _u;
        var id = (await svc.SaveReasonAsync(s, new(null, name, false, 90, true))).Value;
        Assert.Contains(await svc.ActiveReasonsAsync(), r => r.Name == name);
        Assert.True((await svc.SaveReasonAsync(s, new(id, name, false, 90, false))).Ok);
        await As("0912000004", async (rep, _, _) => Assert.DoesNotContain(await rep.ActiveReasonsAsync(), r => r.Name == name));
    });

    [Fact]
    public async Task BR61_new_catalog_row_audit_key_is_natural_key()
    {
        var (name, province) = ("PH Thử " + _u, await LangSon());
        await As(Supervisor, async (svc, s, db) =>
        {
            Assert.True((await svc.SaveBranchAsync(s, new(null, name, province, true))).Ok);
            var log = await db.AuditLogs.SingleAsync(l => l.Entity == "Branch" && l.Key == name);
            Assert.Equal(AuditAction.Insert, log.Action);
            Assert.Equal(s.UserId, log.UserId);
        });
    }

    [Fact]
    public async Task BR61_audit_page_shows_vietnamese_field_labels()
    {
        var province = await LangSon();
        await As(Supervisor, async (svc, s, _) =>
        {
            var id = (await svc.SaveBranchAsync(s, new(null, "PH Cũ " + _u, province, true))).Value;
            Assert.True((await svc.SaveBranchAsync(s, new(id, "PH Mới " + _u, province, false))).Ok);
        });
        var html = await Html(await app.ClientAsync(Admin), "/admin/audit");
        // A14 (M8) tách cột Trường · Cũ → Mới
        Assert.Contains(">Tên, Đang dùng</small>", html);
        Assert.Contains($"<span class=\"muted\">PH Cũ {_u}; Có</span><span> → </span><span>PH Mới {_u}; Không</span>", html);
        Assert.DoesNotContain("ProvinceId", html);
        Assert.DoesNotContain("UpdatedAtUtc", html);
    }

    [Fact]
    public async Task BR54_analyst_can_view_catalog_but_gets_no_add_button()
    {
        Assert.DoesNotContain("Thêm phân hiệu", await Html(await app.ClientAsync(Analyst), "/admin/catalog/branches"));
        Assert.Contains("Thêm phân hiệu", await Html(await app.ClientAsync(Supervisor), "/admin/catalog/branches"));
    }

    [Fact]
    public async Task BR54_analyst_cannot_post_to_catalog_pages()
    {
        var name = "PH Lậu " + _u;
        var r = await TestHttp.PostFormAsync(await app.ClientAsync(Analyst), "/admin/catalog/branches?handler=Save",
            new() { ["Input.Name"] = name, ["Input.ProvinceId"] = (await LangSon()).ToString(), ["Input.IsActive"] = "true" });
        Assert.Equal(HttpStatusCode.Forbidden, r.StatusCode);
        Assert.Contains("/account/access-denied", r.Headers.GetValues("HX-Redirect").Single());
        await As(Admin, async (_, _, db) => Assert.False(await db.Branches.AnyAsync(b => b.Name == name)));
    }

    [Fact]
    public async Task BR54_analyst_service_call_is_forbidden()
    {
        var province = await LangSon();
        await As(Analyst, (svc, s, _) => Assert.ThrowsAsync<ForbiddenException>(() => svc.SaveBranchAsync(s, new(null, "PH Lậu " + _u, province, true))));
    }

    [Fact]
    public async Task BR213_catalog_edit_permission_controls_button_and_post()
    {
        async Task Set(bool on)
        {
            await using var scope = app.ScopeAs(await app.UserIdAsync(Admin));
            Assert.Null(await scope.ServiceProvider.GetRequiredService<PermissionService>().SetRolePermissionAsync(AppRoles.Supervisor, Perm.CatalogEdit, on, "Thử"));
        }
        var c = await app.ClientAsync(Supervisor);
        await Set(false);
        try
        {
            Assert.DoesNotContain("Thêm phân hiệu", await Html(c, "/admin/catalog/branches"));
            Assert.Equal(HttpStatusCode.Forbidden, (await TestHttp.PostFormAsync(c, "/admin/catalog/notes?handler=Save", new() { ["Input.Text"] = "x" })).StatusCode);
        }
        finally { await Set(true); }
    }

    [Fact]
    public async Task BR51_supervisor_with_assigned_branch_edits_catalog_of_whole_department()
    {
        var province = await LangSon();
        await As("0912000006", async (svc, s, _) =>
        {
            var added = await svc.SaveBranchAsync(s, new(null, "Mới " + _u, province, true));
            Assert.True(added.Ok, added.Error);
        });
    }

    [Fact]
    public async Task Branch_name_must_be_unique()
    {
        var province = await LangSon();
        await As(Supervisor, async (svc, s, _) =>
            Assert.Equal("Đã có phân hiệu tên này.", (await svc.SaveBranchAsync(s, new(null, " phân hiệu lạng sơn thử ", province, true))).Errors["Name"]));
    }

    [Theory]
    [InlineData("branches")]
    [InlineData("reasons")]
    [InlineData("notes")]
    public async Task Catalog_add_row_opens(string page) =>
        Assert.Contains("class=\"editing\"", await Html(await app.ClientAsync(Supervisor), $"/admin/catalog/{page}?edit=0"));

    [Fact]
    public async Task Supervisor_adds_reason_through_form_and_sees_errors_under_field()
    {
        var c = await app.ClientAsync(Supervisor);
        var form = new Dictionary<string, string> { ["Input.Name"] = "Mất điện " + _u, ["Input.SortOrder"] = "50", ["Input.IsActive"] = "true" };
        Assert.Equal(HttpStatusCode.Redirect, (await TestHttp.PostFormAsync(c, "/admin/catalog/reasons?handler=Save", form)).StatusCode);
        var html = await Html(c, "/admin/catalog/reasons");
        Assert.Contains("Mất điện " + _u, html);
        Assert.Contains("Đã lưu lý do.", html);

        var again = await TestHttp.PostFormAsync(c, "/admin/catalog/reasons?handler=Save", form);
        Assert.Contains("Đã có lý do này.", WebUtility.HtmlDecode(await again.Content.ReadAsStringAsync()));
        form["Input.SortOrder"] = "abc";
        var bad = await TestHttp.PostFormAsync(c, "/admin/catalog/reasons?handler=Save", form);
        Assert.Contains("không đúng định dạng.", WebUtility.HtmlDecode(await bad.Content.ReadAsStringAsync()));
    }
}
