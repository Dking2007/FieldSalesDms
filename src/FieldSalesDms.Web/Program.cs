using FieldSalesDms.Web.Data;
using FieldSalesDms.Web.Data.Seed;
using FieldSalesDms.Web.Domain;
using FieldSalesDms.Web.Endpoints;
using FieldSalesDms.Web.Jobs;
using FieldSalesDms.Web.Services;
using FieldSalesDms.Web.Services.Authorization;
using FieldSalesDms.Web.Services.Health;
using FieldSalesDms.Web.Services.Import;
using FieldSalesDms.Web.Services.Archive;
using FieldSalesDms.Web.Services.Insights;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ApplicationModels;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;
using Serilog;

var builder = WebApplication.CreateBuilder(args);
// Bản demo công khai: tài khoản thử dùng chung nằm trong tệp riêng, chỉ nạp khi bật Demo:Public
if (builder.Configuration.GetValue("Demo:Public", false)) builder.Configuration.AddJsonFile("demo-accounts.json", optional: false);

// Log không chứa số điện thoại đầy đủ hay mật khẩu (security.md); sink thêm bằng DI (test dùng sink trong bộ nhớ)
builder.Host.UseSerilog((ctx, services, cfg) => cfg.ReadFrom.Configuration(ctx.Configuration).ReadFrom.Services(services)
    .Enrich.With<PhoneMaskingEnricher>());

// Khóa Data Protection cố định trên đĩa (bản vận hành /var/lib/fieldsalesdms/keys, quyền 0700, có trong sao lưu):
// khởi động lại hay phát hành bản mới không làm mọi người phải đăng nhập lại, phiên trong CSDL vẫn đọc được (BR-203)
builder.Services.AddDataProtection()
    .SetApplicationName("FieldSalesDms")
    .PersistKeysToFileSystem(new DirectoryInfo(Path.GetFullPath(Path.Combine(builder.Environment.ContentRootPath,
        builder.Configuration["DataProtection:KeysPath"] ?? "keys"))));

// Xuất thẳng chữ tiếng Việt có dấu trong HTML thay vì mã &#x...; (trang nhẹ hơn, dễ đọc mã nguồn)
builder.Services.Configure<Microsoft.Extensions.WebEncoders.WebEncoderOptions>(o =>
    o.TextEncoderSettings = new System.Text.Encodings.Web.TextEncoderSettings(System.Text.Unicode.UnicodeRanges.All));
builder.Services.AddHttpContextAccessor();
builder.Services.AddScoped<CspNonce>();
builder.Services.AddSingleton<IClock, SystemClock>();
builder.Services.AddScoped<IAuditContext, HttpAuditContext>();
builder.Services.AddScoped<AuditInterceptor>();
builder.Services.AddSingleton<DataVersion>();
builder.Services.AddSingleton<DataVersionInterceptor>();
builder.Services.AddSingleton<ReadCache>();
builder.Services.AddScoped<CatalogDraftInterceptor>();
builder.Services.AddScoped<SettingService>();
builder.Services.AddScoped<ReportTemplateService>();
builder.Services.AddScoped<AuditQueryService>();
builder.Services.AddScoped<AuditChainVerifier>();
builder.Services.AddScoped<TwoFactorService>();
builder.Services.AddScoped<SessionService>();
// Phiên đăng nhập nằm trong CSDL để xem và đăng xuất từng máy (BR-203)
builder.Services.AddSingleton<DbTicketStore>();
builder.Services.AddOptions<Microsoft.AspNetCore.Authentication.Cookies.CookieAuthenticationOptions>(IdentityConstants.ApplicationScheme)
    .Configure<DbTicketStore>((o, store) => o.SessionStore = store);
