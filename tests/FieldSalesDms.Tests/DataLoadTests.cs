using System.Net;
using System.Net.Http.Headers;
using FieldSalesDms.Tests.M4;
using FieldSalesDms.Web.Data;
using FieldSalesDms.Web.Domain;
using FieldSalesDms.Web.Services;
using FieldSalesDms.Web.Services.Import;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace FieldSalesDms.Tests;

[Collection(nameof(AppCollection))]
public class DataLoadTests(AppFixture app)
{
    private const string Supervisor = "0912000002", SupervisorA = "0912000006", Rep = "0912000004";
    private readonly string _u = TestData.Unique();

    private async Task Run(Func<ImportService, UserScope, AppDbContext, IServiceProvider, Task> act, string phone = Supervisor)
    {
        await using var scope = app.ScopeAs(await app.UserIdAsync(phone));
        var sp = scope.ServiceProvider;
        await act(sp.GetRequiredService<ImportService>(), await sp.GetRequiredService<ScopeService>().CurrentAsync(), sp.GetRequiredService<AppDbContext>(), sp);
    }

    private static async Task<ImportBatch> Preview(ImportService svc, UserScope s, ImportKind kind, params object?[][] rows)
    {
        var r = await svc.PreviewAsync(s, kind, Xlsx.Of(rows), "nap.xlsx");
        Assert.True(r.Ok, r.Error);
        return (await svc.FindAsync(s, r.Value))!;
    }

    private async Task<string> CommuneAsync()
    {
        var id = await app.NewCommuneAsync();
        using var scope = app.Factory.Services.CreateScope();
        return await scope.ServiceProvider.GetRequiredService<AppDbContext>().Communes.Where(c => c.Id == id).Select(c => c.Name).SingleAsync();
    }

    [Fact]
    public void BR184_steps_unlock_in_order()
    {
        var steps = DataLoadService.Steps(new(0, 0, 0, 0, 0, 0, 0));
        Assert.Equal([1, 2, 3, 4, 5, 6], steps.Select(x => x.Slot.No));
        Assert.Equal([null, "Cần nạp phân hiệu và khu vực trước."], steps.Take(2).Select(x => x.LockedReason));
        Assert.Equal([null, null, "Cần nạp nhà phân phối trước."], DataLoadService.Steps(new(1, 0, 0, 0, 0, 0, 0)).Take(3).Select(x => x.LockedReason));
    }

    [Fact]
    public async Task BR184_locked_step_rejects_upload()
    {
        // Lọc đúng một phân hiệu mới, chưa có chuyên viên: bước nạp điểm bán còn khóa.
        // Giám sát xem cả phòng (BR-51) nên khóa tính trên cả phòng; ở đây thu hẹp phạm vi để có dữ liệu trống.
        var branch = await app.NewBranchAsync();
        var user = await app.NewUserAsync(AppRoles.Supervisor, supervises: branch);
        await app.NewProductAsync();
        var slot = ImportSlot.All.Single(x => x.Slug == "diem-ban");
        Assert.Equal("Cần nạp chuyên viên trước.",
            await app.AsUser<DataLoadService, string?>(user.Id, (svc, s) => svc.LockedReasonAsync(s.OnlyBranch(branch), slot)));
        Assert.Null(await app.AsUser<DataLoadService, string?>(user.Id, (svc, s) => svc.LockedReasonAsync(s, slot)));
    }

    [Fact]
    public async Task BR184_preview_then_commit_branch_area_file()
    {
        var (x1, x2, x3, x4) = (await CommuneAsync(), await CommuneAsync(), await CommuneAsync(), await CommuneAsync());
        var name = "PH Nạp " + _u;
        object?[] head = ["Phân hiệu", "Tỉnh", "Khu vực", "Xã, phường phụ trách"];
        await Run(async (svc, s, db, _) =>
        {
            var b = await Preview(svc, s, ImportKind.BranchesAndAreas, head, [name, "Lạng Sơn", "Một", $"{x1}; {x2}"], [name, null, "Hai", x3], [name, null, "Ba", x1], [name, null, "Bốn", "Không có xã này"]);
            Assert.Equal([ImportRowStatus.Ok, ImportRowStatus.Ok, ImportRowStatus.Error, ImportRowStatus.NeedsReview], b.Rows.Select(r => r.Status));
            Assert.Contains($"Xã {x1} đã ở dòng 2", b.Rows[2].Messages);
            Assert.False(await db.Branches.AnyAsync(x => x.Name == name));
            Assert.Equal(2, (await svc.CommitAsync(s, b.Id)).Value);
            Assert.Equal([1, 2], await db.SalesAreas.Where(a => a.Branch.Name == name).Select(a => a.Communes.Count).Order().ToListAsync());

            // Nạp lại thì bổ sung xã, không tạo khu vực thứ hai
            b = await Preview(svc, s, ImportKind.BranchesAndAreas, head, [name.ToLower(), null, "hai", x4]);
            Assert.Equal(ImportRowStatus.PossibleDuplicate, b.Rows[0].Status);
            await svc.CommitAsync(s, b.Id);
            Assert.Equal([2, 2], await db.SalesAreas.Where(a => a.Branch.Name == name).Select(a => a.Communes.Count).ToListAsync());
        });
        // Giám sát được giao phân hiệu khác vẫn nạp được khu vực cho phân hiệu này (BR-51: ghi theo quyền trên cả phòng)
        await Run(async (svc, s, _, _) => Assert.NotEqual(ImportRowStatus.Error, (await Preview(svc, s, ImportKind.BranchesAndAreas, head, [name, "Lạng Sơn", "Năm", null])).Rows[0].Status), SupervisorA);
    }

