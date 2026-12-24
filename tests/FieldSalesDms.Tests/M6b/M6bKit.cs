using FieldSalesDms.Tests.M4;
using FieldSalesDms.Tests.M7;
using FieldSalesDms.Web.Domain;
using FieldSalesDms.Web.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace FieldSalesDms.Tests.M6b;

/// <summary>
/// Tiện ích chung cho test M6b. Phiên tháng khóa theo (năm, tháng) trong CSDL dùng chung và EnsureCurrentAsync đụng tới mọi phiên trước tháng hiện tại,
/// nên mỗi test dùng tháng riêng của năm 2040–2049 (không test nào khác dùng) và chỉ kiểm phiên của mình.
/// </summary>
public static class M6bKit
{
    public const string Admin = "0912000001", Supervisor = "0912000002", Analyst = "0912000003", SupervisorA = "0912000006";

    /// <summary>Giờ Việt Nam (y, m, d, h:min) đổi ra UTC.</summary>
    public static DateTime Vn(int y, int m, int d, int h = 10, int min = 0) => new DateTime(y, m, d, h, min, 0, DateTimeKind.Utc).AddHours(-7);

    public static Task<int> AddSessionAsync(this AppFixture app, int year, int month, SessionStatus status, DateTime? publishedAtUtc = null) => app.Db(async db =>
    {
        var s = new MonthSession { Year = year, Month = month, Status = status, PublishedAtUtc = publishedAtUtc, CreatedAtUtc = DateTime.UtcNow };
        db.MonthSessions.Add(s);
        await db.SaveChangesAsync();
        return s.Id;
    });

    public static Task<MonthSession?> SessionAsync(this AppFixture app, int year, int month) =>
        app.Db(db => db.MonthSessions.AsNoTracking().Include(s => s.Directives).FirstOrDefaultAsync(s => s.Year == year && s.Month == month));

    /// <summary>Gọi service như người dùng phone (đang đăng nhập).</summary>
    public static async Task<T> AsAsync<TService, T>(this AppFixture app, string phone, Func<TService, UserScope, Task<T>> act) where TService : notnull
    {
        await using var scope = app.ScopeAs(await app.UserIdAsync(phone));
        var sp = scope.ServiceProvider;
        return await act(sp.GetRequiredService<TService>(), await sp.GetRequiredService<ScopeService>().CurrentAsync());
    }

    /// <summary>Gọi service không có người đăng nhập (như job đêm).</summary>
    public static async Task<T> SystemAsync<TService, T>(this AppFixture app, Func<TService, Task<T>> act) where TService : notnull
    {
        await using var scope = app.Factory.Services.CreateAsyncScope();
        return await act(scope.ServiceProvider.GetRequiredService<TService>());
    }

    public static Task<MonthSession> EnsureAsync(this AppFixture app) => app.SystemAsync<MonthSessionService, MonthSession>(s => s.EnsureCurrentAsync());
}

/// <summary>
/// Số liệu mẫu của plan M6b task 4 trong tháng (Y, M): chuyên viên mới, một sản phẩm; nhận 1.000 ngày 5, bán 820 ngày 12 → sổ 180; kiểm kê đếm 178.
/// Tháng sau: nhận 300 ngày 5, bán 250 ngày 10.
/// </summary>
public sealed record StockScenario(AppFixture App, int Y, int M, AppUser Rep, int Product, int Outlet)
{
    public (int Year, int Month) Next => MonthSessionService.Next(Y, M);

    public static async Task<StockScenario> CreateAsync(AppFixture app, int y, int m, bool count = true, int counted = 178)
    {
        var rep = await app.NewRepAsync();
        var p = (await app.NewProductAsync()).Id;
        var o = await app.NewOutletAtAsync(rep.Id);
        await app.InsertReceiptAsync(rep, new DateOnly(y, m, 5), p, qty: 1000);
        await app.InsertVisitAsync(rep.Id, o, lines: [(p, 820)], visitedAtUtc: M6bKit.Vn(y, m, 12));
        if (count) await app.InsertCountAsync(rep, y, m, null, (p, 180, counted));
        return new(app, y, m, rep, p, o);
    }

    public async Task NextMonthActivityAsync()
    {
        var (ny, nm) = Next;
        await App.InsertReceiptAsync(Rep, new DateOnly(ny, nm, 5), Product, qty: 300);
        await App.InsertVisitAsync(Rep.Id, Outlet, lines: [(Product, 250)], visitedAtUtc: M6bKit.Vn(ny, nm, 10));
    }

