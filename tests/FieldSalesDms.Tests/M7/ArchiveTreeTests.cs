using System.IO.Compression;
using System.Net;
using System.Security.Cryptography;
using System.Text.Json;
using FieldSalesDms.Tests.M4;
using FieldSalesDms.Tests.M6;
using FieldSalesDms.Web.Domain;
using FieldSalesDms.Web.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using static FieldSalesDms.Tests.M7.M7Kit;

namespace FieldSalesDms.Tests.M7;

/// <summary>A29 Lưu trữ: cây kỳ, số tháng đã chốt lấy từ ảnh chụp, hồ sơ đóng góp, gói zip. Tháng 8/2024 chốt thật (không chạy handler KPI) rồi xóa khi xong.</summary>
[Collection(nameof(AppCollection))]
public class ArchiveTreeTests(AppFixture app)
{
    private static readonly DateTime Now = Vn(2024, 9, 20, 9);

    private async Task<IAsyncDisposable> CloseAugustAsync()
    {
        using (app.Clock.Freeze(Now))
        {
            await using var scope = app.ScopeAs(await app.UserIdAsync(Analyst));
            var sp = scope.ServiceProvider;
            var svc = ActivatorUtilities.CreateInstance<MonthCloseService>(sp, (IEnumerable<IMonthClosedHandler>)Array.Empty<IMonthClosedHandler>());
            var (_, error) = await svc.CloseAsync(await sp.GetRequiredService<ScopeService>().CurrentAsync(), 2024, 8, "Thử lưu trữ");
            Assert.Null(error);
        }
        return new Reopen(app, 2024, 8);
    }

    private async Task<(AppUser Rep, int Visit)> SellAsync(DateTime at, int qty, AppUser? rep = null, int? branchId = null)
    {
        rep ??= await app.NewRepAsync(branchId);
        var o = await app.NewOutletAtAsync(rep.Id);
        var p = (await app.NewProductAsync()).Id;
        return (rep, await app.InsertVisitAsync(rep.Id, o, lines: [(p, qty)], visitedAtUtc: at));
    }

    private Task RawQuantityAsync(int visitId, int qty) =>
        app.Db(db => db.Database.ExecuteSqlInterpolatedAsync($"UPDATE \"VisitLines\" SET \"Quantity\" = {qty} WHERE \"VisitId\" = {visitId}"));

    private async Task<PeriodView> PeriodAsync(string ky, string phone = Analyst, Guid? userId = null)
    {
        using var _ = app.Clock.Freeze(Now);
        return await app.AsUser<PeriodArchiveService, PeriodView>(userId ?? await app.UserIdAsync(phone), (svc, s) => svc.GetPeriodAsync(s, PeriodKey.Parse(ky)!, null, null, 1, 100_000));
    }

    [Fact]
    public void PeriodKey_parses_and_formats_all_levels()
    {
        foreach (var t in new[] { "2026", "2026-Q4", "2026-11", "2026-W47", "2026-11-18" }) Assert.Equal(t, PeriodKey.Parse(t)!.ToString());
        Assert.Equal((new DateOnly(2024, 8, 26), new DateOnly(2024, 9, 1)), PeriodKey.Parse("2024-W35")!.Range);
        Assert.Equal(new[] { (2024, 7), (2024, 8), (2024, 9) }, PeriodKey.Parse("2024-Q3")!.Months);
        Assert.Null(PeriodKey.Parse("2026-13"));
        Assert.Null(PeriodKey.Parse("abc"));
    }

    [Fact]
    public async Task A29_closed_month_figures_come_from_snapshot()
    {
        var (rep, visit) = await SellAsync(Vn(2024, 8, 10), 1200, branchId: app.BranchAId);
        var branchA = await app.Db(db => db.Branches.Where(b => b.Id == app.BranchAId).Select(b => b.Name).SingleAsync());
        await using (await CloseAugustAsync())
        {
            await RawQuantityAsync(visit, 5);
            await app.Db(db => db.Users.Where(u => u.Id == rep.Id).ExecuteUpdateAsync(x => x.SetProperty(u => u.BranchId, app.BranchBId)));

            var row = Assert.Single((await PeriodAsync("2024-08")).Rows, r => r.RepId == rep.Id);
            Assert.Equal((1200, branchA), (row.Quantity, row.BranchName));
            using var _ = app.Clock.Freeze(Now);
            var c = await app.ClientAsync(Analyst);
            var html = WebUtility.HtmlDecode(await c.GetStringAsync($"/admin/luu-tru?ky=2024-08&q={Uri.EscapeDataString(rep.FullName)}"));
            Assert.Contains("Đã chốt sổ — số liệu cố định theo ảnh chụp lúc chốt", html);
            Assert.Contains("1.200", html);
            Assert.Contains(branchA, html);
        }
    }

    [Fact]
    public async Task A29_quarter_sums_closed_and_running_months()
    {
        var (rep, _) = await SellAsync(Vn(2024, 7, 5), 100);
        var (_, aug) = await SellAsync(Vn(2024, 8, 6), 200, rep);
        await SellAsync(Vn(2024, 9, 9), 300, rep);
        await using (await CloseAugustAsync())
        {
            await RawQuantityAsync(aug, 999);
            var view = await PeriodAsync("2024-Q3");
            Assert.Equal(600, Assert.Single(view.Rows, r => r.RepId == rep.Id).Quantity);
            Assert.True(view.HasClosedPart);
            Assert.False(view.IsClosed);
        }
    }

