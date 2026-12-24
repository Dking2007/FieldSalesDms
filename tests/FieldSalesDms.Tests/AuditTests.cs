using System.Text.Json;
using FieldSalesDms.Web.Data;
using FieldSalesDms.Web.Domain;
using FieldSalesDms.Web.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace FieldSalesDms.Tests;

[Collection(nameof(AppCollection))]
public class AuditTests(AppFixture app)
{
    [Fact]
    public async Task BR61_setting_change_writes_audit_log_with_old_new_and_reason()
    {
        using (var scope = app.Factory.Services.CreateScope())
        {
            var err = await scope.ServiceProvider.GetRequiredService<SettingService>().UpdateAsync("CheckInRadiusMeters", "250", "Vùng núi sóng GPS yếu", isAdmin: true);
            Assert.Null(err);
        }

        using var s2 = app.Factory.Services.CreateScope();
        var db = s2.ServiceProvider.GetRequiredService<AppDbContext>();
        var log = await db.AuditLogs.Where(l => l.Key == "CheckInRadiusMeters" && l.Action == AuditAction.Update).OrderByDescending(l => l.Id).FirstAsync();
        Assert.Equal("200", JsonDocument.Parse(log.OldValues!).RootElement.GetProperty("Value").GetString());
        Assert.Equal("250", JsonDocument.Parse(log.NewValues!).RootElement.GetProperty("Value").GetString());
        Assert.Equal("Vùng núi sóng GPS yếu", log.Reason);
        Assert.Equal("250", (await db.Settings.SingleAsync(x => x.Key == "CheckInRadiusMeters")).Value);
    }

    [Fact]
    public async Task BR61_audit_log_cannot_be_changed_or_deleted()
    {
        using var scope = app.Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var log = await db.AuditLogs.OrderBy(a => a.Id).FirstAsync();
        log.Reason = "sửa lén";
        await Assert.ThrowsAsync<InvalidOperationException>(() => db.SaveChangesAsync());
        db.ChangeTracker.Clear();
        db.AuditLogs.Remove(await db.AuditLogs.OrderBy(a => a.Id).FirstAsync());
        await Assert.ThrowsAsync<InvalidOperationException>(() => db.SaveChangesAsync());
    }

    [Fact]
    public async Task Supervisor_cannot_change_admin_only_setting()
    {
        using var scope = app.Factory.Services.CreateScope();
        var err = await scope.ServiceProvider.GetRequiredService<SettingService>().UpdateAsync("KpiGradeThresholds", "80,70,50", null, isAdmin: false);
        Assert.Equal("Chỉ Trưởng phòng sửa được mục này.", err);
    }

    [Fact]
    public async Task Seed_creates_all_default_settings_and_four_roles()
    {
        using var scope = app.Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        Assert.Equal(FieldSalesDms.Web.Data.Seed.DefaultSettings.All.Length, await db.Settings.CountAsync());
        Assert.Equal(4, await db.Roles.CountAsync());
    }
}
