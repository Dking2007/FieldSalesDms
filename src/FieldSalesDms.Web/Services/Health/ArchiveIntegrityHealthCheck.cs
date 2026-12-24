using FieldSalesDms.Web.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace FieldSalesDms.Web.Services.Health;

/// <summary>/health: không gói lưu trữ nào bị ArchiveIntegrityJob đánh dấu "Bị thay đổi" (BR-164).</summary>
public sealed class ArchiveIntegrityHealthCheck(AppDbContext db) : IHealthCheck
{
    public async Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken ct = default) =>
        await db.ArchivePackages.AnyAsync(p => !p.IntegrityOk, ct)
            ? HealthCheckResult.Unhealthy("Có gói lưu trữ bị thay đổi")
            : HealthCheckResult.Healthy();
}
