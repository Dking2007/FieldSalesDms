using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace FieldSalesDms.Web.Services.Health;

/// <summary>
/// /health: kết quả kiểm chuỗi băm nhật ký gần nhất (AuditChainJob 03:15). Sau khi khởi động lại, trước lần kiểm đầu tiên,
/// đọc tệp mốc mới nhất trong <c>AuditChain:AnchorPath</c>. Chưa kiểm lần nào: coi là tốt (máy mới cài).
/// </summary>
public sealed class AuditChainHealthCheck(AuditChainState state, IConfiguration config, IWebHostEnvironment env) : IHealthCheck
{
    public async Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken ct = default)
    {
        if (state.Last is { } last) return last.Ok ? HealthCheckResult.Healthy() : HealthCheckResult.Unhealthy("Chuỗi băm nhật ký bị đứt");
        var dir = Path.GetFullPath(Path.Combine(env.ContentRootPath, config["AuditChain:AnchorPath"] ?? "audit-anchor"));
        var latest = Directory.Exists(dir) ? Directory.GetFiles(dir, "*.txt").OrderDescending().FirstOrDefault() : null;
        if (latest is null) return HealthCheckResult.Healthy("Chưa kiểm lần nào");
        var lines = await File.ReadAllLinesAsync(latest, ct);
        return lines.Contains("ok=false") ? HealthCheckResult.Unhealthy("Chuỗi băm nhật ký bị đứt") : HealthCheckResult.Healthy();
    }
}
