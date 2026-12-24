using System.Net;
using FieldSalesDms.Web.Data;
using FieldSalesDms.Web.Domain;
using FieldSalesDms.Web.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace FieldSalesDms.Tests;

[Collection(nameof(AppCollection))]
public class DistributorTests(AppFixture app)
{
    private const string Supervisor = "0912000002", Analyst = "0912000003", SupervisorA = "0912000006", RepA = "0912000007";
    private readonly string _u = TestData.Unique();

    private async Task Run(Func<DistributorService, UserScope, AppDbContext, ScopeService, Task> act, string phone = Supervisor)
    {
        await using var scope = app.ScopeAs(await app.UserIdAsync(phone));
        var sp = scope.ServiceProvider;
        var scopes = sp.GetRequiredService<ScopeService>();
        await act(sp.GetRequiredService<DistributorService>(), await scopes.CurrentAsync(), sp.GetRequiredService<AppDbContext>(), scopes);
    }

    private DistributorInput Input(string name = "Đại lý ", string? license = "12/GP-BCT") =>
        new(null, name + _u, app.BranchAId, "Chợ Trung tâm", "Anh Long", TestData.Phone(), null, null, license, new DateOnly(2030, 1, 1), null);

    [Fact]
    public Task BR187_new_distributor_starts_registering() => Run(async (svc, s, db, _) =>
    {
        var d = await svc.FindAsync(s, (await svc.SaveAsync(s, Input())).Value);
        Assert.Equal((DistributorStatus.Registering, null), (d!.Status, d.ActivatedAtUtc));
        Assert.Equal("Đã có nhà phân phối tên này.", (await svc.SaveAsync(s, Input("ĐẠI LÝ "))).Errors["Name"]);
        await Run(async (_, rep, _, scopes) => Assert.False(await scopes.Distributors(rep).AnyAsync(x => x.Id == d.Id)), RepA);
    });

    [Fact]
    public Task BR187_activate_requires_license_and_logs() => Run(async (svc, s, db, _) =>
    {
        var input = Input(license: null);
        var id = (await svc.SaveAsync(s, input)).Value;
        Assert.Equal("Chưa đủ giấy tờ: thiếu số giấy phép.", await svc.ChangeStatusAsync(s, id, DistributorStatus.Active, null));
        await svc.SaveAsync(s, input with { Id = id, LicenseNo = "12/GP-BCT", LicenseExpiresOn = new(2020, 1, 1) });
        Assert.Equal("Giấy phép đã hết hạn.", await svc.ChangeStatusAsync(s, id, DistributorStatus.Active, null));
        await svc.SaveAsync(s, input with { Id = id, LicenseNo = "12/GP-BCT" });

        var now = new DateTime(2026, 12, 15, 3, 0, 0, DateTimeKind.Utc);
        using (app.Clock.Freeze(now)) Assert.Null(await svc.ChangeStatusAsync(s, id, DistributorStatus.Active, "Đủ giấy tờ"));
        Assert.Equal(now, (await svc.FindAsync(s, id))!.ActivatedAtUtc);
        var log = await db.AuditLogs.OrderByDescending(a => a.Id).FirstAsync(a => a.Entity == nameof(Distributor) && a.Key == input.Name && a.Reason == "Đủ giấy tờ");
        Assert.Contains("Registering", log.OldValues);
        Assert.Contains("Active", log.NewValues);
    });

    [Fact]
    public async Task BR187_only_active_listed_for_receipt()
    {
        await app.NewDistributorAsync(status: DistributorStatus.Registering, name: "Chờ " + _u);
        var active = await app.NewDistributorAsync(name: "Chạy " + _u);
        await app.NewDistributorAsync(status: DistributorStatus.Suspended, name: "Dừng " + _u);
        await app.NewDistributorAsync(app.BranchBId, name: "Xa " + _u);
        await Run(async (_, s, _, scopes) => Assert.Equal([active], await scopes.Distributors(s).Where(d => d.Name.Contains(_u)).Select(d => d.Id).ToListAsync()), RepA);
    }

    [Fact]
    public void BR187_license_expiring_under_30_days_flagged()
    {
        var today = new DateOnly(2026, 12, 15);
        Assert.Equal([true, false, false, true], new DateOnly?[] { new(2027, 1, 10), new(2027, 1, 14), new(2027, 1, 20), null }.Select(d => DistributorService.LicenseExpiringSoon(d, today)));
    }

