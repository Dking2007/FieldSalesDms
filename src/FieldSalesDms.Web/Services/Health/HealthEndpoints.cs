using System.Net;
using System.Text.Json;
using FieldSalesDms.Web.Jobs;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace FieldSalesDms.Web.Services.Health;

/// <summary>
/// /healthz: chỉ sống/chết (release.sh chờ 200), không chạy kiểm tra nào, để một job đêm trễ không làm quay lui bản phát hành.
/// /health: từng mục (CSDL, ổ đĩa, tuổi bản sao lưu, job đêm, chuỗi băm nhật ký, gói lưu trữ) cho máy giám sát (operations-security §4.3).
/// Trả JSON chỉ gồm tên mục và Healthy/Degraded/Unhealthy, không mô tả hay lỗi bên trong; Unhealthy trả 503.
/// Chỉ trả cho máy chủ tự gọi (loopback) hoặc máy trong <c>Health:AllowedNetworks</c> (ví dụ "100.64.0.0/10" hoặc IP máy giám sát);
/// địa chỉ xét là địa chỉ người gọi thật, sau khi đọc X-Forwarded-For từ lớp HTTPS chạy trên cùng máy. Máy khác: 404.
/// </summary>
public static class HealthEndpoints
{
    public const string Tag = "ready";

    public static IServiceCollection AddAppHealthChecks(this IServiceCollection s)
    {
        s.AddHealthChecks()
            .AddCheck<DatabaseHealthCheck>("database", tags: [Tag])
            .AddCheck<DiskHealthCheck>("disk", tags: [Tag])
            .AddCheck<BackupAgeHealthCheck>("backup", tags: [Tag])
            .AddCheck<JobsHealthCheck>("jobs", tags: [Tag])
            .AddCheck<AuditChainHealthCheck>("audit_chain", tags: [Tag])
            .AddCheck<ArchiveIntegrityHealthCheck>("archive", tags: [Tag]);
        return s;
    }

    public static bool Allowed(IPAddress? remote, IEnumerable<string> networks)
    {
        if (remote is null || IPAddress.IsLoopback(remote)) return true; // trong tiến trình hoặc qua unix socket, hoặc chính máy chủ
        if (remote.IsIPv4MappedToIPv6) remote = remote.MapToIPv4();
        return networks.Any(n => IPNetwork.TryParse(n.Trim(), out var net) && net.Contains(remote));
    }

    public static WebApplication MapAppHealth(this WebApplication app)
    {
        app.MapHealthChecks("/healthz", new HealthCheckOptions { Predicate = _ => false }).AllowAnonymous();
        var networks = app.Configuration.GetSection("Health:AllowedNetworks").Get<string[]>() ?? [];
        app.MapHealthChecks("/health", new HealthCheckOptions
        {
            Predicate = c => c.Tags.Contains(Tag),
            ResponseWriter = WriteAsync,
        }).AllowAnonymous().AddEndpointFilter(networks);
        return app;
    }

    private static IEndpointConventionBuilder AddEndpointFilter(this IEndpointConventionBuilder b, string[] networks)
    {
        b.Add(e =>
        {
            var inner = e.RequestDelegate!;
            e.RequestDelegate = ctx =>
            {
                if (Allowed(ctx.Connection.RemoteIpAddress, networks)) return inner(ctx);
                ctx.Response.StatusCode = StatusCodes.Status404NotFound;
                return Task.CompletedTask;
            };
        });
        return b;
    }

    private static Task WriteAsync(HttpContext ctx, HealthReport report)
    {
        ctx.Response.ContentType = "application/json; charset=utf-8";
        ctx.Response.Headers.CacheControl = "no-store";
        return ctx.Response.WriteAsync(JsonSerializer.Serialize(new
        {
            status = report.Status.ToString(),
            checks = report.Entries.ToDictionary(e => e.Key, e => e.Value.Status.ToString()),
        }));
    }
}
