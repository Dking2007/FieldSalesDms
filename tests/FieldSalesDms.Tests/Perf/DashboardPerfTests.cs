using System.Diagnostics;
using System.Net;
using FieldSalesDms.Web.Data;
using FieldSalesDms.Web.Services;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Testcontainers.PostgreSql;
using Xunit.Abstractions;

namespace FieldSalesDms.Tests.Perf;

/// <summary>
/// CSDL riêng cho test hiệu năng (không đụng AppFixture): FIELDSALES_PERF_CONN nếu có (dữ liệu giả lập chỉ nạp một lần), không thì một container PostgreSQL mới.
/// Đồng hồ đứng ở 30/11/2026 15:00 giờ Việt Nam (ngày cuối của dữ liệu). Không đặt FIELDSALES_PERF=1 thì không làm gì.
/// </summary>
public sealed class PerfFixture : IAsyncLifetime
{
    private PostgreSqlContainer? _pg;
    public WebApplicationFactory<Program> Factory { get; private set; } = null!;
    public FakeClock Clock { get; } = new();
    public SyntheticData.Summary? Seeded { get; private set; }
    public Guid SampleRep { get; private set; }
    private readonly string _uploads = Path.Combine(Path.GetTempPath(), "bsdms-perf-" + Guid.NewGuid().ToString("N"));

    public async Task InitializeAsync()
    {
        if (!PerfFactAttribute.Enabled) return;
        var cs = Environment.GetEnvironmentVariable("FIELDSALES_PERF_CONN");
        if (string.IsNullOrEmpty(cs))
        {
            _pg = new PostgreSqlBuilder("postgres:16-alpine").Build();
            await _pg.StartAsync();
            cs = _pg.GetConnectionString();
        }
        Clock.Freeze(new DateTime(2026, 11, 30, 8, 0, 0, DateTimeKind.Utc));
        Factory = new WebApplicationFactory<Program>().WithWebHostBuilder(b =>
        {
            b.UseEnvironment("Testing");
            b.UseSetting("ConnectionStrings:Default", cs);
            b.UseSetting("Serilog:WriteTo:1:Name", "Console");
            b.UseSetting("Serilog:MinimumLevel:Default", "Warning");
            b.UseSetting("Auth:StampCheckSeconds", "0");
            b.UseSetting("Storage:UploadsPath", _uploads);
            b.UseSetting("DataProtection:KeysPath", _uploads + "-keys");
            b.UseSetting("Seed:GeoFolder", AppFixture.GeoFolder);
            b.UseSetting("Jobs:Enabled", "false");
            b.ConfigureTestServices(s =>
            {
                s.RemoveAll<IClock>();
                s.AddSingleton<IClock>(Clock);
            });
        });
        _ = Factory.Server;
        if (!await SyntheticData.ExistsAsync(Factory.Services)) Seeded = await SyntheticData.SeedAsync(Factory.Services, cs);
        using var scope = Factory.Services.CreateScope();
        SampleRep = await scope.ServiceProvider.GetRequiredService<AppDbContext>().Users.Where(u => u.FullName == "Chuyên viên giả lập 01").Select(u => u.Id).SingleAsync();
    }

    public async Task<HttpClient> AdminAsync()
    {
        var c = Factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false, BaseAddress = TestHttp.Https });
        await TestHttp.LoginAsync(c, SyntheticData.AdminPhone, SyntheticData.Password);
        return c;
    }

    public async Task DisposeAsync()
    {
        if (!PerfFactAttribute.Enabled) return;
        await Factory.DisposeAsync();
        if (_pg is not null) await _pg.DisposeAsync();
        if (Directory.Exists(_uploads)) Directory.Delete(_uploads, recursive: true);
    }
}

/// <summary>
/// Ngân sách tải trang dashboard < 2 giây với một năm dữ liệu giả lập (30 chuyên viên, 3.000 điểm bán, ~111.000 phiếu đơn).
/// Mỗi địa chỉ gọi một lần làm nóng rồi đo 5 lần (trong tiến trình, không tính mạng); mọi lần đo phải dưới 2.000 ms.
/// Chạy: <c>FIELDSALES_PERF=1 dotnet test --filter "Category=Perf"</c>.
/// </summary>
[Trait("Category", "Perf")]
public class DashboardPerfTests(PerfFixture fx, ITestOutputHelper output) : IClassFixture<PerfFixture>
{
    private const int BudgetMs = 2000;

    private async Task MeasureAsync(params string[] urls)
    {
        if (fx.Seeded is { } s)
            output.WriteLine($"Nạp dữ liệu: {s.Visits:N0} phiếu đơn, {s.Lines:N0} dòng, {s.Pings:N0} điểm vị trí, {s.Receipts:N0} phiếu nhận, {s.DayCloses:N0} chốt ngày, {s.Outlets:N0} điểm bán; COPY {s.Load.TotalSeconds:N1} s, KPI 12 tháng {s.Kpi.TotalSeconds:N1} s");
        var c = await fx.AdminAsync();
        foreach (var url in urls)
        {
            var warm = await c.GetAsync(url);
            Assert.True(warm.StatusCode == HttpStatusCode.OK, $"{url}: {(int)warm.StatusCode}");
            var times = new List<long>();
            for (var i = 0; i < 5; i++)
            {
                var sw = Stopwatch.StartNew();
                var r = await c.GetAsync(url);
                await r.Content.ReadAsByteArrayAsync();
                sw.Stop();
                Assert.Equal(HttpStatusCode.OK, r.StatusCode);
                times.Add(sw.ElapsedMilliseconds);
            }
            times.Sort();
            output.WriteLine($"{url}: nhỏ nhất {times[0]} ms, giữa {times[2]} ms, lớn nhất {times[^1]} ms");
            Assert.All(times, t => Assert.True(t < BudgetMs, $"{url}: {t} ms ≥ {BudgetMs} ms"));
        }
    }

    [PerfFact]
    public Task Perf_operations_level1_and_map_json() => MeasureAsync("/admin?ky=thang&ngay=2026-11-30", "/admin?handler=Map&ky=thang&ngay=2026-11-30");

    [PerfFact]
    public Task Perf_overview_dashboard_month() => MeasureAsync("/admin/tong-quan?ky=thang&ngay=2026-11-30");

    [PerfFact]
    public Task Perf_overview_dashboard_year() => MeasureAsync("/admin/tong-quan?ky=nam&ngay=2026-11-30");

    [PerfFact]
    public Task Perf_team_kpi_month_and_year() => MeasureAsync("/admin/doi-ngu/kpi?thang=2026-11", "/admin/doi-ngu/kpi?tab=nam&thang=2026-11");

    [PerfFact]
    public Task Perf_rep_journey_day() => MeasureAsync($"/admin/doi-ngu/{fx.SampleRep}/hanh-trinh?handler=Journey&ngay=2026-11-10", $"/admin/doi-ngu/{fx.SampleRep}/hanh-trinh?thang=2026-11&ngay=2026-11-10");

    [PerfFact]
    public Task Perf_report_by_rep_year() => MeasureAsync("/admin/bao-cao/theo-chuyen-vien?ky=nam&ngay=2026-11-30");

    [PerfFact]
    public Task Perf_live_map_and_tv() => MeasureAsync("/admin/truc-tiep", "/admin/truc-tiep?handler=Events&after=0", "/admin/truc-tiep/trinh-chieu");
}