    [Fact]
    public Task BR184_distributor_import_starts_registering_and_fills_blanks() => Run(async (svc, s, db, _) =>
    {
        object?[] head = ["Nhà phân phối", "Phân hiệu", "Địa chỉ kho", "Điện thoại", "Số giấy phép", "Hết hạn"];
        var b = await Preview(svc, s, ImportKind.Distributors, head, ["Đại lý " + _u, "Phân hiệu Lạng Sơn Thử", "Chợ", TestData.Phone(), null, null], ["Xa " + _u, "Không có", null, null, null, null]);
        Assert.Equal([ImportRowStatus.Ok, ImportRowStatus.Error], b.Rows.Select(r => r.Status));
        await svc.CommitAsync(s, b.Id);
        b = await Preview(svc, s, ImportKind.Distributors, head, ["Đại lý " + _u, "Phân hiệu Lạng Sơn Thử", "Nơi khác", null, "12/GP", "31/12/2028"]);
        await svc.CommitAsync(s, b.Id);
        var d = await db.Distributors.AsNoTracking().Include(x => x.Warehouses).SingleAsync(x => x.Name.Contains(_u));
        Assert.Equal((DistributorStatus.Registering, "Chợ", "12/GP", new DateOnly(2028, 12, 31), 1), (d.Status, d.Address, d.LicenseNo, d.LicenseExpiresOn, d.Warehouses.Count));
    });

    [Fact]
    public async Task BR184_product_import_marks_existing_code_as_duplicate()
    {
        var old = await app.NewProductAsync();
        await Run(async (svc, s, db, _) =>
        {
            var b = await Preview(svc, s, ImportKind.Products, ["Mã", "Tên sản phẩm", "Giá", "Tên gọi khác"], [old.Code, "Tên khác", "13.500", null], ["N" + _u, "Mới " + _u, 12000, "Moi vang; Moi do"], ["K" + _u, "Không giá " + _u, null, null]);
            Assert.Equal([ImportRowStatus.PossibleDuplicate, ImportRowStatus.Ok, ImportRowStatus.NeedsReview], b.Rows.Select(r => r.Status));
            Assert.Equal(2, (await svc.CommitAsync(s, b.Id)).Value);
            var p = await db.Products.AsNoTracking().SingleAsync(x => x.Id == old.Id);
            Assert.Equal((13500m, old.Name), (p.Price, p.Name));
            Assert.True(await db.AuditLogs.AnyAsync(a => a.Entity == nameof(Product) && a.Key == old.Name && a.Reason == "Nạp từ file nap.xlsx"));
            Assert.Equal(["Moi vang", "Moi do"], (await db.Products.AsNoTracking().SingleAsync(x => x.Code == "N" + _u)).Aliases);
        });
    }