    /// <summary>Đối chiếu tháng: lập nháp, phiếu điều chỉnh theo kiểm kê (ghi ngày cuối tháng), rồi đặt Đã duyệt với mã băm số hiện tại.</summary>
    public async Task SettleAsync()
    {
        using var _ = App.Clock.Freeze(M6bKit.Vn(Next.Year, Next.Month, 2));
        await using var scope = App.ScopeAs(await App.UserIdAsync(M6bKit.Analyst));
        var sp = scope.ServiceProvider;
        var svc = sp.GetRequiredService<SettlementService>();
        var s = await sp.GetRequiredService<ScopeService>().CurrentAsync();
        var st = await svc.CreateOrRefreshDraftAsync(Rep.Id, Y, M);
        var (_, error) = await svc.CreateCorrectionAsync(s, st.Id);
        Assert.True(error is null || error == SettlementService.NothingToCorrect, error);
        var hash = SettlementService.Hash(await svc.ComputeAsync(Rep.Id, Y, M, st.Id));
        await App.Db(db => db.MonthlySettlements.Where(x => x.Id == st.Id).ExecuteUpdateAsync(x => x
            .SetProperty(v => v.Status, SettlementStatus.Approved).SetProperty(v => v.ApprovedLinesHash, hash).SetProperty(v => v.ApprovedAtUtc, DateTime.UtcNow)));
    }

    /// <summary>Chốt sổ tháng (Y, M) như Tổng hợp, chỉ với handler phiên tháng (không tính KPI cả CSDL dùng chung). extra: handler thêm.</summary>
    public Task<string?> CloseAsync(params IMonthClosedHandler[] extra) => App.CloseMonthWithSessionAsync(Y, M, extra);

    public Task<string?> ReopenAsync() => App.ReopenMonthWithSessionAsync(Y, M);

    public async Task<SessionOpeningStock?> OpeningAsync()
    {
        var (ny, nm) = Next;
        return await App.Db(db => db.SessionOpeningStocks.AsNoTracking()
            .FirstOrDefaultAsync(o => o.RepId == Rep.Id && o.ProductId == Product && db.MonthSessions.Any(s => s.Id == o.SessionId && s.Year == ny && s.Month == nm)));
    }

    /// <summary>Tính lại tồn đầu phiên tháng sau (như job đêm).</summary>
    public async Task RefreshAsync()
    {
        var id = await NextSessionIdAsync();
        await App.SystemAsync<SessionStockService, int>(async s => { await s.RefreshOpeningAsync(id); return 0; });
    }

    /// <summary>Phiên tháng sau; chưa có thì tạo (Đang chạy).</summary>
    public Task<int> NextSessionIdAsync()
    {
        var (ny, nm) = Next;
        return App.Db(async db =>
        {
            var s = await db.MonthSessions.FirstOrDefaultAsync(x => x.Year == ny && x.Month == nm);
            if (s is null) { db.MonthSessions.Add(s = new MonthSession { Year = ny, Month = nm, Status = SessionStatus.Open, CreatedAtUtc = DateTime.UtcNow }); await db.SaveChangesAsync(); }
            return s.Id;
        });
    }
}

public static class M6bCloseKit
{
    private static DateTime After(int y, int m) => M6bKit.Vn(MonthSessionService.Next(y, m).Year, MonthSessionService.Next(y, m).Month, 3);

    public static async Task<string?> CloseMonthWithSessionAsync(this AppFixture app, int y, int m, params IMonthClosedHandler[] extra)
    {
        using var _ = app.Clock.Freeze(After(y, m));
        await using var scope = app.ScopeAs(await app.UserIdAsync(M6bKit.Analyst));
        var sp = scope.ServiceProvider;
        IMonthClosedHandler[] handlers = [ActivatorUtilities.CreateInstance<MonthSessionClosedHandler>(sp), .. extra];
        var svc = ActivatorUtilities.CreateInstance<MonthCloseService>(sp, (IEnumerable<IMonthClosedHandler>)handlers);
        var (_, error) = await svc.CloseAsync(await sp.GetRequiredService<ScopeService>().CurrentAsync(), y, m, "Thử chốt sổ");
        return error;
    }

    public static async Task<string?> ReopenMonthWithSessionAsync(this AppFixture app, int y, int m)
    {
        using var _ = app.Clock.Freeze(After(y, m));
        await using var scope = app.ScopeAs(await app.UserIdAsync(M6bKit.Admin));
        var sp = scope.ServiceProvider;
        IMonthClosedHandler[] handlers = [ActivatorUtilities.CreateInstance<MonthSessionClosedHandler>(sp)];
        var svc = ActivatorUtilities.CreateInstance<MonthCloseService>(sp, (IEnumerable<IMonthClosedHandler>)handlers);
        return await svc.ReopenAsync(await sp.GetRequiredService<ScopeService>().CurrentAsync(), y, m, "Sửa kiểm kê");
    }
}
