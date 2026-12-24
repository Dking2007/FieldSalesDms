using System.Globalization;
using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace FieldSalesDms.Web.Services.Health;

/// <summary>
/// /health: bản sao lưu thành công gần nhất không quá 26 giờ (sao lưu chạy 03:30 mỗi đêm, cho trễ 2 giờ).
/// Đọc tệp <c>{Backup:StatusPath}/last-success</c> do deploy/backup/backup.sh ghi (giờ UTC dạng ISO 8601). Chưa có tệp: cảnh báo.
/// </summary>
public sealed class BackupAgeHealthCheck(IConfiguration config, IWebHostEnvironment env, TimeProvider time) : IHealthCheck
{
    public static readonly TimeSpan MaxAge = TimeSpan.FromHours(26);

    public async Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken ct = default)
    {
        var file = Path.Combine(Path.GetFullPath(Path.Combine(env.ContentRootPath, config["Backup:StatusPath"] ?? "backup")), "last-success");
        if (!File.Exists(file)) return HealthCheckResult.Degraded("Chưa có bản sao lưu thành công");
        var text = (await File.ReadAllTextAsync(file, ct)).Trim();
        if (!DateTimeOffset.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var at))
            return HealthCheckResult.Degraded("Không đọc được giờ sao lưu");
        return time.GetUtcNow() - at > MaxAge ? HealthCheckResult.Degraded("Bản sao lưu quá cũ") : HealthCheckResult.Healthy();
    }
}
