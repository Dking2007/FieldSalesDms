using System.Net;
using System.Text.Json;
using FieldSalesDms.Tests.M4;
using FieldSalesDms.Web.Data;
using FieldSalesDms.Web.Domain;
using FieldSalesDms.Web.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using static FieldSalesDms.Tests.M7.M7Kit;

namespace FieldSalesDms.Tests.M7;

/// <summary>
/// Chốt sổ (BR-75), mở sổ (BR-76), chốt KPI (BR-116). Mỗi test dùng một tháng riêng của năm 2033 (không test nào khác ghi vào) và xóa dòng MonthClose khi xong.
/// Trừ test KPI, service dựng không có handler để khỏi tính KPI cho mọi chuyên viên trong CSDL dùng chung.
/// </summary>
[Collection(nameof(AppCollection))]
public class MonthCloseTests(AppFixture app)
{
    private const int Y = 2033;
    private static readonly DateTime Now = Vn(2033, 12, 5, 9);

    private sealed class Failing : IMonthClosedHandler
    {
        public int Order => 1;
        public Task OnClosedAsync(int year, int month, CancellationToken ct) => throw new InvalidOperationException("Handler hỏng (test)");
        public Task OnReopenedAsync(int year, int month, CancellationToken ct) => Task.CompletedTask;
    }

    private async Task<T> AsAsync<T>(string phone, Func<MonthCloseService, UserScope, Task<T>> act, IMonthClosedHandler[]? handlers = null)
    {
        using var _ = app.Clock.Freeze(Now);
        await using var scope = app.ScopeAs(await app.UserIdAsync(phone));
        var sp = scope.ServiceProvider;
        var svc = handlers is null ? sp.GetRequiredService<MonthCloseService>() : ActivatorUtilities.CreateInstance<MonthCloseService>(sp, (IEnumerable<IMonthClosedHandler>)handlers);
        return await act(svc, await sp.GetRequiredService<ScopeService>().CurrentAsync());
    }

    private Task<(MonthClose? Close, string? Error)> CloseAsync(int m, string? reason = null, string phone = Analyst, IMonthClosedHandler[]? handlers = null) =>
        AsAsync(phone, (svc, s) => svc.CloseAsync(s, Y, m, reason), handlers ?? []);

    private Task<string?> ReopenAsync(int m, string? reason, string phone = Admin) => AsAsync(phone, (svc, s) => svc.ReopenAsync(s, Y, m, reason), []);

    private Task Cleanup(int m) => app.Db(async db =>
    {
        await db.KpiResults.Where(r => r.Year == Y && r.Month == m).ExecuteDeleteAsync();
        await db.KpiMonthlyScores.Where(r => r.Year == Y && r.Month == m).ExecuteDeleteAsync();
        return await db.MonthCloses.Where(c => c.Year == Y && c.Month == m).ExecuteDeleteAsync();
    });

    /// <summary>Chuyên viên mới bán 10 bao ngày 10 của tháng m.</summary>
    private async Task<(AppUser Rep, int VisitId)> RepSellingAsync(int m, int qty = 10)
    {
        var rep = await app.NewRepAsync();
        var o = await app.NewOutletAtAsync(rep.Id);
        var p = (await app.NewProductAsync()).Id;
        return (rep, await app.InsertVisitAsync(rep.Id, o, lines: [(p, qty)], visitedAtUtc: Vn(Y, m, 10)));
    }

