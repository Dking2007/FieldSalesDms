using System.Net;
using FieldSalesDms.Web.Domain;
using FieldSalesDms.Web.Services;
using Microsoft.Extensions.DependencyInjection;
using static FieldSalesDms.Tests.M6.KpiScenario;

namespace FieldSalesDms.Tests.M6;

/// <summary>Tiện ích chung cho test M6 Task 8–13: cấp quyền riêng, gọi service như một người, kiểm bị từ chối.</summary>
public static class M6Kit
{
    public const string Admin = "0912000001", Analyst = "0912000003";

    public static Task GrantAsync(this AppFixture app, Guid userId, string perm, bool granted = true) => Db(app, async db =>
    {
        var admin = await app.UserIdAsync(Admin);
        db.UserPermissions.Add(new UserPermission { UserId = userId, Permission = perm, Granted = granted, Reason = "Thử", CreatedAtUtc = DateTime.UtcNow, CreatedById = admin });
        await db.SaveChangesAsync();
        return 0;
    });

    /// <summary>Gọi service với phạm vi của người dùng userId (như đang đăng nhập).</summary>
    public static async Task<T> AsAsync<TService, T>(this AppFixture app, Guid userId, Func<TService, UserScope, Task<T>> act) where TService : notnull
    {
        await using var scope = app.ScopeAs(userId);
        var sp = scope.ServiceProvider;
        return await act(sp.GetRequiredService<TService>(), await sp.GetRequiredService<ScopeService>().CurrentAsync());
    }

    public static async Task<T> AsAdminAsync<TService, T>(this AppFixture app, Func<TService, UserScope, Task<T>> act) where TService : notnull =>
        await app.AsAsync(await app.UserIdAsync(Admin), act);

    public static void AssertDenied(HttpResponseMessage r)
    {
        Assert.Equal(HttpStatusCode.Redirect, r.StatusCode);
        Assert.StartsWith("/account/access-denied", r.Headers.Location!.PathAndQuery, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>Ghi thẳng điểm tháng (và điểm từng KPI) cho chuyên viên, để test bảng xếp loại không phải dựng cả tháng phiếu.</summary>
    public static Task ScoreAsync(this AppFixture app, Guid repId, int year, int month, decimal? total, int workingDays, bool isNew = false, string? grade = null,
        params (string Code, decimal? Score)[] kpis) => Db(app, async db =>
    {
        db.KpiMonthlyScores.Add(new KpiMonthlyScore
        {
            RepId = repId, Year = year, Month = month, TotalScore = total, WorkingDays = workingDays, IsNewRep = isNew,
            Grade = grade ?? KpiFormulas.Grade(total, [90, 75, 60]), AsOf = new DateOnly(year, month, 1).AddMonths(1).AddDays(-1), ComputedAtUtc = DateTime.UtcNow,
        });
        foreach (var (code, score) in kpis) db.KpiResults.Add(new KpiResult { RepId = repId, Year = year, Month = month, KpiCode = code, Score = score });
        await db.SaveChangesAsync();
        return 0;
    });
}