    [Fact]
    public async Task BR184_rep_import_creates_pending_accounts_without_password()
    {
        var (area, _) = await app.NewAreaAsync(app.BranchAId);
        var (p1, p2) = (TestData.Phone(), TestData.Phone());
        await Run(async (svc, s, db, sp) =>
        {
            var areaName = await db.SalesAreas.Where(a => a.Id == area).Select(a => a.Name).SingleAsync();
            const string branch = "Phân hiệu Lạng Sơn Thử";
            var b = await Preview(svc, s, ImportKind.Reps, ["Họ tên", "Điện thoại", "Phân hiệu", "Khu vực", "Ngày vào làm"],
                ["Nguyễn An", p1, branch, areaName, "01/03/2024"], ["Trần Bình", p2, branch, null, null], ["Lê Cường", p2, branch, null, null], ["Đỗ Dũng", "0912000001", branch, null, null], ["Vũ Em", TestData.Phone(), branch, areaName, null]);
            Assert.Equal([ImportRowStatus.Ok, ImportRowStatus.Ok, ImportRowStatus.Error, ImportRowStatus.Error, ImportRowStatus.Error], b.Rows.Select(r => r.Status));
            var r = await svc.CommitAsync(s, b.Id);
            Assert.True(r.Ok, r.Error);
            var users = sp.GetRequiredService<UserManager<AppUser>>();
            foreach (var phone in new[] { p1, p2 })
            {
                var u = (await users.FindByNameAsync(phone))!;
                Assert.Equal((false, AccountStatus.PendingHandover, app.BranchAId), (await users.HasPasswordAsync(u), u.Status, u.BranchId));
                Assert.True(await users.IsInRoleAsync(u, AppRoles.Rep));
            }
            var a = await db.SalesAreaAssignments.Include(x => x.Rep).SingleAsync(x => x.SalesAreaId == area);
            Assert.Equal((p1, new DateOnly(2024, 3, 1)), (a.Rep.UserName, a.FromDate));
        });
        // Cấp mật khẩu tạm lúc bàn giao vẫn được dù chưa từng có mật khẩu
        await Run(async (_, s, db, sp) =>
        {
            var r = await sp.GetRequiredService<UserAdminService>().ResetPasswordAsync(s, await db.Users.Where(u => u.UserName == p2).Select(u => u.Id).SingleAsync());
            Assert.True(r.Ok, r.Error);
            Assert.Equal(HttpStatusCode.Redirect, (await TestHttp.LoginAsync(app.Client(), p2, r.Value!)).StatusCode);
        });
    }

    [Fact]
    public async Task BR184_distributor_opening_stock_import()
    {
        var (p1, p2) = (await app.NewProductAsync(), await app.NewProductAsync());
        var d = await app.NewDistributorAsync(name: "Kho " + _u);
        await Run(async (svc, s, db, _) =>
        {
            for (var n = 1; n <= 2; n++) // lần hai ghi đè, không cộng dồn
            {
                var b = await Preview(svc, s, ImportKind.DistributorOpeningStock, ["Nhà phân phối", "Ngày kiểm", p1.Name, p2.Name], ["kho " + _u, "30/11/2026", 100 * n, "1.500"]);
                Assert.Equal(n == 1 ? ImportRowStatus.Ok : ImportRowStatus.PossibleDuplicate, b.Rows[0].Status);
                Assert.Equal(1, (await svc.CommitAsync(s, b.Id)).Value);
            }
            var rows = await db.DistributorOpeningStocks.AsNoTracking().Where(x => x.DistributorId == d).OrderBy(x => x.ProductId).ToListAsync();
            Assert.Equal([200, 1500], rows.Select(x => x.Quantity));
            Assert.All(rows, x => Assert.Equal(new DateOnly(2026, 11, 30), x.AsOf));
        });
    }

    [Fact]
    public async Task BR184_load_page_lists_six_steps_with_templates()
    {
        var c = await app.ClientAsync(Supervisor);
        var html = WebUtility.HtmlDecode(await c.GetStringAsync("/admin/import"));
        foreach (var slot in ImportSlot.All.Where(x => x.No > 0))
        {
            Assert.Contains(slot.Title, html);
            Assert.Equal(ExcelStyle.ContentType, (await c.GetAsync($"{slot.Href}?handler=Template")).Content.Headers.ContentType!.MediaType);
        }
        Assert.Contains("Kế hoạch so với thực tế", html);
        Assert.Equal(HttpStatusCode.Redirect, (await (await app.ClientAsync(Rep)).GetAsync("/admin/import")).StatusCode);
    }

    [Fact]
    public void BR183_week_needs_seven_days()
    {
        var first = new DateOnly(2026, 12, 1);
        Assert.Equal(new ReadinessItem("Kế hoạch so với thực tế", false, "Còn thiếu 2 ngày dữ liệu."), DataReadiness.Evaluate(first, new(2026, 12, 5))[0]);
        Assert.True(DataReadiness.Evaluate(first, new(2026, 12, 7))[0].Ready);
    }

    [Theory]
    [InlineData("2026-12-01", "2026-12-31", false)]
    [InlineData("2026-12-01", "2027-01-01", true)]
    [InlineData("2026-12-05", "2027-01-31", false)]
    [InlineData("2026-12-05", "2027-02-01", true)]
    public void BR183_month_needs_a_full_calendar_month(string first, string today, bool ready) => Assert.Equal(ready, DataReadiness.Evaluate(DateOnly.Parse(first), DateOnly.Parse(today))[1].Ready);

    [Fact]
    public void BR183_no_data_says_what_is_missing() =>
        Assert.All(DataReadiness.Evaluate(null, new(2026, 12, 15)), x => Assert.Equal((false, "Chưa có dữ liệu bán hàng."), (x.Ready, x.Message)));
}
