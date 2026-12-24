using System.Net;
using FieldSalesDms.Tests.M4;
using FieldSalesDms.Web.Data;
using FieldSalesDms.Web.Domain;
using FieldSalesDms.Web.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace FieldSalesDms.Tests;

[Collection(nameof(AppCollection))]
public class OutletTests(AppFixture app)
{
    private const string Supervisor = "0912000002", SupervisorA = "0912000006", RepA = "0912000007", RepB = "0912000008";
    private readonly string _u = TestData.Unique();

    private async Task Run(Func<OutletService, UserScope, AppDbContext, Task> act, string phone = Supervisor)
    {
        await using var scope = app.ScopeAs(await app.UserIdAsync(phone));
        var sp = scope.ServiceProvider;
        await act(sp.GetRequiredService<OutletService>(), await sp.GetRequiredService<ScopeService>().CurrentAsync(), sp.GetRequiredService<AppDbContext>());
    }

    private async Task<OutletInput> InputAsync(string? name = null, int? commune = null) =>
        new(null, name ?? "Tạp hóa " + _u, null, null, null, null, commune ?? await app.NewCommuneAsync(), OutletType.Grocery, null, null, null, null, null, null);

    [Fact]
    public async Task BR92_search_ignores_diacritics_order_and_spaces_in_phone()
    {
        var phone = TestData.Phone();
        var id = await app.NewOutletAsync("Tạp hóa Hồng Nhung " + _u, owner: "Nguyễn Thị Đào", phone: phone);
        await Run(async (svc, s, _) =>
        {
            foreach (var q in new[] { "hong nhung", "HỒNG", "dao", "nhung hong", $"{phone[4..7]} {phone[7..]}" })
                Assert.Contains((await svc.SearchAsync(s, new(q + (q[0] is '0' or '9' ? "" : " " + _u)))).Items, o => o.Id == id);
            Assert.Empty((await svc.SearchAsync(s, new("nhung xyz " + _u))).Items);
        });
    }

    [Fact]
    public async Task BR92_search_text_refreshed_on_any_save()
    {
        var id = await app.NewOutletAsync("Tên cũ " + _u);
        await Run(async (svc, s, db) =>
        {
            (await db.Outlets.SingleAsync(o => o.Id == id)).Name = "Cửa hàng Đổi Mới " + _u;
            await db.SaveChangesAsync();
            Assert.Equal(id, (await svc.SearchAsync(s, new("doi moi " + _u))).Items.Single().Id);
        });
    }

    [Fact]
    public async Task BR50_rep_sees_only_assigned_outlets()
    {
        var mine = await app.NewOutletAsync("Của tôi " + _u, rep: await app.UserIdAsync(RepA));
        var other = await app.NewOutletAsync("Của người khác " + _u, rep: await app.UserIdAsync(RepB));
        await Run(async (svc, s, db) =>
        {
            var ids = (await svc.SearchAsync(s, new(_u))).Items.Select(o => o.Id).ToList();
            Assert.Equal([mine], ids);
            Assert.Null(await svc.FindAsync(s, other));
        }, RepA);
    }

    [Fact]
    public async Task BR51_commune_belongs_to_branch_by_area_then_by_province_and_supervisor_sees_all()
    {
        var other = await app.NewBranchAsync(); // cùng tỉnh Lạng Sơn với phân hiệu A
        var (_, taken) = await app.NewAreaAsync(other);
        var freeCommune = await app.NewCommuneAsync();
        await app.NewOutletAsync("Khu vực khác " + _u, communeId: taken);
        await app.NewOutletAsync("Xã tự do " + _u, communeId: freeCommune);
        await app.NewOutletAsync("Kim Sơn " + _u, "Kim Sơn");
        // Chuyên viên phân hiệu A chỉ chọn được xã của phân hiệu mình: xã đã vào khu vực phân hiệu khác thì không, xã chưa vào khu vực nào thì theo tỉnh
        var communes = await app.AsUser<ScopeService, List<int>>(await app.UserIdAsync(RepA),
            (svc, s) => svc.Communes(s).Where(c => c.Id == taken || c.Id == freeCommune).Select(c => c.Id).ToListAsync());
        Assert.Equal([freeCommune], communes);
        await Run(async (svc, s, _) => Assert.Equal(3, (await svc.SearchAsync(s, new(_u))).Total), SupervisorA);
        await Run(async (svc, s, _) => Assert.Equal(3, (await svc.SearchAsync(s, new(_u))).Total));
    }

    [Fact]
    public async Task BR51_outlet_of_other_branch_opens_by_url_and_list_defaults_to_own_branch()
    {
        var far = await app.NewOutletAsync("Tạp hóa Kim Sơn " + _u, "Kim Sơn");
        var c = await app.ClientAsync(SupervisorA);
        Assert.Equal(HttpStatusCode.OK, (await c.GetAsync($"/admin/outlets/{far}")).StatusCode);
        Assert.DoesNotContain("Tạp hóa Kim Sơn " + _u, WebUtility.HtmlDecode(await c.GetStringAsync("/admin/outlets?Q=" + _u)));
        Assert.Contains("Tạp hóa Kim Sơn " + _u, WebUtility.HtmlDecode(await c.GetStringAsync("/admin/outlets?BranchId=&Q=" + _u)));
    }