builder.Services.AddSingleton<AuditChainState>();
builder.Services.AddScoped<PermissionService>();
builder.Services.AddScoped<ScopeService>();
builder.Services.AddScoped<IAuthorizationHandler, PermissionHandler>();
builder.Services.AddSingleton<IAuthorizationPolicyProvider, PermissionPolicyProvider>();
builder.Services.AddScoped<CatalogService>();
builder.Services.AddScoped<CustomFieldService>();
builder.Services.Configure<StorageOptions>(builder.Configuration.GetSection("Storage"));
builder.Services.AddScoped<UploadService>();
builder.Services.AddScoped<PhotoService>();
builder.Services.AddScoped<StockService>();
builder.Services.AddScoped<PlanService>();
builder.Services.AddScoped<FamiliarPlaceService>();
builder.Services.AddScoped<DayCloseService>();
builder.Services.AddScoped<UserPreferenceService>();
builder.Services.AddScoped<SmartEntryService>();
builder.Services.AddScoped<LocationPingService>();
builder.Services.AddScoped<LocationNoticeFilter>();
builder.Services.AddScoped<AnnouncementService>();
builder.Services.AddScoped<MustAckPageFilter>();
builder.Services.AddScoped<VisitService>();
builder.Services.AddScoped<MonthCloseService>();
builder.Services.AddScoped<MonthSessionService>();
builder.Services.AddScoped<DirectiveMetrics>();
builder.Services.AddScoped<ComplianceService>();
builder.Services.AddScoped<SettlementService>();
builder.Services.AddScoped<MonthSummaryService>();
builder.Services.AddScoped<IMonthClosedHandler, KpiMonthClosedHandler>();
builder.Services.AddScoped<IMonthClosedHandler, MonthSessionClosedHandler>();
builder.Services.AddScoped<IMonthClosedHandler, ArchiveReopenHandler>();
builder.Services.AddScoped<SessionStockService>();
builder.Services.AddScoped<SessionViewService>();
builder.Services.AddScoped<MonthStartService>();
builder.Services.AddScoped<PeriodArchiveService>();
builder.Services.AddScoped<PeriodBundleBuilder>();
builder.Services.AddScoped<ArchiveVaultService>();
builder.Services.AddScoped<ArchiveService>();
// Đối chiếu tháng (C8) và bản có dấu (C9) chưa có bảng: Task 7, Task 9 của M7 thay bản tạm này
builder.Services.AddScoped<IMonthEndStatusSource, MonthEndStatusSource>();
builder.Services.AddScoped<IPeriodLock, MonthClosePeriodLock>();
builder.Services.AddScoped<MonthLockInterceptor>();
// "Nên nhập thêm" lấy ngày Nhận hàng kế tiếp từ kế hoạch tuần (BR-211)
builder.Services.AddScoped<IRestockScheduleSource>(sp => sp.GetRequiredService<PlanService>());
builder.Services.AddScoped<ProductService>();
builder.Services.AddScoped<CoverageService>();
builder.Services.AddScoped<BaselineService>();
builder.Services.AddScoped<IStockAccuracySource, SettlementStockAccuracySource>();
builder.Services.AddScoped<KpiService>();
builder.Services.AddScoped<KpiAccess>();
builder.Services.AddScoped<KpiSettingsService>();
builder.Services.AddScoped<KpiReadService>();
builder.Services.AddScoped<TravelService>();
builder.Services.AddScoped<RepProfileService>();
builder.Services.AddScoped<ReportService>();
builder.Services.AddScoped<DashboardService>();
builder.Services.AddScoped<DrillDownService>();
builder.Services.AddScoped<OperationsMap>();
builder.Services.AddScoped<LiveFeedService>();
builder.Services.AddScoped<DailyReportService>();
builder.Services.AddScoped<TrendService>();
builder.Services.AddScoped<SalesCubeService>();
builder.Services.AddScoped<ForecastService>();
builder.Services.AddScoped<SegmentService>();
builder.Services.AddScoped<ChurnService>();
builder.Services.AddScoped<OpportunityService>();
builder.Services.AddScoped<AdoptionService>();
builder.Services.AddScoped<AffinityService>();
builder.Services.AddScoped<ProductHealthService>();
builder.Services.AddScoped<MarketService>();
builder.Services.AddScoped<AnalysisService>();
builder.Services.AddSingleton<GeoBoundaryService>();
builder.Services.AddScoped<OutletLifecycleService>();
builder.Services.AddScoped<SalesAreaService>();
builder.Services.AddScoped<UserAdminService>();
builder.Services.AddScoped<OutletService>();
builder.Services.AddScoped<OutletVerificationService>();
builder.Services.AddScoped<OutletProfileService>();
builder.Services.AddScoped<OutletMapService>();
builder.Services.AddScoped<TodoService>();
builder.Services.AddScoped<MenuBadgeService>();
builder.Services.AddScoped<BellService>();
builder.Services.AddScoped<QuickSearchService>();
builder.Services.AddScoped<DayActivityService>();
builder.Services.AddScoped<ProductOverviewService>();
builder.Services.AddMemoryCache();
builder.Services.AddScoped<DistributorService>();
builder.Services.AddScoped<DistributorEntryService>();
builder.Services.AddScoped<DistributorLedgerService>();
builder.Services.AddScoped<ChainFacts>();
builder.Services.AddScoped<SupplyChainService>();
builder.Services.AddScoped<CustomReportService>();
builder.Services.AddScoped<TraceService>();
builder.Services.AddScoped<ExcelExportService>();
builder.Services.AddScoped<ImportService>();
builder.Services.AddScoped<IRowImporter, LegacyOutletImporter>();
builder.Services.AddScoped<IRowImporter, ShipmentImporter>();
builder.Services.AddScoped<IRowImporter, BranchAreaImporter>();
builder.Services.AddScoped<IRowImporter, DistributorImporter>();
builder.Services.AddScoped<IRowImporter, ProductImporter>();
builder.Services.AddScoped<IRowImporter, RepImporter>();
builder.Services.AddScoped<IRowImporter, DistributorOpeningStockImporter>();
builder.Services.AddScoped<DataLoadService>();
builder.Services.AddScoped<DemoDataService>();
builder.Services.AddScoped<TeamService>();
builder.Services.AddScoped<GeoImportService>();
builder.Services.AddScoped<DbSeeder>();
// Job đêm (M5): bảng JobRun, chạy bù, khóa advisory. Job cụ thể đăng ký bằng AddScheduledJob<T>()
builder.Services.Configure<JobOptions>(builder.Configuration.GetSection("Jobs"));
builder.Services.AddScoped<JobRunner>();
builder.Services.AddScheduledJob<OutletStatsJob>();
builder.Services.AddScheduledJob<KpiJob>();
builder.Services.AddScheduledJob<ComplianceJob>();
builder.Services.AddScheduledJob<MonthSessionJob>();
builder.Services.AddScheduledJob<SalesCubeJob>();
builder.Services.AddScheduledJob<ForecastJob>();
builder.Services.AddScheduledJob<InsightMonthlyJob>();
builder.Services.AddScheduledJob<ArchiveIntegrityJob>();
builder.Services.AddScheduledJob<AuditChainJob>();
builder.Services.AddHostedService<JobScheduler>();

