using System.Security.Claims;
using FieldSalesDms.Web.Data;
using FieldSalesDms.Web.Domain;
using FieldSalesDms.Web.Services;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Testcontainers.PostgreSql;

namespace FieldSalesDms.Tests;

/// <summary>Một PostgreSQL thật trong container (Testcontainers) và một ứng dụng chạy trong bộ nhớ, dùng chung cho cả bộ test.</summary>
public sealed class AppFixture : IAsyncLifetime
{
    public const string Password = "che thai nguyen ngon";
    private readonly PostgreSqlContainer _pg = new PostgreSqlBuilder("postgres:16-alpine").Build();
    public WebApplicationFactory<Program> Factory { get; private set; } = null!;
    public static string GeoFolder => Path.Combine(AppContext.BaseDirectory, "Fixtures", "geo");
    public int BranchAId { get; private set; }
    public int BranchBId { get; private set; }
    public FakeClock Clock { get; } = new();
    public string UploadsPath { get; } = Path.Combine(Path.GetTempPath(), "bsdms-test-" + Guid.NewGuid().ToString("N"));
    /// <summary>Gói lưu trữ niêm phong (BR-164) nằm cạnh thư mục ảnh, xóa cùng lúc.</summary>
    public string ArchivePath => Path.Combine(UploadsPath, "..", Path.GetFileName(UploadsPath) + "-archive");
    /// <summary>Tệp mốc chuỗi băm nhật ký (AuditChainJob), xóa cùng lúc.</summary>
    public string AnchorPath => Path.Combine(UploadsPath, "..", Path.GetFileName(UploadsPath) + "-anchor");
    /// <summary>Khóa Data Protection của app thử (M8), xóa cùng lúc; không để rơi vào thư mục mã nguồn.</summary>
    public string KeysPath => Path.Combine(UploadsPath, "..", Path.GetFileName(UploadsPath) + "-keys");
    /// <summary>Chuỗi kết nối CSDL thử, để test chạy SQL bằng quyền chủ bảng (tắt trigger, sửa thẳng).</summary>
    public string ConnectionString => _pg.GetConnectionString();
    /// <summary>Container PostgreSQL, để test chạy pg_dump, pg_restore, psql như script sao lưu (M8).</summary>
    public PostgreSqlContainer Postgres => _pg;

    public async Task InitializeAsync()
    {
        await _pg.StartAsync();
        Factory = new WebApplicationFactory<Program>().WithWebHostBuilder(b =>
        {
            b.UseEnvironment("Testing");
            b.UseSetting("ConnectionStrings:Default", _pg.GetConnectionString());
            b.UseSetting("Serilog:WriteTo:1:Name", "Console");
            b.UseSetting("Auth:StampCheckSeconds", "0");
            // Bộ test đăng nhập cùng vài số rất nhiều lần; test giới hạn tần suất dùng NewApp với mặc định 5 và 60 lần một phút
            foreach (var k in new[] { "LoginPerPhonePerMinute", "LoginPerDevicePerMinute", "LoginTotalPerMinute", "UploadPerMinute", "ExportPerMinute" })
                b.UseSetting("Auth:" + k, "100000");
            b.UseSetting("Storage:UploadsPath", UploadsPath);
            b.UseSetting("Storage:ArchivePath", ArchivePath);
            b.UseSetting("AuditChain:AnchorPath", AnchorPath);
            b.UseSetting("DataProtection:KeysPath", KeysPath);
            b.UseSetting("Seed:GeoFolder", GeoFolder);
            // Bộ lập lịch job đêm không tự chạy trong test; test gọi JobRunner trực tiếp
            b.UseSetting("Jobs:Enabled", "false");
            b.ConfigureTestServices(s =>
            {
                s.RemoveAll<IClock>();
                s.AddSingleton<IClock>(Clock);
            });
        });
        _ = Factory.Server; // chạy migrate và seed

        await AddUserAsync("0912000001", "Trưởng phòng Thử", AppRoles.Admin);
        await AddUserAsync("0912000002", "Giám sát Thử", AppRoles.Supervisor);
        await AddUserAsync("0912000003", "Tổng hợp Thử", AppRoles.Analyst);
        await AddUserAsync("0912000004", "Chuyên viên Thử", AppRoles.Rep);
        await AddUserAsync("0912000005", "Chuyên viên Mới", AppRoles.Rep, mustChange: true);

        using (var scope = Factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var provinces = await db.Provinces.ToDictionaryAsync(p => p.Name, p => p.Id);
            Branch a = new() { Name = "Phân hiệu Lạng Sơn Thử", ProvinceId = provinces["Lạng Sơn"] }, b = new() { Name = "Phân hiệu Ninh Bình Thử", ProvinceId = provinces["Ninh Bình"] };
            db.Branches.AddRange(a, b);
            await db.SaveChangesAsync();
            (BranchAId, BranchBId) = (a.Id, b.Id);
        }
        // 0912000002 không gắn phân hiệu nên thấy cả phòng; 0912000006 chỉ phân hiệu A
        await AddUserAsync("0912000006", "Giám sát Lạng Sơn", AppRoles.Supervisor, supervises: BranchAId);
        await AddUserAsync("0912000007", "Chuyên viên Lạng Sơn", AppRoles.Rep, branchId: BranchAId);
        await AddUserAsync("0912000008", "Chuyên viên Ninh Bình", AppRoles.Rep, branchId: BranchBId);
    }

