using System.Text.Json;
using FieldSalesDms.Web.Data;
using FieldSalesDms.Web.Domain;
using Microsoft.AspNetCore.Identity;
using QRCoder;

namespace FieldSalesDms.Web.Services;

/// <summary>
/// Xác thực hai lớp bằng mã TOTP (BR-205), dùng phần có sẵn của ASP.NET Core Identity (AuthenticatorTokenProvider, mã dự phòng).
/// Bắt buộc cho Trưởng phòng và Tổng hợp; Giám sát tùy chọn. Trang thiết lập hiện mã QR (QRCoder, SVG) và vẫn giữ khóa dạng chữ để gõ tay.
/// </summary>
public class TwoFactorService(UserManager<AppUser> users, AppDbContext db, IClock clock)
{
    /// <summary>Tên hiện trong ứng dụng xác thực, trùng chữ "FieldSales" trang thiết lập dặn người dùng gõ khi nhập khóa tay.</summary>
    public const string Issuer = "FieldSales";
    public const string Claim = "tfa";

    public static bool Required(System.Security.Claims.ClaimsPrincipal user) => user.IsInRole(AppRoles.Admin) || user.IsInRole(AppRoles.Analyst);

    /// <summary>Tạm bỏ bước đổi mật khẩu lần đầu và hai lớp khi chạy thử (quyết định 2026-12-19). Chỉ có tác dụng ở Development, máy thật luôn bắt buộc (BR-205).</summary>
    public static bool SkipLoginSteps(IHostEnvironment env, IConfiguration config) =>
        (env.IsDevelopment() && config.GetValue("Auth:SkipLoginSteps", false)) || PublicDemo.On(env, config);

    /// <summary>Khóa bí mật (Base32) để gõ vào ứng dụng xác thực; chưa có thì tạo. Created = vừa tạo (Identity đổi security stamp, phải làm mới phiên).</summary>
    public async Task<(string Key, bool Created)> KeyAsync(AppUser user)
    {
        var key = await users.GetAuthenticatorKeyAsync(user);
        if (!string.IsNullOrEmpty(key)) return (key, false);
        await users.ResetAuthenticatorKeyAsync(user);
        return ((await users.GetAuthenticatorKeyAsync(user))!, true);
    }

    /// <summary>Khóa chia nhóm 4 ký tự cho dễ gõ.</summary>
    public static string Grouped(string key) => string.Join(' ', key.Chunk(4).Select(c => new string(c))).ToLowerInvariant();

    public static string OtpAuthUri(string key, string phone) =>
        $"otpauth://totp/{Uri.EscapeDataString(Issuer)}:{Uri.EscapeDataString(phone)}?secret={key}&issuer={Uri.EscapeDataString(Issuer)}&digits=6&period=30";

    /// <summary>Mã QR của đường dẫn otpauth:// dạng SVG viết thẳng vào trang (không cần script, hợp CSP); co giãn theo viewBox.</summary>
    public static string QrSvg(string otpAuthUri)
    {
        using var data = QRCodeGenerator.GenerateQrCode(otpAuthUri, QRCodeGenerator.ECCLevel.M);
        return new SvgQRCode(data).GetGraphic(4, "#000000", "#ffffff", drawQuietZones: true, sizingMode: SvgQRCode.SizingMode.ViewBoxAttribute);
    }

    /// <summary>Bật hai lớp bằng mã 6 số đang hiện trên ứng dụng. Trả 10 mã dự phòng (chỉ hiện một lần) hoặc null nếu mã sai.</summary>
    public async Task<IReadOnlyList<string>?> EnableAsync(AppUser user, string code)
    {
        if (!await users.VerifyTwoFactorTokenAsync(user, users.Options.Tokens.AuthenticatorTokenProvider, Clean(code))) return null;
        await users.SetTwoFactorEnabledAsync(user, true);
        var codes = (await users.GenerateNewTwoFactorRecoveryCodesAsync(user, 10))!.ToList();
        await LogAsync(user, "Bật xác thực hai lớp");
        return codes;
    }

    public async Task<IReadOnlyList<string>> NewRecoveryCodesAsync(AppUser user)
    {
        var codes = (await users.GenerateNewTwoFactorRecoveryCodesAsync(user, 10))!.ToList();
        await LogAsync(user, "Tạo lại mã dự phòng hai lớp");
        return codes;
    }

    public static string Clean(string? code) => new((code ?? "").Where(char.IsAsciiLetterOrDigit).ToArray());

    /// <summary>Mã dự phòng Identity có dạng XXXXX-XXXXX; nhận cả khi gõ thiếu gạch, có dấu cách, chữ thường.</summary>
    public static string CleanRecovery(string? code)
    {
        var c = Clean(code).ToUpperInvariant();
        return c.Length == 10 ? c[..5] + "-" + c[5..] : c;
    }

    private async Task LogAsync(AppUser user, string reason)
    {
        db.AuditLogs.Add(new AuditLog
        {
            AtUtc = clock.UtcNow, UserId = user.Id, Entity = nameof(AppUser), Key = user.Id.ToString(), Action = AuditAction.Update, Reason = reason,
            NewValues = JsonSerializer.Serialize(new { TwoFactorEnabled = true }),
        });
        await db.SaveChangesAsync();
    }
}