builder.Services.AddDbContext<AppDbContext>((sp, o) => o
    .UseNpgsql(builder.Configuration.GetConnectionString("Default")
        ?? throw new InvalidOperationException("Thiếu ConnectionStrings:Default. Đặt bằng dotnet user-secrets."))
    // Bản nháp thông báo (BR-83, 84) thêm trước, để AuditInterceptor ghi nhật ký cả bản nháp; khóa tháng (BR-75) chặn trước khi ghi nhật ký
    .AddInterceptors(sp.GetRequiredService<CatalogDraftInterceptor>(), sp.GetRequiredService<MonthLockInterceptor>(), sp.GetRequiredService<AuditInterceptor>(), sp.GetRequiredService<DataVersionInterceptor>()));

builder.Services
    .AddIdentity<AppUser, IdentityRole<Guid>>(o =>
    {
        // BR-210: tối thiểu 8 ký tự, không bắt chữ hoa, số, ký tự đặc biệt; phần còn lại ở PasswordRules
        o.Password.RequiredLength = 8;
        o.Password.RequireDigit = false;
        o.Password.RequireLowercase = false;
        o.Password.RequireUppercase = false;
        o.Password.RequireNonAlphanumeric = false;
        o.Password.RequiredUniqueChars = 1;
        o.Lockout.MaxFailedAccessAttempts = 5;
        o.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(15);
        // Bản demo công khai: tài khoản dùng chung, một người gõ sai không được khóa luôn người khác
        o.Lockout.AllowedForNewUsers = !PublicDemo.On(builder.Environment, builder.Configuration);
        o.User.AllowedUserNameCharacters = "0123456789";
    })
    .AddEntityFrameworkStores<AppDbContext>()
    .AddDefaultTokenProviders()
    .AddErrorDescriber<VietnameseIdentityErrors>()
    .AddPasswordValidator<PasswordRules>()
    .AddClaimsPrincipalFactory<AppClaimsFactory>();

