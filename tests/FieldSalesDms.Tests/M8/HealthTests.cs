using System.Net;
using System.Text.Json;
using FieldSalesDms.Web.Services;
using FieldSalesDms.Web.Services.Health;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace FieldSalesDms.Tests.M8;

/// <summary>M8 Task 9: /healthz chỉ sống/chết; /health từng mục cho máy giám sát, không lộ chi tiết, chỉ cho máy được phép.</summary>
[Collection(nameof(AppCollection))]
public class HealthTests(AppFixture app)
{
    /// <summary>Đặt địa chỉ người gọi theo header X-Test-Remote, chạy trước mọi middleware của ứng dụng.</summary>
    private sealed class FakeRemote : IStartupFilter
    {
        public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next) => a =>
        {
            a.Use((ctx, n) =>
            {
                if (ctx.Request.Headers.TryGetValue("X-Test-Remote", out var ip)) ctx.Connection.RemoteIpAddress = IPAddress.Parse(ip!);
                return n(ctx);
            });
            next(a);
        };
    }

    private sealed record Paths(string Status, string Anchor);

    private (WebApplicationFactory<Program> App, Paths Paths) NewApp(params (string, string)[] extra)
    {
        var root = Path.Combine(app.KeysPath, "health-" + TestData.Unique());
        var p = new Paths(Path.Combine(root, "backup"), Path.Combine(root, "anchor"));
        Directory.CreateDirectory(p.Status);
        var f = app.NewApp("Testing", [("Backup:StatusPath", p.Status), ("AuditChain:AnchorPath", p.Anchor), .. extra])
            .WithWebHostBuilder(b => b.ConfigureTestServices(s => s.AddSingleton<IStartupFilter>(new FakeRemote())));
        return (f, p);
    }

    private static async Task<(HttpStatusCode Code, string Status, Dictionary<string, string> Checks, string Raw)> Health(WebApplicationFactory<Program> f, string? remote = null, string? forwardedFor = null)
    {
        var req = new HttpRequestMessage(HttpMethod.Get, "/health");
        if (remote is not null) req.Headers.Add("X-Test-Remote", remote);
        if (forwardedFor is not null) req.Headers.Add("X-Forwarded-For", forwardedFor);
        var r = await f.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false, BaseAddress = TestHttp.Https }).SendAsync(req);
        var raw = await r.Content.ReadAsStringAsync();
        if (r.StatusCode == HttpStatusCode.NotFound) return (r.StatusCode, "", [], raw);
        using var json = JsonDocument.Parse(raw);
        return (r.StatusCode, json.RootElement.GetProperty("status").GetString()!,
            json.RootElement.GetProperty("checks").EnumerateObject().ToDictionary(p => p.Name, p => p.Value.GetString()!), raw);
    }

    [Fact]
    public async Task Healthz_stays_healthy_when_a_nightly_job_is_late()
    {
        var (f, p) = NewApp();
        await using var _ = f;
        await File.WriteAllTextAsync(Path.Combine(p.Status, "last-success"), DateTime.UtcNow.ToString("O"));

        // CSDL mới, job đêm chưa chạy ngày nào: trễ
        var live = await f.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = TestHttp.Https }).GetAsync("/healthz");
        Assert.Equal(HttpStatusCode.OK, live.StatusCode);
        Assert.Equal("Healthy", await live.Content.ReadAsStringAsync());

        var h = await Health(f);
        Assert.Equal(HttpStatusCode.OK, h.Code);
        Assert.Equal("Degraded", h.Status);
        Assert.Equal("Degraded", h.Checks["jobs"]);
        Assert.Equal("Healthy", h.Checks["database"]);
        Assert.Equal("Healthy", h.Checks["backup"]);
        Assert.Equal("Healthy", h.Checks["audit_chain"]);
        Assert.Equal("Healthy", h.Checks["archive"]);
        Assert.Contains("disk", h.Checks.Keys);
    }

    [Fact]
    public async Task Health_reports_degraded_when_backup_older_than_26_hours()
    {
        var (f, p) = NewApp();
        await using var _ = f;
        var file = Path.Combine(p.Status, "last-success");

        Assert.Equal("Degraded", (await Health(f)).Checks["backup"]); // chưa sao lưu lần nào
        await File.WriteAllTextAsync(file, DateTime.UtcNow.AddHours(-27).ToString("yyyy-MM-ddTHH:mm:ssZ") + "\n");
        Assert.Equal("Degraded", (await Health(f)).Checks["backup"]);
        await File.WriteAllTextAsync(file, DateTime.UtcNow.AddHours(-25).ToString("yyyy-MM-ddTHH:mm:ssZ") + "\n");
        Assert.Equal("Healthy", (await Health(f)).Checks["backup"]);
    }

    [Fact]
    public async Task Health_reports_unhealthy_when_audit_chain_broken()
    {
        var (f, p) = NewApp();
        await using (f)
        {
            Assert.Equal("Healthy", (await Health(f)).Checks["audit_chain"]);
            f.Services.GetRequiredService<AuditChainState>().Last = new AuditChainResult(false, 42, 50, "abc");
            var h = await Health(f);
            Assert.Equal(HttpStatusCode.ServiceUnavailable, h.Code);
            Assert.Equal("Unhealthy", h.Status);
            Assert.Equal("Unhealthy", h.Checks["audit_chain"]);
        }

        // Khởi động lại trước lần kiểm đầu: đọc tệp mốc mới nhất do AuditChainJob ghi
        Directory.CreateDirectory(p.Anchor);
        await File.WriteAllTextAsync(Path.Combine(p.Anchor, "2026-12-15.txt"), "last_id=10\nok=true\n");
        await File.WriteAllTextAsync(Path.Combine(p.Anchor, "2026-12-16.txt"), "last_id=12\nok=false\nfirst_broken_id=11\n");
        await using var again = app.NewApp("Testing", ("Backup:StatusPath", p.Status), ("AuditChain:AnchorPath", p.Anchor));
        Assert.Equal("Unhealthy", (await Health(again)).Checks["audit_chain"]);
    }

    [Fact]
    public async Task Health_hides_internal_details()
    {
        var (f, _) = NewApp();
        await using (f)
        {
            var h = await Health(f, remote: "127.0.0.1");
            Assert.Equal(HttpStatusCode.OK, h.Code);
            foreach (var leak in new[] { "Job", "chưa", "description", "Exception", "/tmp", "Host=" }) Assert.DoesNotContain(leak, h.Raw);

            // Máy khác trong mạng: không thấy; lớp HTTPS trên máy chủ chuyển tiếp yêu cầu của máy khác: cũng không thấy
            Assert.Equal(HttpStatusCode.NotFound, (await Health(f, remote: "100.64.0.7")).Code);
            Assert.Equal(HttpStatusCode.NotFound, (await Health(f, remote: "127.0.0.1", forwardedFor: "100.64.0.7")).Code);
            Assert.Equal(HttpStatusCode.OK, (await f.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = TestHttp.Https })
                .SendAsync(new HttpRequestMessage(HttpMethod.Get, "/healthz") { Headers = { { "X-Test-Remote", "100.64.0.7" } } })).StatusCode);
        }

        // Máy giám sát được khai báo
        var (allowed, _) = NewApp(("Health:AllowedNetworks:0", "100.64.0.7/32"));
        await using (allowed)
        {
            Assert.Equal(HttpStatusCode.OK, (await Health(allowed, remote: "127.0.0.1", forwardedFor: "100.64.0.7")).Code);
            Assert.Equal(HttpStatusCode.NotFound, (await Health(allowed, remote: "100.64.0.8")).Code);
        }
    }

    [Fact]
    public void Health_disk_warns_below_20_and_fails_below_10_percent()
    {
        Assert.Equal(HealthStatus.Healthy, DiskHealthCheck.Evaluate(50, 100));
        Assert.Equal(HealthStatus.Degraded, DiskHealthCheck.Evaluate(19, 100));
        Assert.Equal(HealthStatus.Unhealthy, DiskHealthCheck.Evaluate(9, 100));
        Assert.True(HealthEndpoints.Allowed(IPAddress.IPv6Loopback, []));
        Assert.True(HealthEndpoints.Allowed(IPAddress.Parse("::ffff:100.64.0.7"), ["100.64.0.0/10"]));
        Assert.False(HealthEndpoints.Allowed(IPAddress.Parse("192.168.1.20"), ["100.64.0.0/10"]));
    }
}
