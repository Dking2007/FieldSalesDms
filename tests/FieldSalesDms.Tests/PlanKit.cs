using FieldSalesDms.Web.Data;
using FieldSalesDms.Web.Domain;
using FieldSalesDms.Web.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace FieldSalesDms.Tests;

/// <summary>Công cụ chung cho các test kế hoạch tuần.</summary>
public static class PlanKit
{
    /// <summary>Thứ Hai của tuần 52 (21–26/12/2026).</summary>
    public static readonly DateOnly W52 = new(2026, 12, 21);

    /// <summary>Giờ Việt Nam đổi ra UTC.</summary>
    public static DateTime Vn(int month, int day, int hour = 10, int minute = 0, int second = 0) =>
        new DateTime(2026, month, day, hour, minute, second, DateTimeKind.Utc).AddHours(-7);

    public static DateOnly D(int day, int month = 12) => new(2026, month, day);

    /// <summary>Gọi PlanService như thể user đang đăng nhập.</summary>
    public static async Task<T> PlanAs<T>(this AppFixture app, AppUser user, Func<PlanService, UserScope, Task<T>> act)
    {
        await using var scope = app.ScopeAs(user.Id);
        var sp = scope.ServiceProvider;
        return await act(sp.GetRequiredService<PlanService>(), await sp.GetRequiredService<ScopeService>().CurrentAsync());
    }

    /// <summary>Đặt một ngày, hỏng thì dừng test.</summary>
    public static async Task SetDayOk(this AppFixture app, AppUser rep, DateOnly date, PlanDayType type, params int[] communes) =>
        Assert.Null(await app.PlanAs(rep, (p, s) => p.SetDayAsync(s, date, type, communes)));

    public static async Task ToggleOk(this AppFixture app, AppUser rep, DateOnly date, int outletId) =>
        Assert.Null(await app.PlanAs(rep, (p, s) => p.ToggleOutletAsync(s, date, outletId)));

    /// <summary>Kế hoạch đủ 6 ngày của tuần weekStart: mọi ngày đi bán ở commune.</summary>
    public static async Task FillWeek(this AppFixture app, AppUser rep, DateOnly weekStart, int commune)
    {
        foreach (var d in WeekMath.WorkDays(weekStart))
            await app.SetDayOk(rep, d, PlanDayType.Field, commune);
    }

    public static async Task<WeeklyPlan> LoadPlan(this AppFixture app, Guid repId, DateOnly weekStart)
    {
        using var scope = app.Factory.Services.CreateScope();
        return await scope.ServiceProvider.GetRequiredService<AppDbContext>().WeeklyPlans.AsNoTracking()
            .Include(p => p.Days).ThenInclude(d => d.Communes).Include(p => p.Days).ThenInclude(d => d.Outlets)
            .SingleAsync(p => p.RepId == repId && p.WeekStart == weekStart);
    }

    public static async Task<string> CommuneName(this AppFixture app, int id)
    {
        using var scope = app.Factory.Services.CreateScope();
        return await scope.ServiceProvider.GetRequiredService<AppDbContext>().Communes.Where(c => c.Id == id).Select(c => c.Name).SingleAsync();
    }

    /// <summary>Sửa thẳng điểm bán trong CSDL (giai đoạn, lần ghé cuối, người phụ trách, tọa độ).</summary>
    public static async Task EditOutlet(this AppFixture app, int id, Action<Outlet> edit)
    {
        using var scope = app.Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var o = await db.Outlets.SingleAsync(x => x.Id == id);
        edit(o);
        await db.SaveChangesAsync();
    }
}