builder.Services.ConfigureApplicationCookie(o =>
{
    o.LoginPath = "/account/login";
    o.AccessDeniedPath = "/account/access-denied";
    o.Cookie.Name = "bs.auth";
    o.Cookie.HttpOnly = true;
    o.Cookie.SameSite = SameSiteMode.Lax;
    // Ứng dụng chỉ thấy HTTP (tailscale serve giữ HTTPS rồi chuyển vào 127.0.0.1), nên phải ép Secure (Review Focus 1 của M8)
    o.Cookie.SecurePolicy = CookieSecurePolicy.Always;
    // Không dùng quá ReauthIdleDays ngày thì phải đăng nhập lại (BR-203)
    o.ExpireTimeSpan = TimeSpan.FromDays(builder.Configuration.GetValue("Auth:ReauthIdleDays", 7));
    o.SlidingExpiration = true;
    // htmx tự đi theo chuyển hướng rồi chèn cả trang đăng nhập vào giữa bảng, nên bảo nó mở trang mới
    // Thời hạn tuyệt đối theo vai trò (security.md): chuyên viên tick "Ghi nhớ" giữ 30 ngày, văn phòng 12 giờ; không tự gia hạn
    o.Events.OnSigningIn = c =>
    {
        var rep = c.Principal?.IsInRole(AppRoles.Rep) == true;
        c.Properties.ExpiresUtc = DateTimeOffset.UtcNow.Add(rep ? TimeSpan.FromDays(30) : TimeSpan.FromHours(12));
        c.Properties.AllowRefresh = false;
        return Task.CompletedTask;
    };
    o.Events.OnRedirectToLogin = c => GoTo(c, StatusCodes.Status401Unauthorized);
    o.Events.OnRedirectToAccessDenied = c => GoTo(c, StatusCodes.Status403Forbidden);

    static Task GoTo(Microsoft.AspNetCore.Authentication.RedirectContext<Microsoft.AspNetCore.Authentication.Cookies.CookieAuthenticationOptions> c, int status)
    {
        // API của điện thoại: trả mã lỗi để outbox.js giữ phiếu và báo đăng nhập lại, không chuyển trang
        if (c.Request.Path.StartsWithSegments(FieldApi.Prefix)) { c.Response.StatusCode = status; return Task.CompletedTask; }
        if (!c.Request.Headers.ContainsKey("HX-Request")) { c.Response.Redirect(c.RedirectUri); return Task.CompletedTask; }
        c.Response.StatusCode = status;
        c.Response.Headers["HX-Redirect"] = c.RedirectUri;
        return Task.CompletedTask;
    }
});

// Cookie tạm giữa hai bước đăng nhập (BR-205) cũng chỉ đi qua HTTPS
builder.Services.Configure<Microsoft.AspNetCore.Authentication.Cookies.CookieAuthenticationOptions>(IdentityConstants.TwoFactorUserIdScheme, o =>
{
    o.Cookie.SecurePolicy = CookieSecurePolicy.Always;
    o.Cookie.HttpOnly = true;
    o.Cookie.SameSite = SameSiteMode.Lax;
});