    /// <summary>Lập đối chiếu rồi đặt thẳng Đã duyệt với mã băm số liệu hiện tại (luồng ký, duyệt đã có test riêng).</summary>
    private async Task ApproveAsync(AppUser rep, int m)
    {
        using var _ = app.Clock.Freeze(Now);
        await using var scope = app.ScopeAs(await app.UserIdAsync(Analyst));
        var svc = scope.ServiceProvider.GetRequiredService<SettlementService>();
        var st = await svc.CreateOrRefreshDraftAsync(rep.Id, Y, m);
        var hash = SettlementService.Hash(await svc.ComputeAsync(rep.Id, Y, m, st.Id));
        await app.Db(db => db.MonthlySettlements.Where(x => x.Id == st.Id)
            .ExecuteUpdateAsync(x => x.SetProperty(s => s.Status, SettlementStatus.Approved).SetProperty(s => s.ApprovedLinesHash, hash).SetProperty(s => s.ApprovedAtUtc, DateTime.UtcNow)));
    }

    private Task<string?> ExcelAsync(string? relative) => app.Db(_ =>
    {
        using var scope = app.Factory.Services.CreateScope();
        return Task.FromResult(relative is null ? null : scope.ServiceProvider.GetRequiredService<UploadService>().ResolvePrivate(relative));
    });

    [Fact]
    public async Task BR75_close_requires_all_settlements_approved_or_reason()
    {
        const int m = 1;
        try
        {
            var reps = new List<AppUser>();
            for (var i = 0; i < 3; i++) reps.Add((await RepSellingAsync(m)).Rep);
            await ApproveAsync(reps[0], m);
            await ApproveAsync(reps[1], m);

            var (none, error) = await CloseAsync(m);
            Assert.Null(none);
            Assert.Equal("Còn 1 đối chiếu tháng chưa duyệt. Ghi lý do nếu vẫn muốn chốt.", error);
            var list = await AsAsync(Analyst, (svc, _) => svc.GetChecklistAsync(Y, m));
            Assert.Equal((2, 3), (list.ApprovedSettlements, list.TotalReps));
            Assert.Contains(reps[2].FullName, list.UnapprovedReps);

            var (close, err2) = await CloseAsync(m, "Chuyên viên nghỉ ốm, duyệt sau");
            Assert.Null(err2);
            Assert.Equal((MonthCloseStatus.Closed, 1, "Chuyên viên nghỉ ốm, duyệt sau"), (close!.Status, close.Version, close.CloseNote));
        }
        finally { await Cleanup(m); }
    }

    [Fact]
    public async Task BR75_close_blocked_when_documents_changed_after_approval()
    {
        const int m = 2;
        try
        {
            var (rep, visit) = await RepSellingAsync(m);
            await ApproveAsync(rep, m);
            await app.Db(db => db.VisitLines.Where(l => l.VisitId == visit).ExecuteUpdateAsync(x => x.SetProperty(l => l.Quantity, 12)));
            var (close, error) = await CloseAsync(m, "vẫn chốt");
            Assert.Null(close);
            Assert.Contains(rep.FullName, error);
            Assert.Contains("đã duyệt nhưng số liệu đã thay đổi", error);
        }
        finally { await Cleanup(m); }
    }

    [Fact]
    public async Task BR75_close_saves_snapshot_and_excel()
    {
        const int m = 3;
        try
        {
            var (rep, _) = await RepSellingAsync(m, 1200);
            await ApproveAsync(rep, m);
            var (close, error) = await CloseAsync(m);
            Assert.Null(error);
            var snap = JsonSerializer.Deserialize<MonthSnapshot>(close!.Snapshot!, MonthCloseService.Json)!;
            Assert.Equal(1, snap.SchemaVersion);
            var row = Assert.Single(snap.Reps, r => r.RepId == rep.Id);
            Assert.Equal((1200, 1, 1), (row.Quantity, row.Visits, row.DaysWorked));
            Assert.NotNull(row.SettlementId);
            Assert.Equal($"reports/TongHop_{Y}-03_v1.xlsx", close.ExcelPath);
            Assert.NotNull(await ExcelAsync(close.ExcelPath));
        }
        finally { await Cleanup(m); }
    }