    [Fact]
    public async Task BR187_invalid_status_transition_rejected()
    {
        var (waiting, active) = (await app.NewDistributorAsync(status: DistributorStatus.Registering), await app.NewDistributorAsync());
        await Run(async (svc, s, _, _) =>
        {
            Assert.Equal("Không chuyển được từ Đang đăng ký sang Tạm ngừng.", await svc.ChangeStatusAsync(s, waiting, DistributorStatus.Suspended, "x"));
            Assert.Equal("Hãy ghi lý do.", await svc.ChangeStatusAsync(s, active, DistributorStatus.Stopped, " "));
            Assert.Null(await svc.ChangeStatusAsync(s, active, DistributorStatus.Stopped, "Đóng cửa"));
            Assert.StartsWith("Không chuyển được", await svc.ChangeStatusAsync(s, active, DistributorStatus.Active, null));
        });
    }

    [Fact]
    public Task BR187_province_can_have_many_distributors() => Run(async (svc, s, db, _) =>
    {
        foreach (var name in new[] { "Một ", "Hai " })
            Assert.Null(await svc.ChangeStatusAsync(s, (await svc.SaveAsync(s, Input(name))).Value, DistributorStatus.Active, null));
        Assert.Single(await db.Distributors.Where(d => d.Name.Contains(_u)).Select(d => d.ProvinceId).Distinct().ToListAsync());
    });

    [Fact]
    public async Task BR51_supervisor_a_sees_branch_b_distributors()
    {
        var far = await app.NewDistributorAsync(app.BranchBId, name: "Ninh Bình " + _u);
        var c = await app.ClientAsync(SupervisorA);
        Assert.Equal(HttpStatusCode.OK, (await c.GetAsync($"/admin/distributors/{far}")).StatusCode);
        Assert.Contains(_u, await c.GetStringAsync("/admin/distributors"));
        await Run(async (svc, s, _, _) => Assert.True((await svc.SaveAsync(s, Input() with { BranchId = app.BranchBId })).Ok), SupervisorA);
    }

    [Fact]
    public Task BR22_distributor_keeps_at_least_one_warehouse() => Run(async (svc, s, _, _) =>
    {
        var id = (await svc.SaveAsync(s, Input())).Value;
        var main = Assert.Single((await svc.FindAsync(s, id))!.Warehouses);
        Assert.Equal("Cần ít nhất một kho đang dùng.", await svc.SaveWarehouseAsync(s, id, main.Id, main.Name, null, false));
        Assert.Null(await svc.SaveWarehouseAsync(s, id, null, "Kho Đồng Mỏ", null, true));
        Assert.Null(await svc.SaveWarehouseAsync(s, id, main.Id, main.Name, null, false));
        Assert.Equal(2, (await svc.FindAsync(s, id))!.Warehouses.Count);
    });

    [Fact]
    public async Task BR187_register_approve_and_opening_stock_on_screen()
    {
        var product = await app.NewProductAsync();
        var c = await app.ClientAsync(Supervisor);
        var r = await TestHttp.PostFormAsync(c, "/admin/distributors/new", new()
        {
            ["Input.Name"] = "Hoàng Long " + _u, ["Input.BranchId"] = app.BranchAId.ToString(), ["Input.Phone"] = TestData.Phone(),
            ["Input.LicenseNo"] = "12/GP-BCT", ["Input.LicenseExpiresOn"] = "2030-01-01", ["Input.Latitude"] = "21.9", ["Input.Longitude"] = "106.3",
        });
        var id = 0;
        await Run(async (_, _, db, _) => id = await db.Distributors.Where(d => d.Name.Contains(_u)).Select(d => d.Id).SingleAsync());
        Assert.EndsWith($"/admin/distributors/{id}", r.Headers.Location!.ToString());
        Assert.Contains($"Duyệt Hoàng Long {_u}", WebUtility.HtmlDecode(await c.GetStringAsync("/admin/distributors?loc=Registering")));

        await TestHttp.PostFormAsync(c, $"/admin/distributors/{id}?handler=Status", new() { ["to"] = "Active" });
        await TestHttp.PostFormAsync(c, $"/admin/distributors/{id}?handler=Opening", new() { ["asOf"] = "2026-11-30", [$"quantities[{product.Id}]"] = "1.500" });
        var html = WebUtility.HtmlDecode(await c.GetStringAsync($"/admin/distributors/{id}"));
        Assert.Contains("Đang hoạt động", html);
        Assert.Contains($"{product.ShortName} 1.500", html);
        Assert.DoesNotContain(">Active<", html);
        Assert.DoesNotContain("Registering", html);
        Assert.Contains("1.500 bao", WebUtility.HtmlDecode(await c.GetStringAsync("/admin/distributors")));

        // Tổng hợp xem được, không sửa được
        var viewer = await app.ClientAsync(Analyst);
        Assert.DoesNotContain("Lưu hồ sơ", WebUtility.HtmlDecode(await viewer.GetStringAsync($"/admin/distributors/{id}")));
    }
}