// Đăng xuất từ xa và khóa tài khoản có hiệu lực trong vòng một phút (BR-203)
builder.Services.Configure<SecurityStampValidatorOptions>(o =>
    o.ValidationInterval = TimeSpan.FromSeconds(builder.Configuration.GetValue("Auth:StampCheckSeconds", 60)));

builder.Services.AddScoped<ISecurityStampValidator, SeenStampValidator>();

builder.Services.AddAuthorization(o =>
{
    o.FallbackPolicy = new AuthorizationPolicyBuilder().RequireAuthenticatedUser().Build();
    o.AddPolicy("Field", p => p.RequireRole(AppRoles.Rep));
    o.AddPolicy("Office", p => p.RequireRole(AppRoles.Admin, AppRoles.Supervisor, AppRoles.Analyst));
});

builder.Services.AddRazorPages(o =>
{
    o.Conventions.AuthorizeFolder("/Field", "Field");
    // Chưa đọc màn giải thích vị trí thì chưa vào được khu điện thoại (BR-208)
    o.Conventions.AddFolderApplicationModelConvention("/Field", m => m.Filters.Add(new ServiceFilterAttribute(typeof(LocationNoticeFilter))));
    // Thông báo bắt buộc chưa bấm "Đã hiểu" thì chưa vào việc (BR-81); chạy sau màn giải thích vị trí
    o.Conventions.AddFolderApplicationModelConvention("/Field", m => m.Filters.Add(new ServiceFilterAttribute(typeof(MustAckPageFilter)) { Order = 1 }));
    o.Conventions.AuthorizeFolder("/Admin", "Office");
    o.Conventions.AllowAnonymousToPage("/Error");
    NewRoute(o, "/Admin/Catalog/ProductEdit", "admin/catalog/products/new");
    NewRoute(o, "/Admin/Users/Edit", "admin/users/new");
    NewRoute(o, "/Admin/Outlets/Edit", "admin/outlets/new");
    NewRoute(o, "/Admin/Distributors/Detail", "admin/distributors/new");
}).AddMvcOptions(o =>
{
    o.Filters.Add<ForbiddenExceptionFilter>();
    o.Filters.Add<MonthLockedExceptionFilter>();
    // Ô bắt buộc do service kiểm và báo bằng tiếng Việt, không để khung tự sinh câu tiếng Anh
    o.SuppressImplicitRequiredAttributeForNonNullableReferenceTypes = true;
    o.ModelBindingMessageProvider.SetAttemptedValueIsInvalidAccessor((value, _) => $"\"{value}\" không đúng định dạng.");
    o.ModelBindingMessageProvider.SetNonPropertyAttemptedValueIsInvalidAccessor(value => $"\"{value}\" không đúng định dạng.");
    o.ModelBindingMessageProvider.SetValueMustBeANumberAccessor(_ => "Nhập bằng số.");
    o.ModelBindingMessageProvider.SetValueMustNotBeNullAccessor(_ => "Chưa nhập ô này.");
    o.ModelBindingMessageProvider.SetValueIsInvalidAccessor(_ => "Giá trị không đúng.");
});
builder.Services.AddAntiforgery(o => o.HeaderName = "RequestVerificationToken");
// Chỉ tin X-Forwarded-For/Proto khi kết nối đến từ chính máy chủ (tailscale serve chạy trên máy)
builder.Services.Configure<ForwardedHeadersOptions>(o =>
{
    o.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
    o.KnownIPNetworks.Clear();
    o.KnownProxies.Clear();
    o.KnownProxies.Add(System.Net.IPAddress.Loopback);
    o.KnownProxies.Add(System.Net.IPAddress.IPv6Loopback);
    // Bản demo công khai chạy sau proxy của nền tảng (Render), địa chỉ proxy không cố định: tin một bước chuyển tiếp
    if (PublicDemo.On(builder.Environment, builder.Configuration)) o.KnownProxies.Clear();
});
builder.Services.AddAppRateLimits(builder.Configuration);
// API /field/api: enum đi dạng chữ ("Sold", "OnSite"), tên thuộc tính camelCase
builder.Services.ConfigureHttpJsonOptions(o => o.SerializerOptions.Converters.Add(new System.Text.Json.Serialization.JsonStringEnumConverter()));
builder.Services.AddAppHealthChecks();

