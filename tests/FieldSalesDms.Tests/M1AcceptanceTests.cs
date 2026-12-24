using System.Net;
using FieldSalesDms.Web.Services;

namespace FieldSalesDms.Tests;

/// <summary>Nghiệm thu M1 theo docs/roadmap.md.</summary>
[Collection(nameof(AppCollection))]
public class M1AcceptanceTests(AppFixture app)
{
    private const string Admin = "0912000001", Supervisor = "0912000002", SupervisorA = "0912000006";

    private static async Task<string> HtmlAsync(HttpClient c, string url) => WebUtility.HtmlDecode(await c.GetStringAsync(url));

    [Fact]
    public async Task M1_supervisor_branch_a_opens_on_branch_a_and_can_switch_to_all_branches()
    {
        var name = "Nghiệm thu " + TestData.Unique();
        var id = await app.NewOutletAsync(name, "Kim Sơn");
        var c = await app.ClientAsync(SupervisorA);
        Assert.DoesNotContain(name, await HtmlAsync(c, "/admin/outlets"));
        Assert.Contains(name, await HtmlAsync(c, "/admin/outlets?BranchId=&Q=" + Uri.EscapeDataString(name)));
        Assert.Equal(HttpStatusCode.OK, (await c.GetAsync($"/admin/outlets/{id}")).StatusCode);
    }

    [Fact]
    public async Task M1_adding_custom_field_shows_new_input_on_form()
    {
        var label = "Giờ mở cửa " + TestData.Unique();
        var c = await app.ClientAsync(Supervisor);
        await TestHttp.PostFormAsync(c, "/admin/custom-fields?handler=Save&cho=diem-ban", new() { ["Input.Label"] = label, ["Input.FieldType"] = "Text", ["Input.SortOrder"] = "1", ["Input.IsActive"] = "true" });
        var html = await HtmlAsync(c, "/admin/outlets/new");
        Assert.Contains(label, html);
        Assert.Contains("CustomFields[gio_mo_cua", html);
    }

    [Fact]
    public async Task M1_supervisor_cannot_open_admin_edit_page()
    {
        var r = await (await app.ClientAsync(Supervisor)).GetAsync($"/admin/users/{await app.UserIdAsync(Admin)}");
        Assert.True(r.StatusCode is HttpStatusCode.NotFound or HttpStatusCode.Forbidden or HttpStatusCode.Redirect, r.StatusCode.ToString());
    }

    [Theory]
    [InlineData("/admin/catalog/branches"), InlineData("/admin/catalog/areas"), InlineData("/admin/catalog/products"), InlineData("/admin/catalog/products/new"), InlineData("/admin/catalog/reasons"), InlineData("/admin/catalog/notes"), InlineData("/admin/catalog/communes")]
    [InlineData("/admin/users"), InlineData("/admin/users/new"), InlineData("/admin/custom-fields"), InlineData("/admin/outlets"), InlineData("/admin/outlets/new")]
    [InlineData("/admin/distributors"), InlineData("/admin/distributors/new"), InlineData("/admin/distributors/entries"), InlineData("/admin/distributors/entries?ban-ra=true"), InlineData("/admin/import"), InlineData("/admin/import/diem-ban")]
    public async Task M1_pages_show_no_internal_codes(string url)
    {
        // Bỏ giá trị ngẫu nhiên (mã chống giả mạo, mã phiên bản tệp) để chuỗi như "A10" trong base64 không làm test chập chờn.
        var html = System.Text.RegularExpressions.Regex.Replace(await HtmlAsync(await app.ClientAsync(Supervisor), url), @"[A-Za-z0-9_\-]{40,}", "");
        foreach (var code in new[] { "A10", "A11", "A33", ">Supervisor<", ">Rep<", ">Registering<", ">PendingHandover<", ">Wholesaler2<", ">Grocery<" }) Assert.DoesNotContain(code, html);
        Assert.DoesNotMatch(@"\bBR-\d", html);
    }

    [Fact]
    public async Task M1_menu_placeholders_replaced()
    {
        var c = await app.ClientAsync(Supervisor);
        var html = await HtmlAsync(c, "/admin");
        Assert.DoesNotContain("/admin/s/diem-ban", html);
        Assert.DoesNotContain("/admin/s/nha-phan-phoi", html);
        Assert.Contains("href=\"/admin/bao-cao\"", html);
        Assert.Contains("Báo cáo tùy chọn", await HtmlAsync(c, "/admin/bao-cao/tuy-chon"));
    }

    [Fact]
    public async Task BR217_team_list_starts_short_and_filters_without_diacritics()
    {
        var u = TestData.Unique();
        TeamMember Member(int n, int province, params string[] attention) => new(Guid.NewGuid(), $"Người {n}", $"091200010{n}", province, "Tỉnh", "", n == 9 ? "Đồng Mỏ " + u : null, attention);
        List<TeamMember> all = [.. Enumerable.Range(1, 9).Select(n => Member(n, n % 2, n == 8 ? ["Chưa có khu vực"] : []))];
        var first = TeamService.Pick(all, null, false, null);
        Assert.Equal((6, "Người 8"), (first.Count, first[0].FullName));
        Assert.Equal(5, TeamService.Pick(all, 1, false, null).Count);
        Assert.Equal(["Người 9"], TeamService.Pick(all, null, false, "dong mo " + u).Select(m => m.FullName));
        Assert.Equal(["Người 8"], TeamService.Pick(all, null, true, "").Select(m => m.FullName));

        Assert.Contains("Nên xem trước", await HtmlAsync(await app.ClientAsync(Admin), "/admin/doi-ngu"));
        Assert.NotEqual(HttpStatusCode.OK, (await (await app.ClientAsync(Supervisor)).GetAsync("/admin/doi-ngu")).StatusCode);
    }
}
