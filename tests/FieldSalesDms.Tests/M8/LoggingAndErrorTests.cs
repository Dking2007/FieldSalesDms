using System.Collections.Concurrent;
using System.Net;
using FieldSalesDms.Web.Domain;
using FieldSalesDms.Web.Services;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Serilog.Core;
using Serilog.Events;

namespace FieldSalesDms.Tests.M8;

/// <summary>M8 Task 8: khóa Data Protection cố định, log không lộ số điện thoại và mật khẩu, trang lỗi chung.</summary>
[Collection(nameof(AppCollection))]
public class LoggingAndErrorTests(AppFixture app)
{
    /// <summary>Sink trong bộ nhớ, không cần gói Serilog.Sinks.InMemory.</summary>
    private sealed class MemorySink : ILogEventSink
    {
        public ConcurrentQueue<LogEvent> Events { get; } = new();
        public void Emit(LogEvent logEvent) => Events.Enqueue(logEvent);

        public string Dump() => string.Join("\n", Events.Select(e =>
            e.RenderMessage() + " | " + string.Join(" ", e.Properties.Select(p => p.Key + "=" + p.Value)) + " | " + e.Exception));
    }

    private static HttpClient Client(WebApplicationFactory<Program> f) =>
        f.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false, BaseAddress = TestHttp.Https });

    [Fact]
    public async Task Security_logs_mask_phone_and_never_contain_password()
    {
        var sink = new MemorySink();
        await using var f = app.NewApp("Testing").WithWebHostBuilder(b => b.ConfigureTestServices(s => s.AddSingleton<ILogEventSink>(sink)));
        var c = Client(f);
        const string wrong = "mat khau sai roi nhe";
        await TestHttp.LoginAsync(c, "0912000004", wrong);
        await TestHttp.LoginAsync(c, "0912 000 004", AppFixture.Password);

        var all = sink.Dump();
        Assert.Contains("09******04", all); // lần đăng nhập sai có được ghi, đã che số
        Assert.DoesNotContain("0912000004", all);
        Assert.DoesNotContain("0912 000 004", all);
        Assert.DoesNotContain(wrong, all);
        Assert.DoesNotContain(AppFixture.Password, all);
    }

    [Fact]
    public void Security_log_enricher_masks_nested_values_and_drops_secrets()
    {
        var sink = new MemorySink();
        using var log = new Serilog.LoggerConfiguration().Enrich.With<PhoneMaskingEnricher>().WriteTo.Sink(sink).CreateLogger();
        log.Information("Tạo {@Input} cho {Phones} {Password}", new { Phone = "+84912345678", Password = "bi mat", Name = "Cửa hàng 0987654321" }, new[] { "0987654321" }, "bi mat 2");

        var all = sink.Dump();
        Assert.DoesNotContain("912345678", all);
        Assert.DoesNotContain("0987654321", all);
        Assert.DoesNotContain("bi mat", all);
        Assert.Contains("09******21", all);
        Assert.Equal("09******21", PhoneMaskingEnricher.Mask("0987654321"));
        Assert.Equal("Đơn 123456 ngày 2026", PhoneMaskingEnricher.Mask("Đơn 123456 ngày 2026")); // số ngắn không phải số điện thoại
    }

    [Fact]
    public async Task Security_production_error_page_hides_details()
    {
        const string admin = "0913111333";
        await using var f = app.NewApp("Production", ("Seed:AdminPhone", admin), ("Seed:AdminPassword", AppFixture.Password))
            .WithWebHostBuilder(b => b.ConfigureTestServices(s => s.Configure<Microsoft.AspNetCore.Mvc.MvcOptions>(o => o.Filters.Add(new ThrowOnBoom()))));
        var c = Client(f);

        var r = await c.GetAsync("/account/login?boom=1");
        Assert.Equal(HttpStatusCode.InternalServerError, r.StatusCode);
        var html = await r.Content.ReadAsStringAsync();
        Assert.Contains("Có lỗi xảy ra", html);
        foreach (var leak in new[] { "Exception", "Npgsql", "Host=", "Password=", "at FieldSalesDms" }) Assert.DoesNotContain(leak, html);

        // Trang không có: trang báo chung bằng tiếng Việt, vẫn trả 404
        await TestHttp.LoginAsync(c, admin);
        var missing = await c.GetAsync("/account/khong-co-trang-nay");
        Assert.Equal(HttpStatusCode.NotFound, missing.StatusCode);
        Assert.Contains("Không tìm thấy trang", await missing.Content.ReadAsStringAsync());
    }

    /// <summary>Lỗi giả trong lúc xử lý trang, chứa chữ giống chuỗi kết nối để kiểm trang lỗi không in ra.</summary>
    private sealed class ThrowOnBoom : Microsoft.AspNetCore.Mvc.Filters.IResourceFilter
    {
        public void OnResourceExecuting(Microsoft.AspNetCore.Mvc.Filters.ResourceExecutingContext c)
        {
            if (c.HttpContext.Request.Query.ContainsKey("boom") && c.HttpContext.Request.Path != "/Error") throw new InvalidOperationException("Npgsql lỗi: Host=127.0.0.1;Password=bimat");
        }

        public void OnResourceExecuted(Microsoft.AspNetCore.Mvc.Filters.ResourceExecutedContext c) { }
    }

    [Fact]
    public async Task Security_data_protection_keys_persist_across_restarts()
    {
        var db = new Npgsql.NpgsqlConnectionStringBuilder(app.ConnectionString) { Database = "dp_" + TestData.Unique() }.ConnectionString;
        var keys = Path.Combine(app.KeysPath, "restart-" + TestData.Unique());
        const string phone = "0913111222";

        string cookie;
        await using (var first = app.NewApp("Testing", ("ConnectionStrings:Default", db), ("DataProtection:KeysPath", keys)))
        {
            using (var scope = first.Services.CreateScope())
            {
                var users = scope.ServiceProvider.GetRequiredService<UserManager<AppUser>>();
                var u = new AppUser { UserName = phone, PhoneNumber = phone, FullName = "Chuyên viên Khởi động lại", Status = AccountStatus.Active, MustChangePassword = false, LocationNoticeAckVersion = "1" };
                Assert.True((await users.CreateAsync(u, AppFixture.Password)).Succeeded);
                await users.AddToRoleAsync(u, AppRoles.Rep);
            }
            var c = Client(first);
            var login = await TestHttp.LoginAsync(c, phone);
            cookie = login.Headers.GetValues("Set-Cookie").Single(h => h.StartsWith("bs.auth=")).Split(';')[0];
            Assert.Equal(HttpStatusCode.OK, (await c.GetAsync("/field")).StatusCode);
        }
        Assert.NotEmpty(Directory.GetFiles(keys, "key-*.xml"));

        // Khởi động lại cùng thư mục khóa: cookie cũ vẫn dùng được
        await using (var second = app.NewApp("Testing", ("ConnectionStrings:Default", db), ("DataProtection:KeysPath", keys)))
        {
            var req = new HttpRequestMessage(HttpMethod.Get, "/field");
            req.Headers.Add("Cookie", cookie);
            Assert.Equal(HttpStatusCode.OK, (await Client(second).SendAsync(req)).StatusCode);
        }

        // Mất thư mục khóa: phải đăng nhập lại, không lỗi
        await using (var lost = app.NewApp("Testing", ("ConnectionStrings:Default", db), ("DataProtection:KeysPath", keys + "-moi")))
        {
            var req = new HttpRequestMessage(HttpMethod.Get, "/field");
            req.Headers.Add("Cookie", cookie);
            var r = await Client(lost).SendAsync(req);
            Assert.Equal(HttpStatusCode.Redirect, r.StatusCode);
            Assert.StartsWith("/account/login", r.Headers.Location!.PathAndQuery);
        }
    }
}