var app = builder.Build();

if (!app.Environment.IsDevelopment())
{
    // Trang lỗi chung, không lộ chi tiết lỗi hay chuỗi kết nối (security.md)
    app.UseExceptionHandler("/Error");
    app.UseHsts();
    // Trang không có, không có quyền: trang báo bằng tiếng Việt. Bỏ qua API điện thoại và htmx (chúng đọc mã lỗi, không đọc trang)
    app.UseWhen(ctx => !ctx.Request.Path.StartsWithSegments(FieldApi.Prefix) && !ctx.Request.Headers.ContainsKey("HX-Request"),
        b => b.UseStatusCodePagesWithReExecute("/Error", "?code={0}"));
}

app.UseLoginFormBuffering();
app.UseForwardedHeaders();
app.UseMiddleware<SecurityHeadersMiddleware>();
app.UseSerilogRequestLogging();
// Trang thử JS tự viết (không npm) chỉ mở ở máy phát triển và khi chạy test
if (!app.Environment.IsDevelopment() && !app.Environment.IsEnvironment("Testing"))
    app.Use(async (ctx, next) => { if (ctx.Request.Path.StartsWithSegments("/js/tests")) ctx.Response.StatusCode = 404; else await next(); });
// Số gõ trên form theo kiểu Việt Nam: "12.000" là mười hai nghìn, không phải mười hai
app.UseRequestLocalization("vi-VN");
app.UseRouting();
app.UseAuthentication();
if (PublicDemo.On(app.Environment, app.Configuration))
    app.Use(async (ctx, next) => { if (PublicDemo.IsLocked(ctx.Request)) ctx.Response.StatusCode = StatusCodes.Status403Forbidden; else await next(); });

// Tài khoản mới hoặc vừa được cấp lại mật khẩu: bắt đổi trước khi làm gì khác (BR-210); rồi bắt bật hai lớp (BR-205)
if (!TwoFactorService.SkipLoginSteps(app.Environment, app.Configuration)) app.Use(async (ctx, next) =>
{
    var p = ctx.Request.Path;
    if (ctx.User.HasClaim(AppClaimsFactory.MustChange, "1")
        && !p.StartsWithSegments("/account") && !p.StartsWithSegments("/lib") && !p.StartsWithSegments("/css")
        && !p.StartsWithSegments("/js") && !p.StartsWithSegments("/img") && !p.StartsWithSegments("/healthz") && !p.StartsWithSegments("/health") && !p.StartsWithSegments("/Error"))
    {
        ctx.Response.Redirect("/account/change-password");
        return;
    }
    // Trưởng phòng, Tổng hợp chưa bật xác thực hai lớp: bật trước khi làm gì khác (BR-205)
    if (ctx.User.Identity?.IsAuthenticated == true && TwoFactorService.Required(ctx.User) && !ctx.User.HasClaim(TwoFactorService.Claim, "1")
        && !p.StartsWithSegments("/account") && !p.StartsWithSegments("/lib") && !p.StartsWithSegments("/css")
        && !p.StartsWithSegments("/js") && !p.StartsWithSegments("/img") && !p.StartsWithSegments("/healthz") && !p.StartsWithSegments("/health") && !p.StartsWithSegments("/Error"))
    {
        if (ctx.Request.Headers.ContainsKey("HX-Request")) { ctx.Response.StatusCode = StatusCodes.Status401Unauthorized; ctx.Response.Headers["HX-Redirect"] = "/account/two-factor/setup"; }
        else ctx.Response.Redirect("/account/two-factor/setup");
        return;
    }
    await next();
});

app.UseRateLimiter();
app.UseAuthorization();

