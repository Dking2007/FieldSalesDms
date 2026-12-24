using FieldSalesDms.Web.Services;
using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace FieldSalesDms.Web.Jobs;

/// <summary>Degraded khi có job còn ngày đến hạn từ hôm qua trở về trước chưa chạy xong (ops-security 2.9). M8 chuyển sang /health.</summary>
public sealed class JobsHealthCheck(JobRunner runner, IEnumerable<IScheduledJob> jobs, IClock clock) : IHealthCheck
{
    public async Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken ct = default)
    {
        var yesterday = clock.BusinessDate(clock.UtcNow).AddDays(-1);
        var late = new List<string>();
        foreach (var job in jobs)
            if ((await runner.DueDatesAsync(job, ct, maxAttempts: int.MaxValue)).Any(d => d <= yesterday)) late.Add(job.Name);
        return late.Count == 0 ? HealthCheckResult.Healthy() : HealthCheckResult.Degraded("Job chưa chạy xong: " + string.Join(", ", late));
    }
}