    [Fact]
    public async Task BR179_new_outlet_defaults_to_area_primary_rep_and_gets_code()
    {
        var branch = await app.NewBranchAsync();
        var rep = await app.NewUserAsync(AppRoles.Rep, branch);
        var (_, commune) = await app.NewAreaAsync(branch, rep.Id);
        await Run(async (svc, s, db) =>
        {
            var id = (await svc.SaveAsync(s, await InputAsync(commune: commune))).Value;
            var o = await db.Outlets.AsNoTracking().SingleAsync(x => x.Id == id);
            Assert.Equal((rep.Id, true, s.UserId), (o.AssignedRepId, o.IsVerified, o.VerifiedById));
            Assert.Matches(@"^DB\d{6}$", o.Code);
            Assert.NotEqual(o.Code, await svc.NextCodeAsync());
        });
    }

    [Fact]
    public Task Outlet_phone_and_coordinates_are_checked() => Run(async (svc, s, db) =>
    {
        var input = await InputAsync();
        Assert.Equal("Số điện thoại cần 10 số, bắt đầu bằng 0 (máy bàn 11 số, bắt đầu bằng 02).", (await svc.SaveAsync(s, input with { Phone = "09123" })).Errors["Phone"]);
        Assert.Equal("Vị trí nằm ngoài Việt Nam, hãy chọn lại trên bản đồ.", (await svc.SaveAsync(s, input with { Latitude = "35", Longitude = "106" })).Errors["Latitude"]);
        Assert.Contains("Latitude", (await svc.SaveAsync(s, input with { Latitude = "21.85" })).Errors.Keys);
        Assert.Equal(2, (await svc.SaveAsync(s, input with { Name = " ", CommuneId = 0 })).Errors.Count);
        var id = (await svc.SaveAsync(s, input with { Phone = "0122.000.0943", Latitude = "21.85", Longitude = "106.760001" })).Value;
        var o = await db.Outlets.AsNoTracking().SingleAsync(x => x.Id == id);
        Assert.Equal(("0770000943", 21.85, 106.760001), (o.Phone, o.Latitude, o.Longitude));
    });

    [Fact]
    public async Task BR54_analyst_can_view_but_not_save()
    {
        var id = await app.NewOutletAsync("Chỉ xem " + _u);
        await Run(async (svc, s, _) => await Assert.ThrowsAsync<ForbiddenException>(async () => await svc.SaveAsync(s, await InputAsync())), "0912000003");
        var c = await app.ClientAsync("0912000003");
        Assert.DoesNotContain("Lưu điểm bán", WebUtility.HtmlDecode(await c.GetStringAsync($"/admin/outlets/{id}")));
        Assert.DoesNotContain("Thêm điểm bán", WebUtility.HtmlDecode(await c.GetStringAsync("/admin/outlets")));
    }

    [Fact]
    public async Task A12_custom_field_appears_on_outlet_form_and_is_enforced()
    {
        await using var scope = app.ScopeAs(await app.UserIdAsync(Supervisor));
        var sp = scope.ServiceProvider;
        var (fields, s) = (sp.GetRequiredService<CustomFieldService>(), await sp.GetRequiredService<ScopeService>().CurrentAsync());
        var label = "Có tủ trưng bày " + _u;
        var field = new CustomFieldInput(null, CustomFieldEntity.Outlet, label, CustomFieldType.Text, null, true, 1, true);
        var id = (await fields.SaveAsync(s, field)).Value;
        try
        {
            Assert.Contains(label, WebUtility.HtmlDecode(await (await app.ClientAsync(Supervisor)).GetStringAsync("/admin/outlets/new")));
            Assert.Equal($"Hãy nhập {label}.", (await sp.GetRequiredService<OutletService>().SaveAsync(s, await InputAsync())).Error);
        }
        finally
        {
            // Câu bắt buộc làm hỏng các test điểm bán khác trong cùng CSDL
            Assert.True((await fields.SaveAsync(s, field with { Id = id, IsActive = false })).Ok);
        }
    }

    [Fact]
    public async Task Outlet_form_keeps_dot_coordinates_and_field_area_never_loads_leaflet()
    {
        var c = await app.ClientAsync(Supervisor);
        var commune = await app.NewCommuneAsync();
        var r = await TestHttp.PostFormAsync(c, "/admin/outlets/new", new()
        {
            ["Input.Name"] = "Tạp hóa Bản đồ " + _u, ["Input.CommuneId"] = commune.ToString(), ["Input.Type"] = "Store", ["Input.Latitude"] = "21.85", ["Input.Longitude"] = "106.76",
        });
        Assert.Equal(HttpStatusCode.Redirect, r.StatusCode);
        var id = 0;
        await Run(async (_, _, db) => id = await db.Outlets.Where(o => o.CommuneId == commune).Select(o => o.Id).SingleAsync());
        var html = await c.GetStringAsync($"/admin/outlets/{id}");
        Assert.Contains("value=\"21.85\"", html);
        Assert.Contains("value=\"106.76\"", html);
        Assert.Contains("data-latlng-picker", html);
        Assert.DoesNotContain("leaflet", await (await app.ClientAsync("0912000004")).GetStringAsync("/field"));
    }

    [Fact]
    public async Task Outlet_list_replaces_placeholder_in_menu_and_filters()
    {
        var c = await app.ClientAsync(Supervisor);
        var html = await c.GetStringAsync("/admin");
        Assert.Contains("href=\"/admin/diem-ban\"", html); // M5: mục Điểm bán mở bản đồ, danh mục là một tab
        Assert.DoesNotContain("/admin/s/diem-ban", html);

        await app.NewOutletAsync("Chưa có vị trí " + _u);
        var list = WebUtility.HtmlDecode(await c.GetStringAsync($"/admin/outlets?Q={_u}&NoPin=true&Type=Grocery&SalesAreaId="));
        Assert.Contains("Chưa có vị trí " + _u, list);
        Assert.DoesNotContain("Chưa có vị trí " + _u, WebUtility.HtmlDecode(await c.GetStringAsync($"/admin/outlets?Q={_u}&Unverified=true")));
    }
}