app.MapAppHealth();
app.MapStaticAssets().AllowAnonymous();
app.MapRazorPages().WithStaticAssets();
app.MapFieldApi();
app.MapGet("/uploads/{**path}", (string path, UploadService uploads, HttpResponse res) =>
{
    if (uploads.Resolve(path) is not { } file) return Results.NotFound();
    res.Headers.CacheControl = "private, max-age=604800, immutable"; // tên file là GUID, không bao giờ đổi nội dung
    res.Headers.XContentTypeOptions = "nosniff";
    return Results.File(file, UploadService.ContentType(file));
}).RequireAuthorization();
// Ranh giới tỉnh, xã cho bản đồ điều hành: chỉ tên an toàn, chỉ người văn phòng, cho trình duyệt giữ 1 ngày
app.MapGet("/geo/{name}", (string name, GeoBoundaryService geo, HttpResponse res) =>
{
    if (geo.Resolve(name) is not { } file) return Results.NotFound();
    res.Headers.CacheControl = "private, max-age=86400";
    res.Headers.XContentTypeOptions = "nosniff";
    return Results.File(file, "application/geo+json");
}).RequireAuthorization("Office");

using (var scope = app.Services.CreateScope())
{
    var demo = args.Contains("seed-demo") ? scope.ServiceProvider.GetRequiredService<DemoDataService>() : null;
    demo?.EnsureAllowed(); // chặn trước khi đụng CSDL (BR-182)
    // seed-demo --reset: xóa sạch CSDL demo rồi nạp lại (bản demo công khai đặt lại mỗi đêm)
    if (demo is not null && args.Contains("--reset"))
        await scope.ServiceProvider.GetRequiredService<AppDbContext>().Database.ExecuteSqlRawAsync("DROP SCHEMA public CASCADE; CREATE SCHEMA public;");
    await scope.ServiceProvider.GetRequiredService<DbSeeder>().RunAsync();
    if (demo is not null)
    {
        Console.OutputEncoding = System.Text.Encoding.UTF8; // cửa sổ lệnh Windows mặc định không hiện được dấu
        var loaded = await demo.LoadAsync();
        Console.WriteLine(loaded.Message);
        if (loaded.Created == 0) return;
        // Bảng tổng hợp bán, nhóm điểm bán, khả năng thôi mua (Thị trường) thường tính ban đêm; tính luôn để xem được số mẫu ngay
        var cube = scope.ServiceProvider.GetRequiredService<SalesCubeService>();
        var clock = scope.ServiceProvider.GetRequiredService<IClock>();
        await cube.RebuildDaysAsync(await cube.FindDirtyDaysAsync(null, clock.BusinessDate(clock.UtcNow)));
        await cube.RebuildLegacyAsync();
        var lastMonthEnd = new DateOnly(clock.BusinessDate(clock.UtcNow).Year, clock.BusinessDate(clock.UtcNow).Month, 1).AddDays(-1);
        await scope.ServiceProvider.GetRequiredService<SegmentService>().RunMonthlyAsync(lastMonthEnd.Year, lastMonthEnd.Month);
        await scope.ServiceProvider.GetRequiredService<ChurnService>().RunMonthlyAsync(lastMonthEnd);
        // Hạng, giai đoạn, độ ổn định điểm bán và điểm KPI 6 tháng gần nhất
        var asOf = clock.BusinessDate(clock.UtcNow);
        await scope.ServiceProvider.GetRequiredService<OutletLifecycleService>().RecomputeAllAsync(asOf, default);
        for (var back = 5; back >= 0; back--)
        {
            var monthEnd = new DateOnly(asOf.Year, asOf.Month, 1).AddMonths(1 - back).AddDays(-1);
            await scope.ServiceProvider.GetRequiredService<KpiService>().ComputeMonthForAllAsync(monthEnd.Year, monthEnd.Month, monthEnd < asOf ? monthEnd : asOf);
        }
        return;
    }
}

app.Run();

/// Trang thêm mới dùng chung trang sửa. Không tham gia tạo link, để chuyển trang sau khi lưu vẫn ra /…/{id}.
static void NewRoute(RazorPagesOptions o, string page, string template) => o.Conventions.AddPageRouteModelConvention(page, m =>
    m.Selectors.Add(new SelectorModel { AttributeRouteModel = new AttributeRouteModel { Template = template, SuppressLinkGeneration = true } }));

public partial class Program;