    [Fact]
    public async Task BR75_after_close_all_roles_blocked()
    {
        const int m = 4;
        try
        {
            var (rep, visit) = await RepSellingAsync(m);
            Assert.Null((await CloseAsync(m, "thử")).Error);
            foreach (var who in new[] { rep.PhoneNumber!, Analyst, Admin })
            {
                await using var scope = app.ScopeAs(await app.UserIdAsync(who));
                var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
                var v = await db.Visits.SingleAsync(x => x.Id == visit);
                v.Note = "sửa sau chốt";
                await Assert.ThrowsAsync<MonthLockedException>(() => db.SaveChangesAsync());
            }
            using var _ = app.Clock.Freeze(Now);
            Assert.True(await app.AsUser<IPeriodLock, bool>(rep.Id, (l, _) => l.IsMonthClosedAsync(new DateOnly(Y, m, 10))));
        }
        finally { await Cleanup(m); }
    }

    [Fact]
    public async Task BR76_only_admin_reopens_with_reason()
    {
        const int m = 5;
        try
        {
            await RepSellingAsync(m);
            Assert.Null((await CloseAsync(m, "thử")).Error);
            await Assert.ThrowsAsync<ForbiddenException>(() => ReopenAsync(m, "muốn sửa", Analyst));
            Assert.Equal("Phải ghi lý do mở sổ.", await ReopenAsync(m, "  "));
            Assert.Null(await ReopenAsync(m, "Sửa phiếu nhận ghi nhầm"));

            var row = await app.Db(db => db.MonthCloses.SingleAsync(c => c.Year == Y && c.Month == m));
            Assert.Equal((MonthCloseStatus.Open, "Sửa phiếu nhận ghi nhầm"), (row.Status, row.ReopenReason));
            Assert.True(await app.Db(db => db.AuditLogs.AnyAsync(a => a.Entity == nameof(MonthClose) && a.Key == $"{Y}-{m:00}" && a.Reason == "Sửa phiếu nhận ghi nhầm")));
        }
        finally { await Cleanup(m); }
    }

    [Fact]
    public async Task BR76_reclose_creates_new_snapshot_version()
    {
        const int m = 6;
        try
        {
            await RepSellingAsync(m);
            var (first, _) = await CloseAsync(m, "thử");
            Assert.Null(await ReopenAsync(m, "mở để sửa"));
            var (second, error) = await CloseAsync(m, "chốt lại");
            Assert.Null(error);
            Assert.Equal((1, 2), (first!.Version, second!.Version));
            Assert.EndsWith("_v2.xlsx", second.ExcelPath);
            Assert.NotNull(await ExcelAsync(first.ExcelPath));
            Assert.NotNull(await ExcelAsync(second.ExcelPath));
        }
        finally { await Cleanup(m); }
    }

    [Fact]
    public async Task BR75_handler_failure_rolls_back_close()
    {
        const int m = 7;
        try
        {
            await RepSellingAsync(m);
            await Assert.ThrowsAsync<InvalidOperationException>(() => CloseAsync(m, "thử", handlers: [new Failing()]));
            Assert.False(await app.Db(db => db.MonthCloses.AnyAsync(c => c.Year == Y && c.Month == m && c.Status == MonthCloseStatus.Closed)));
            Assert.Null(await ExcelAsync($"reports/TongHop_{Y}-07_v1.xlsx"));
        }
        finally { await Cleanup(m); }
    }

    [Fact]
    public async Task BR75_cannot_close_running_month_and_analyst_without_permission_forbidden()
    {
        using (app.Clock.Freeze(Vn(Y, 8, 20)))
        {
            await using var scope = app.ScopeAs(await app.UserIdAsync(Analyst));
            var sp = scope.ServiceProvider;
            var svc = ActivatorUtilities.CreateInstance<MonthCloseService>(sp, (IEnumerable<IMonthClosedHandler>)Array.Empty<IMonthClosedHandler>());
            Assert.Equal(MonthCloseService.NotOver, (await svc.CloseAsync(await sp.GetRequiredService<ScopeService>().CurrentAsync(), Y, 8, "x")).Error);
        }
        await Assert.ThrowsAsync<ForbiddenException>(() => CloseAsync(8, "x", Supervisor));
    }

