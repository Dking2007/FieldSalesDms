using System.Globalization;
using System.Text.Json;
using FieldSalesDms.Web.Domain;
using FieldSalesDms.Web.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace FieldSalesDms.Web.Pages.Field;

/// <summary>
/// Nhận ảnh từ photo.js, trả mã ảnh để gắn vào phiếu (operations-security 2.1). Chỉ có POST.
/// Phiếu đơn gửi thêm ô thumb (ảnh nhỏ JPEG) và meta: JSON {"takenAt":"…Z","lat":21.0,"lng":105.0,"dHash":"0f0f0f0f0f0f0f0f","fallback":false} (BR-161).
/// dHash là chuỗi 16 chữ số hex vì số 64 bit không đi nguyên vẹn qua JSON của trình duyệt.
/// </summary>
[RequestSizeLimit(PhotoService.MaxBytes + PhotoService.MaxThumbBytes + 64 * 1024)] // thêm chỗ cho phần đầu multipart
public class PhotosModel(PhotoService photos, ScopeService scope) : PageModel
{
    public IActionResult OnGet() => NotFound();

    public async Task<IActionResult> OnPostAsync(IFormFile? file, IFormFile? thumb, string? kind, string? meta, CancellationToken ct)
    {
        if (file is null || file.Length == 0) return new JsonResult(new { error = "Chưa có ảnh." }) { StatusCode = 400 };
        var k = Enum.TryParse<PhotoKind>(kind, out var parsed) && Enum.IsDefined(parsed) ? parsed : PhotoKind.ReceiptDocument;
        await using var stream = file.OpenReadStream();
        await using var thumbStream = thumb is { Length: > 0 } ? thumb.OpenReadStream() : null;
        var r = await photos.SaveAsync(await scope.CurrentAsync(), k, stream, file.Length, thumbStream, ParseMeta(meta), ct);
        if (r.Ok) return new JsonResult(new { id = r.Value!.Id, url = $"/photos/{r.Value.Id}" });
        return new JsonResult(new { error = r.Error }) { StatusCode = r.Errors.ContainsKey(PhotoService.LimitError) ? 429 : 400 };
    }

    private sealed record MetaJson(DateTime? TakenAt, double? Lat, double? Lng, string? DHash, bool Fallback);

    /// <summary>meta sai định dạng thì bỏ qua (ảnh vẫn lưu, không có giờ chụp thì không xét ảnh cũ).</summary>
    internal static PhotoMeta? ParseMeta(string? meta)
    {
        if (string.IsNullOrWhiteSpace(meta)) return null;
        try
        {
            var m = JsonSerializer.Deserialize<MetaJson>(meta, JsonSerializerOptions.Web);
            if (m?.TakenAt is not { } at) return null;
            long? hash = m.DHash is { Length: > 0 and <= 16 } h && ulong.TryParse(h, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var u) ? unchecked((long)u) : null;
            return new PhotoMeta(at.Kind == DateTimeKind.Unspecified ? DateTime.SpecifyKind(at, DateTimeKind.Utc) : at.ToUniversalTime(), m.Lat, m.Lng, hash, m.Fallback);
        }
        catch (JsonException) { return null; }
    }
}