    [Fact]
    public async Task A29_week_spanning_closed_and_open_month_combines_snapshot_and_live()
    {
        var (rep, aug) = await SellAsync(Vn(2024, 8, 27), 50);
        await SellAsync(Vn(2024, 9, 1), 70, rep);
        await SellAsync(Vn(2024, 9, 2), 1000, rep); // tuần sau, không tính
        await using (await CloseAugustAsync())
        {
            await RawQuantityAsync(aug, 1);
            var row = Assert.Single((await PeriodAsync("2024-W35")).Rows, r => r.RepId == rep.Id);
            Assert.Equal((120, 2, 2), (row.Quantity, row.Visits, row.DaysWorked));
        }
    }

    [Fact]
    public async Task A29_grade_column_only_for_admin()
    {
        await SellAsync(Vn(2024, 8, 12), 10);
        using var _ = app.Clock.Freeze(Now);
        Assert.Contains("Xếp loại", await (await app.ClientAsync(Admin)).GetStringAsync("/admin/luu-tru?ky=2024-08"));
        Assert.DoesNotContain("Xếp loại", await (await app.ClientAsync(Analyst)).GetStringAsync("/admin/luu-tru?ky=2024-08"));
        Assert.DoesNotContain("Xếp loại", await (await app.ClientAsync(Analyst)).GetStringAsync("/admin/luu-tru?ky=2024-Q3"));
    }

    [Fact]
    public async Task A29_BR51_supervisor_with_archive_permission_sees_whole_department()
    {
        var (mine, _) = await SellAsync(Vn(2024, 10, 3), 10, branchId: app.BranchAId);
        var (other, _) = await SellAsync(Vn(2024, 10, 3), 10, branchId: app.BranchBId);
        var sup = await app.NewSupervisorAsync(app.BranchAId);
        await app.GrantAsync(sup.Id, Perm.ArchiveOpen);

        var rows = (await PeriodAsync("2024-10", userId: sup.Id)).Rows;
        Assert.Contains(rows, r => r.RepId == mine.Id);
        Assert.Contains(rows, r => r.RepId == other.Id);
        using var _ = app.Clock.Freeze(Now);
        Assert.NotNull(await app.AsUser<PeriodArchiveService, RepContribution?>(sup.Id, (svc, s) => svc.GetContributionAsync(s, PeriodKey.OfMonth(2024, 10), other.Id)));
        Assert.NotNull(await app.AsUser<PeriodArchiveService, RepContribution?>(sup.Id, (svc, s) => svc.GetContributionAsync(s, PeriodKey.OfMonth(2024, 10), mine.Id)));
        Assert.True(PeriodBundleBuilder.CanDownload(await app.AsUser<ScopeService, UserScope>(sup.Id, (_, s) => Task.FromResult(s))));
        // Giám sát mặc định không có quyền mở kho lưu trữ
        M6Kit.AssertDenied(await (await app.ClientAsync("0912000006")).GetAsync("/admin/luu-tru"));
    }

    [Fact]
    public async Task A29_bundle_zip_contains_manifest_with_hashes()
    {
        var branch = await app.NewBranchAsync();
        var (rep, _) = await SellAsync(Vn(2024, 8, 14), 40, branchId: branch);
        await using (await CloseAugustAsync())
        {
            using var _ = app.Clock.Freeze(Now);
            var c = await app.ClientAsync(Analyst);
            var res = await c.GetAsync($"/admin/luu-tru?handler=Zip&ky=2024-08&phanHieu={branch}");
            Assert.Equal(HttpStatusCode.OK, res.StatusCode);
            Assert.StartsWith("LuuTru_2024-08_", res.Content.Headers.ContentDisposition!.FileNameStar ?? res.Content.Headers.ContentDisposition.FileName);
            using var zip = new ZipArchive(new MemoryStream(await res.Content.ReadAsByteArrayAsync()));
            using var doc = JsonDocument.Parse(zip.GetEntry("manifest.json")!.Open());
            var files = doc.RootElement.GetProperty("files").EnumerateArray().ToList();
            Assert.Equal(zip.Entries.Count - 1, files.Count);
            foreach (var f in files)
            {
                using var ms = new MemoryStream();
                await zip.GetEntry(f.GetProperty("file").GetString()!)!.Open().CopyToAsync(ms);
                Assert.Equal(f.GetProperty("sha256").GetString(), Convert.ToHexStringLower(SHA256.HashData(ms.ToArray())));
            }
            var names = files.Select(f => f.GetProperty("file").GetString()!).ToList();
            Assert.Contains(names, n => n.EndsWith($"BaoCaoBanHang_{rep.PhoneNumber}_2024-08.xlsx"));
            Assert.Contains("TongHop_2024-08.xlsx", names);
            Assert.Contains("NhatKy_2024-08.xlsx", names);
            var me = await app.UserIdAsync(Analyst);
            Assert.True(await app.Db(db => db.AuditLogs.AnyAsync(a => a.Entity == PeriodBundleBuilder.Entity && a.Key == $"2024-08/{branch}" && a.UserId == me)));
        }
    }

    [Fact]
    public async Task A29_rep_sees_only_own_months()
    {
        var (rep, _) = await SellAsync(Vn(2024, 8, 15), 77);
        var idle = await app.NewRepAsync();
        await using (await CloseAugustAsync())
        {
            using var _ = app.Clock.Freeze(Now);
            var html = WebUtility.HtmlDecode(await (await app.ClientAsync(rep.PhoneNumber!)).GetStringAsync("/field/thang"));
            Assert.Contains("08/2024", html);
            Assert.Contains("77", html);
            var other = WebUtility.HtmlDecode(await (await app.ClientAsync(idle.PhoneNumber!)).GetStringAsync("/field/thang"));
            Assert.DoesNotContain("08/2024", other);
            Assert.Null(await app.AsUser<PeriodArchiveService, RepContribution?>(idle.Id, (svc, s) => svc.GetContributionAsync(s, PeriodKey.OfMonth(2024, 8), rep.Id)));
        }
    }
}