    [Fact]
    public async Task BR116_close_finalizes_kpi_and_reopen_unfinalizes()
    {
        const int m = 9;
        try
        {
            var (rep, _) = await RepSellingAsync(m);
            var (close, error) = await AsAsync(Analyst, (svc, s) => svc.CloseAsync(s, Y, m, "thử"));
            Assert.Null(error);
            Assert.True(await app.Db(db => db.KpiResults.Where(r => r.RepId == rep.Id && r.Year == Y && r.Month == m).AllAsync(r => r.IsFinal)));
            Assert.True(await app.Db(db => db.KpiMonthlyScores.AnyAsync(r => r.RepId == rep.Id && r.Year == Y && r.Month == m && r.IsFinal)));
            Assert.Null(await AsAsync(Admin, (svc, s) => svc.ReopenAsync(s, Y, m, "mở lại")));
            Assert.False(await app.Db(db => db.KpiMonthlyScores.AnyAsync(r => r.RepId == rep.Id && r.Year == Y && r.Month == m && r.IsFinal)));
        }
        finally { await Cleanup(m); }
    }

    [Fact]
    public async Task A16_page_shows_checklist_and_closes_with_reason()
    {
        const int m = 10;
        try
        {
            var (rep, _) = await RepSellingAsync(m);
            using var _ = app.Clock.Freeze(Now);
            var c = await app.ClientAsync(Analyst);
            var url = $"/admin/cuoi-thang/chot-so?thang={Y}-{m}";
            var html = WebUtility.HtmlDecode(await c.GetStringAsync(url));
            Assert.Contains("Điều kiện chốt sổ", html);
            Assert.Contains("Còn 1 đối chiếu tháng chưa duyệt", html);
            Assert.Contains("Chốt sổ tháng 10", html);
            Assert.Contains("Báo cáo tổng hợp tháng 10/2033", html);
            Assert.DoesNotContain("Mở sổ tháng", html);

            var r = await TestHttp.PostFormAsync(c, $"/admin/cuoi-thang/chot-so?thang={Y}-{m}&handler=Close", new() { ["lyDo"] = "Chuyên viên chưa ký" });
            Assert.True(r.StatusCode is HttpStatusCode.Redirect or HttpStatusCode.OK);
            Assert.True(await app.Db(db => db.MonthCloses.AnyAsync(x => x.Year == Y && x.Month == m && x.Status == MonthCloseStatus.Closed)));
            Assert.Equal(HttpStatusCode.Forbidden, (await TestHttp.PostFormAsync(c, $"/admin/cuoi-thang/chot-so?thang={Y}-{m}&handler=Reopen", new() { ["lyDo"] = "x" })).StatusCode);
            var file = await c.GetAsync($"/admin/cuoi-thang/chot-so?thang={Y}-{m}&handler=ClosedFile");
            Assert.Equal(HttpStatusCode.OK, file.StatusCode);
            Assert.Contains("_v1.xlsx", file.Content.Headers.ContentDisposition!.FileNameStar ?? file.Content.Headers.ContentDisposition.FileName);

            var admin = await app.ClientAsync(Admin);
            Assert.Contains("Mở sổ tháng 10", WebUtility.HtmlDecode(await admin.GetStringAsync(url)));
            var sup = await app.ClientAsync("0912000006");
            var supHtml = WebUtility.HtmlDecode(await sup.GetStringAsync(url));
            Assert.DoesNotContain("Mở sổ tháng", supHtml);
            Assert.Contains("Tải Excel", supHtml); // Giám sát xem cả phòng nên tải được file tổng hợp lúc chốt (BR-51)
        }
        finally { await Cleanup(m); }
    }
}
