using System.Net;
using System.Security.Claims;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.RateLimiting;

namespace FieldSalesDms.Web.Services;

/// <summary>
/// Giới hạn tần suất theo người dùng thật (security.md; Review Focus 2 của M8). Mọi yêu cầu qua <c>tailscale serve</c> đều đến từ 127.0.0.1,
/// nên không chia theo IP: đăng nhập chia theo số điện thoại đã chuẩn hóa trong form; header <c>Tailscale-User-Login</c> chỉ dùng thêm khi có
/// và kết nối trực tiếp từ loopback (Serve tự xóa header giả). Gửi ảnh, xuất Excel chia theo tài khoản đã đăng nhập.
/// Cấu hình: Auth:LoginPerPhonePerMinute (5), Auth:LoginPerDevicePerMinute (20), Auth:LoginTotalPerMinute (60), Auth:UploadPerMinute (60), Auth:ExportPerMinute (20).
/// </summary>
public static class LoginRateLimit
{
    public const string Policy = "login";
    public const string DirectIpKey = "bs.direct-ip";
    public const string TailscaleHeader = "Tailscale-User-Login";
    public const string Message = "Thử đăng nhập quá nhiều lần. Đợi một phút rồi thử lại.";

    public static IServiceCollection AddAppRateLimits(this IServiceCollection services, IConfiguration config)
    {
        int Get(string key, int fallback) => config.GetValue($"Auth:{key}", fallback);
        var perPhone = Get("LoginPerPhonePerMinute", 5);
        var perDevice = Get("LoginPerDevicePerMinute", 20);
        var total = Get("LoginTotalPerMinute", 60);
        var upload = Get("UploadPerMinute", 60);
        var export = Get("ExportPerMinute", 20);

        return services.AddRateLimiter(o =>
        {
            o.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
            o.OnRejected = async (ctx, ct) =>
            {
                ctx.HttpContext.Response.ContentType = "text/plain; charset=utf-8";
                await ctx.HttpContext.Response.WriteAsync(IsLoginPost(ctx.HttpContext) ? Message : "Thao tác quá nhanh. Đợi một phút rồi thử lại.", ct);
            };
            // Trang đăng nhập: mỗi số điện thoại 5 lần một phút
            o.AddPolicy(Policy, ctx => IsLoginPost(ctx)
                ? RateLimitPartition.GetFixedWindowLimiter("phone:" + (Phone(ctx) ?? "?"), _ => Window(perPhone))
                : RateLimitPartition.GetNoLimiter("get"));
            // Chặn chung: tổng số lần đăng nhập của cả máy chủ, thiết bị Tailscale, gửi ảnh và xuất Excel theo người
            o.GlobalLimiter = PartitionedRateLimiter.CreateChained(
                PartitionedRateLimiter.Create<HttpContext, string>(ctx => IsLoginPost(ctx)
                    ? RateLimitPartition.GetFixedWindowLimiter("login-total", _ => Window(total)) : RateLimitPartition.GetNoLimiter("")),
                PartitionedRateLimiter.Create<HttpContext, string>(ctx => IsLoginPost(ctx) && Device(ctx) is { } d
                    ? RateLimitPartition.GetFixedWindowLimiter("device:" + d, _ => Window(perDevice)) : RateLimitPartition.GetNoLimiter("")),
                PartitionedRateLimiter.Create<HttpContext, string>(ctx => UserBucket(ctx) is { } b
                    ? RateLimitPartition.GetFixedWindowLimiter(b, _ => Window(b.StartsWith("upload:", StringComparison.Ordinal) ? upload : export))
                    : RateLimitPartition.GetNoLimiter("")));
        });
    }

    private static FixedWindowRateLimiterOptions Window(int permits) =>
        new() { PermitLimit = Math.Max(1, permits), Window = TimeSpan.FromMinutes(1), QueueLimit = 0, AutoReplenishment = true };

    public static bool IsLoginPost(HttpContext ctx) =>
        HttpMethods.IsPost(ctx.Request.Method) && ctx.Request.Path.Equals("/account/login", StringComparison.OrdinalIgnoreCase);

    /// <summary>Số điện thoại đã chuẩn hóa trong form đăng nhập (form đọc sẵn ở middleware ReadLoginForm).</summary>
    public static string? Phone(HttpContext ctx) =>
        ctx.Request.HasFormContentType && ctx.Features.Get<Microsoft.AspNetCore.Http.Features.IFormFeature>()?.Form is { } form
            ? PhoneNumber.Normalize(form["Phone"]) ?? form["Phone"].ToString().Trim() : null;

    /// <summary>Thiết bị Tailscale: chỉ tin khi kết nối thật (trước khi đọc X-Forwarded-For) đến từ loopback.</summary>
    public static string? Device(HttpContext ctx)
    {
        var direct = ctx.Items[DirectIpKey] as IPAddress ?? ctx.Connection.RemoteIpAddress;
        if (direct is null || !IPAddress.IsLoopback(direct)) return null;
        return ctx.Request.Headers[TailscaleHeader].ToString() is { Length: > 0 } login ? login.Trim().ToLowerInvariant() : null;
    }

    /// <summary>Các khóa chia giới hạn của một lần đăng nhập (để kiểm trong test).</summary>
    public static IReadOnlyList<string> PartitionKeys(HttpContext ctx) =>
        new[] { Phone(ctx) is { } p ? "phone:" + p : null, Device(ctx) is { } d ? "device:" + d : null }.OfType<string>().ToList();

    private static string? UserBucket(HttpContext ctx)
    {
        if (ctx.User.FindFirstValue(ClaimTypes.NameIdentifier) is not { } id) return null;
        if (HttpMethods.IsPost(ctx.Request.Method) && ctx.Request.Path.Equals("/field/photos", StringComparison.OrdinalIgnoreCase)) return "upload:" + id;
        var handler = ctx.Request.Query["handler"].ToString();
        return handler.Contains("Export", StringComparison.OrdinalIgnoreCase) || ctx.Request.Path.Value?.EndsWith(".xlsx", StringComparison.OrdinalIgnoreCase) == true
            ? "export:" + id : null;
    }

    /// <summary>Ghi lại IP kết nối thật trước UseForwardedHeaders, và đọc sẵn form đăng nhập để bộ chia giới hạn đọc không cần chờ.</summary>
    public static IApplicationBuilder UseLoginFormBuffering(this IApplicationBuilder app) => app.Use(async (ctx, next) =>
    {
        ctx.Items[DirectIpKey] = ctx.Connection.RemoteIpAddress;
        if (IsLoginPost(ctx) && ctx.Request.HasFormContentType) await ctx.Request.ReadFormAsync();
        await next();
    });
}