    /// <summary>App chạy trên CSDL trống riêng, để thử môi trường khác. Nơi gọi tự Dispose.</summary>
    public WebApplicationFactory<Program> NewApp(string environment, params (string Key, string Value)[] settings)
    {
        var cs = new Npgsql.NpgsqlConnectionStringBuilder(_pg.GetConnectionString()) { Database = "app_" + TestData.Unique() }; // migrate tự tạo CSDL
        return new WebApplicationFactory<Program>().WithWebHostBuilder(b =>
        {
            b.UseEnvironment(environment);
            // user-secrets của máy dev (Demo:Enabled, Seed:*) không được lọt vào test
            b.ConfigureAppConfiguration((_, c) => { foreach (var src in c.Sources.OfType<Microsoft.Extensions.Configuration.Json.JsonConfigurationSource>().Where(x => x.Path == "secrets.json").ToList()) c.Sources.Remove(src); });
            foreach (var (k, v) in settings.Prepend(("Jobs:Enabled", "false")).Prepend(("Seed:GeoFolder", GeoFolder)).Prepend(("Storage:UploadsPath", UploadsPath)).Prepend(("Storage:ArchivePath", ArchivePath)).Prepend(("DataProtection:KeysPath", KeysPath)).Prepend(("AuditChain:AnchorPath", AnchorPath)).Prepend(("Serilog:WriteTo:1:Name", "Console")).Prepend(("ConnectionStrings:Default", cs.ConnectionString))) b.UseSetting(k, v);
        });
    }

    /// <summary>Tài khoản mới với mật khẩu chung của bộ test.</summary>
    /// <param name="twoFactor">Bật xác thực hai lớp sẵn (BR-205); mặc định bật cho Trưởng phòng và Tổng hợp để test khác không vướng trang bật.</param>
    public async Task<AppUser> AddUserAsync(string phone, string name, string role, bool mustChange = false, int? branchId = null, int? supervises = null, bool? twoFactor = null)
    {
        using var scope = Factory.Services.CreateScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<AppUser>>();
        // Tài khoản thử đã đọc màn giải thích vị trí (BR-208), để test khu /field không vướng cổng này
        var u = new AppUser { UserName = phone, PhoneNumber = phone, FullName = name, MustChangePassword = mustChange, Status = AccountStatus.Active, BranchId = branchId, LocationNoticeAckVersion = "1" };
        var r = await users.CreateAsync(u, Password);
        if (!r.Succeeded) throw new InvalidOperationException(string.Join("; ", r.Errors.Select(e => e.Description)));
        await users.AddToRoleAsync(u, role);
        if (twoFactor ?? role is AppRoles.Admin or AppRoles.Analyst)
        {
            await users.ResetAuthenticatorKeyAsync(u);
            TestHttp.AuthenticatorKeys[phone] = (await users.GetAuthenticatorKeyAsync(u))!;
            await users.SetTwoFactorEnabledAsync(u, true);
        }
        if (supervises is { } s)
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            db.SupervisorBranches.Add(new SupervisorBranch { UserId = u.Id, BranchId = s });
            await db.SaveChangesAsync();
        }
        return u;
    }

    public async Task<Guid> UserIdAsync(string phone)
    {
        using var scope = Factory.Services.CreateScope();
        return (await scope.ServiceProvider.GetRequiredService<UserManager<AppUser>>().FindByNameAsync(phone))!.Id;
    }

    /// <summary>Một lượt gọi như thể người này đang đăng nhập, để gọi thẳng service.</summary>
    public AsyncServiceScope ScopeAs(Guid userId, params string[] roles)
    {
        var scope = Factory.Services.CreateAsyncScope();
        var claims = roles.Select(r => new Claim(ClaimTypes.Role, r)).Prepend(new Claim(ClaimTypes.NameIdentifier, userId.ToString()));
        scope.ServiceProvider.GetRequiredService<IHttpContextAccessor>().HttpContext = new DefaultHttpContext
        {
            User = new ClaimsPrincipal(new ClaimsIdentity(claims, "Test")),
            RequestServices = scope.ServiceProvider,
        };
        return scope;
    }

    public async Task DisposeAsync()
    {
        await Factory.DisposeAsync();
        await _pg.DisposeAsync();
        if (Directory.Exists(UploadsPath)) Directory.Delete(UploadsPath, recursive: true);
        if (Directory.Exists(ArchivePath)) Directory.Delete(ArchivePath, recursive: true);
        if (Directory.Exists(AnchorPath)) Directory.Delete(AnchorPath, recursive: true);
        if (Directory.Exists(KeysPath)) Directory.Delete(KeysPath, recursive: true);
    }
}

[CollectionDefinition(nameof(AppCollection))]
public class AppCollection : ICollectionFixture<AppFixture>;
