using FieldSalesDms.Web.Data;
using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace FieldSalesDms.Web.Services.Health;

/// <summary>/health: kết nối được CSDL (operations-security §4.3). Không cần gói HealthChecks.EntityFrameworkCore.</summary>
public sealed class DatabaseHealthCheck(AppDbContext db) : IHealthCheck
{
    public async Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken ct = default)
    {
        try { return await db.Database.CanConnectAsync(ct) ? HealthCheckResult.Healthy() : HealthCheckResult.Unhealthy("Không kết nối được CSDL"); }
        catch (Exception e) { return HealthCheckResult.Unhealthy("Không kết nối được CSDL", e); }
    }
}
