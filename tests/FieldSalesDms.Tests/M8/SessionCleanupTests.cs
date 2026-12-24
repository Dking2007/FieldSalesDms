using FieldSalesDms.Web.Data;
using FieldSalesDms.Web.Domain;
using FieldSalesDms.Web.Jobs;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace FieldSalesDms.Tests.M8;

/// <summary>BR-203: job đêm dọn phiên đăng nhập đã đóng, hết hạn hoặc bỏ lâu; phiên đang dùng giữ nguyên.</summary>
[Collection(nameof(AppCollection))]
public class SessionCleanupTests(AppFixture app)
{
    [Fact]
    public async Task BR203_nightly_job_purges_old_closed_and_expired_sessions()
    {
        var u = await app.NewUserAsync(AppRoles.Rep, app.BranchAId);
        var now = DateTime.UtcNow;
        UserSession S(string label, int createdDaysAgo, int lastSeenDaysAgo, int expiresInDays, int? revokedDaysAgo = null) => new()
        {
            Id = Guid.NewGuid(), UserId = u.Id, DeviceLabel = label, Ticket = [1],
            CreatedAtUtc = now.AddDays(-createdDaysAgo), LastSeenAtUtc = now.AddDays(-lastSeenDaysAgo), ExpiresAtUtc = now.AddDays(expiresInDays),
            RevokedAtUtc = revokedDaysAgo is { } r ? now.AddDays(-r) : null, RevokedById = revokedDaysAgo is null ? null : u.Id,
        };
        using (var scope = app.Factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            db.UserSessions.AddRange(
                S("đang dùng", 3, 0, 27),
                S("vừa đăng xuất", 10, 5, 20, revokedDaysAgo: 5),
                S("đăng xuất lâu", 60, 40, -10, revokedDaysAgo: 40),
                S("hết hạn lâu", 70, 65, -35),
                S("bỏ lâu", 70, 61, 5));
            await db.SaveChangesAsync();
        }

        using (var scope = app.Factory.Services.CreateScope())
        {
            var job = scope.ServiceProvider.GetServices<IScheduledJob>().OfType<KpiJob>().Single();
            await job.RunAsync(app.Clock.BusinessDate(app.Clock.UtcNow), default);
            await job.RunAsync(app.Clock.BusinessDate(app.Clock.UtcNow), default); // chạy lại không lỗi
        }

        using (var scope = app.Factory.Services.CreateScope())
        {
            var left = await scope.ServiceProvider.GetRequiredService<AppDbContext>().UserSessions.AsNoTracking()
                .Where(s => s.UserId == u.Id).Select(s => s.DeviceLabel).ToListAsync();
            Assert.Equal(["vừa đăng xuất", "đang dùng"], left.Order(StringComparer.Ordinal));
        }
    }
}
