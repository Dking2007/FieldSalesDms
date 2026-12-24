using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace FieldSalesDms.Web.Services.Health;

/// <summary>/health: chỗ trống của ổ chứa ảnh và ổ chứa bản sao lưu. Dưới 20% cảnh báo, dưới 10% lỗi.</summary>
public sealed class DiskHealthCheck(Microsoft.Extensions.Options.IOptions<StorageOptions> storage, IConfiguration config, IWebHostEnvironment env) : IHealthCheck
{
    public const double WarnBelow = 0.20, FailBelow = 0.10;

    public static HealthStatus Evaluate(long free, long total) =>
        total <= 0 ? HealthStatus.Healthy
        : (double)free / total < FailBelow ? HealthStatus.Unhealthy
        : (double)free / total < WarnBelow ? HealthStatus.Degraded
        : HealthStatus.Healthy;

    public Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken ct = default)
    {
        var paths = new[] { storage.Value.Root(env.ContentRootPath), config["Backup:Folder"] }
            .Where(p => !string.IsNullOrEmpty(p) && Directory.Exists(p)).Select(p => p!);
        var worst = HealthStatus.Healthy;
        foreach (var p in paths)
        {
            var d = new DriveInfo(Path.GetFullPath(p));
            var s = Evaluate(d.AvailableFreeSpace, d.TotalSize);
            if (s < worst) worst = s;
        }
        return Task.FromResult(new HealthCheckResult(worst, worst == HealthStatus.Healthy ? null : "Ổ đĩa sắp đầy"));
    }
}
