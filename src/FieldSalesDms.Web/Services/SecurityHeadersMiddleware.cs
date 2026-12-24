namespace FieldSalesDms.Web.Services;

/// <summary>
/// Header bảo mật cho mọi phản hồi (security.md, technology-analysis §2.7): CSP có nonce, chặn nhúng khung, nosniff, Referrer-Policy, Permissions-Policy.
/// style-src-attr cho phép thuộc tính style (thanh tiến độ, màu biểu đồ tính ở máy chủ); thẻ &lt;style&gt; và tệp CSS ngoài vẫn chỉ từ chính máy chủ.
/// </summary>
public sealed class SecurityHeadersMiddleware(RequestDelegate next, IConfiguration config)
{
    private readonly string _imgSources = string.Join(' ', MapTileOrigins(config).Prepend("'self' data: blob:"));

    public Task InvokeAsync(HttpContext ctx, CspNonce nonce)
    {
        ctx.Response.OnStarting(() =>
        {
            var h = ctx.Response.Headers;
            // Trang thử JS tự viết (chỉ mở ở máy phát triển và khi chạy test) có script nội tuyến
            if (!ctx.Request.Path.StartsWithSegments("/js/tests")) h.ContentSecurityPolicy = Policy(nonce.Value);
            h.XContentTypeOptions = "nosniff";
            h["Referrer-Policy"] = "same-origin";
            h["Permissions-Policy"] = "camera=(self), geolocation=(self), microphone=()";
            return Task.CompletedTask;
        });
        return next(ctx);
    }

    public string Policy(string nonce) =>
        "default-src 'self'; " +
        $"script-src 'self' 'nonce-{nonce}'; " +
        "style-src 'self'; style-src-attr 'unsafe-inline'; " +
        $"img-src {_imgSources}; " +
        "media-src 'self' blob:; connect-src 'self'; font-src 'self'; " +
        "frame-ancestors 'none'; base-uri 'self'; form-action 'self'; object-src 'none'";

    /// <summary>Gốc của máy chủ ảnh nền bản đồ trong cấu hình Map:* (BR-100), ví dụ https://tile.openstreetmap.org.</summary>
    public static IEnumerable<string> MapTileOrigins(IConfiguration config)
    {
        var urls = new[] { config["Map:StreetUrl"] ?? "https://tile.openstreetmap.org/{z}/{x}/{y}.png", config["Map:SatelliteUrl"] ?? "" };
        foreach (var url in urls.Where(u => u.Length > 0))
        {
            var wildcard = url.Contains("{s}.", StringComparison.Ordinal);
            if (!Uri.TryCreate(url.Replace("{s}", "a").Replace("{z}", "0").Replace("{x}", "0").Replace("{y}", "0").Replace("{r}", ""), UriKind.Absolute, out var u)) continue;
            var host = wildcard ? "*." + u.Host[(u.Host.IndexOf('.') + 1)..] : u.Host;
            yield return $"{u.Scheme}://{host}";
            // OpenStreetMap còn phục vụ ở a/b/c.tile.openstreetmap.org
            if (host == "tile.openstreetmap.org") yield return $"{u.Scheme}://*.tile.openstreetmap.org";
        }
    }
}
