using System.Numerics;
using FieldSalesDms.Web.Data;
using FieldSalesDms.Web.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace FieldSalesDms.Web.Services;

/// <summary>Thông tin máy gửi kèm ảnh phiếu đơn (BR-161): giờ chụp theo máy, GPS lúc chụp, dHash 64 bit, chụp dự phòng qua input capture.</summary>
public sealed record PhotoMeta(DateTime TakenAtUtc, double? Lat, double? Lng, long? DHash, bool IsFallback);

/// <summary>
/// Ảnh nghiệp vụ của chuyên viên: gửi trước, nhận mã rồi gắn vào chứng từ (operations-security 2.1).
/// Kiểm dung lượng, đúng ảnh, kích thước và giới hạn trong ngày (BR-206); chỉ người trong phạm vi mở được (BR-50..53).
/// </summary>
public class PhotoService(AppDbContext db, ScopeService scope, SettingService settings, IClock clock, IOptions<StorageOptions> storage,
    IWebHostEnvironment env, ILogger<PhotoService> log)
{
    /// <summary>Thư mục con dưới Storage:UploadsPath. /uploads không phục vụ thư mục này.</summary>
    public const string Folder = "photos";
    public const int MaxBytes = 3 * 1024 * 1024;
    public const int MaxSide = 2560;
    /// <summary>Khóa lỗi khi đã đủ số ảnh trong ngày, để trang trả 429.</summary>
    public const string LimitError = "DailyPhotoLimit";

    public const string NotAnImage = "Tệp gửi lên không phải ảnh.";
    public const string TooHeavy = "Ảnh quá nặng, tối đa 3 MB.";
    public const string TooLarge = "Ảnh quá lớn, cạnh dài tối đa 2560 điểm ảnh.";
    public const string BadSignature = "Chữ ký không hợp lệ, hãy ký lại.";
    /// <summary>Ảnh nhỏ tối đa 300 KB, cạnh dài tối đa 640 điểm ảnh; sai thì bỏ ảnh nhỏ, vẫn lưu ảnh chính.</summary>
    public const int MaxThumbBytes = 300 * 1024, MaxThumbSide = 640;
    public const int MaxSignatureBytes = 200 * 1024;

    private string Root => storage.Value.Root(env.ContentRootPath);

    public Task<ServiceResult<Photo>> SaveAsync(UserScope s, PhotoKind kind, Stream content, long length, CancellationToken ct = default) =>
        SaveAsync(s, kind, content, length, null, null, ct);

    /// <summary>Lưu ảnh kèm ảnh nhỏ (tùy chọn) và thông tin chụp (BR-161). Chữ ký đi qua SaveSignatureAsync.</summary>
    public async Task<ServiceResult<Photo>> SaveAsync(UserScope s, PhotoKind kind, Stream content, long length, Stream? thumb, PhotoMeta? meta, CancellationToken ct = default)
    {
        if (!s.IsRep) throw new ForbiddenException("Chỉ chuyên viên bán hàng gửi ảnh chứng từ.");
        if (kind == PhotoKind.Signature) return ServiceResult<Photo>.Fail(BadSignature);
        if (length > MaxBytes) return ServiceResult<Photo>.Fail(TooHeavy);
        var bytes = await ReadCappedAsync(content, MaxBytes, ct);
        if (bytes is null) return ServiceResult<Photo>.Fail(TooHeavy);
        if (!ImageProbe.TryRead(bytes, out var type, out var w, out var h)) return ServiceResult<Photo>.Fail(NotAnImage);
        if (Math.Max(w, h) > MaxSide) return ServiceResult<Photo>.Fail(TooLarge);
        var thumbBytes = thumb is null ? null : await ReadCappedAsync(thumb, MaxThumbBytes, ct);
        if (thumbBytes is not null && !(ImageProbe.TryRead(thumbBytes, out var tt, out var tw, out var th) && tt == "image/jpeg" && Math.Max(tw, th) <= MaxThumbSide))
            thumbBytes = null;
        return await StoreAsync(s, kind, bytes, type, w, h, thumbBytes, meta, countsToLimit: true, ct);
    }

    /// <summary>Chữ ký tay lúc chốt ngày (BR-40): chỉ PNG, tối đa 200 KB, không tính vào giới hạn ảnh trong ngày (BR-206).</summary>
    public async Task<ServiceResult<Photo>> SaveSignatureAsync(UserScope s, byte[] png, CancellationToken ct = default)
    {
        if (!s.IsRep) throw new ForbiddenException("Chỉ chuyên viên bán hàng ký chốt ngày.");
        if (png.Length > MaxSignatureBytes || !ImageProbe.TryRead(png, out var type, out var w, out var h) || type != "image/png" || Math.Max(w, h) > MaxSide)
            return ServiceResult<Photo>.Fail(BadSignature);
        return await StoreAsync(s, PhotoKind.Signature, png, type, w, h, null, null, countsToLimit: false, ct);
    }

    /// <summary>Mã băm ảnh phiếu đơn và ảnh mặt tiền của chuyên viên trong days ngày gần nhất, để gắn cờ ảnh trùng (BR-161, BR-201).</summary>
    public async Task<IReadOnlyList<long>> RecentHashesAsync(Guid repId, int days, Guid? exceptPhotoId = null)
    {
        var since = clock.UtcNow.AddDays(-days);
        return await db.Photos.Where(p => p.RepId == repId && p.Hash != null && p.UploadedAtUtc >= since && p.Id != exceptPhotoId
                && (p.Kind == PhotoKind.VisitCheckIn || p.Kind == PhotoKind.OutletFront))
            .Select(p => p.Hash!.Value).ToListAsync();
    }

    /// <summary>Số bit khác nhau giữa hai dHash; ≤ 5 là ảnh trùng (BR-161).</summary>
    public static int HammingDistance(long a, long b) => BitOperations.PopCount((ulong)(a ^ b));

    private async Task<ServiceResult<Photo>> StoreAsync(UserScope s, PhotoKind kind, byte[] bytes, string type, int w, int h, byte[]? thumbBytes, PhotoMeta? meta, bool countsToLimit, CancellationToken ct)
    {
        var now = clock.UtcNow;
        var today = clock.BusinessDate(now);
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        await RepLock.AcquireAsync(db, s.UserId, ct);

        var limit = await settings.GetIntAsync("DailyPhotoLimit", 300);
        if (countsToLimit && await db.Photos.CountAsync(p => p.RepId == s.UserId && p.BusinessDate == today && p.Kind != PhotoKind.Signature, ct) >= limit)
        {
            await ReportLimitAsync(s.UserId, today, limit, ct);
            await tx.CommitAsync(ct);
            return ServiceResult<Photo>.Fail(LimitError, $"Hôm nay bạn đã gửi đủ {limit} ảnh, không gửi thêm được. Văn phòng đã được báo.");
        }

        var photo = new Photo
        {
            Id = Guid.NewGuid(), RepId = s.UserId, Kind = kind, ContentType = type, SizeBytes = bytes.Length, Width = w, Height = h,
            BusinessDate = today, UploadedAtUtc = now,
            TakenAtUtc = meta is null ? null : DateTime.SpecifyKind(meta.TakenAtUtc, DateTimeKind.Utc), Lat = meta?.Lat, Lng = meta?.Lng, Hash = meta?.DHash, IsFallback = meta?.IsFallback ?? false,
        };
        photo.RelativePath = $"{Folder}/{today:yyyy}/{today:MM}/{photo.Id:N}.{(type == "image/png" ? "png" : "jpg")}";
        if (thumbBytes is not null) photo.ThumbRelativePath = $"{Folder}/{today:yyyy}/{today:MM}/{photo.Id:N}_t.jpg";
        var full = await WriteAsync(photo.RelativePath, bytes, ct);
        var thumbFull = photo.ThumbRelativePath is { } tp ? await WriteAsync(tp, thumbBytes!, ct) : null;
        try
        {
            db.Photos.Add(photo);
            await db.SaveChangesAsync(ct);
            await tx.CommitAsync(ct);
        }
        catch
        {
            File.Delete(full);
            if (thumbFull is not null) File.Delete(thumbFull);
            throw;
        }
        return ServiceResult<Photo>.Success(photo);
    }

    /// <summary>Ảnh và đường dẫn file, hoặc null nếu không có hay người đang xem không được thấy (trang trả 404, không phải 403).</summary>
    public async Task<(Photo Photo, string FullPath)?> OpenAsync(UserScope s, Guid photoId)
    {
        var photo = await db.Photos.AsNoTracking().FirstOrDefaultAsync(p => p.Id == photoId);
        if (photo is null || !await scope.CanSeeRepAsync(s, photo.RepId)) return null;
        var full = Path.GetFullPath(Path.Combine(Root, photo.RelativePath));
        return full.StartsWith(Root + Path.DirectorySeparatorChar) && File.Exists(full) ? (photo, full) : null;
    }

    /// <summary>Ảnh nhỏ (hoặc ảnh chính nếu máy không gửi ảnh nhỏ), cùng cách kiểm phạm vi như OpenAsync.</summary>
    public async Task<(string ContentType, string FullPath)?> OpenThumbAsync(UserScope s, Guid photoId)
    {
        if (await OpenAsync(s, photoId) is not { } found) return null;
        var full = found.Photo.ThumbRelativePath is { } tp ? Path.GetFullPath(Path.Combine(Root, tp)) : null;
        return full is not null && full.StartsWith(Root + Path.DirectorySeparatorChar) && File.Exists(full) ? ("image/jpeg", full) : (found.Photo.ContentType, found.FullPath);
    }

    /// <summary>Ảnh đã gắn vào một chứng từ chưa: phiếu nhận, phiếu đơn, ảnh mặt tiền điểm bán, chữ ký chốt ngày.</summary>
    public async Task<bool> IsAttachedAsync(Guid photoId) =>
        await db.StockReceipts.AnyAsync(r => r.DocumentPhotoId == photoId) || await db.Visits.AnyAsync(v => v.PhotoId == photoId)
        || await db.Outlets.AnyAsync(o => o.FrontPhotoId == photoId) || await db.DayCloses.AnyAsync(d => d.SignaturePhotoId == photoId)
        || await db.OutletChangeRequests.AnyAsync(r => r.PhotoId == photoId);

    private async Task<string> WriteAsync(string relativePath, byte[] bytes, CancellationToken ct)
    {
        var full = Path.Combine(Root, relativePath);
        Directory.CreateDirectory(Path.GetDirectoryName(full)!);
        var temp = full + ".tmp";
        await File.WriteAllBytesAsync(temp, bytes, ct);
        File.Move(temp, full);
        return full;
    }

    /// <summary>Báo Trưởng phòng lần đầu bị chặn trong ngày (BR-206): một dòng nhật ký sửa đổi và một dòng cảnh báo.</summary>
    private async Task ReportLimitAsync(Guid repId, DateOnly today, int limit, CancellationToken ct)
    {
        var phone = await db.Users.Where(u => u.Id == repId).Select(u => u.UserName).SingleAsync(ct) ?? "";
        var since = clock.StartOfDayUtc(today);
        if (await db.AuditLogs.AnyAsync(l => l.Entity == LimitError && l.Key == phone && l.AtUtc >= since, ct)) return;
        db.AuditLogs.Add(new AuditLog { AtUtc = clock.UtcNow, UserId = repId, Entity = LimitError, Key = phone, Action = AuditAction.Insert, Reason = "Vượt giới hạn ảnh trong ngày" });
        await db.SaveChangesAsync(ct);
        log.LogWarning("Chuyên viên {Phone} vượt giới hạn {Limit} ảnh trong ngày {Date}", phone, limit, today);
    }

    private static async Task<byte[]?> ReadCappedAsync(Stream content, int max, CancellationToken ct)
    {
        using var buffer = new MemoryStream();
        var chunk = new byte[81920];
        for (int n; (n = await content.ReadAsync(chunk, ct)) > 0;)
        {
            buffer.Write(chunk, 0, n);
            if (buffer.Length > max) return null;
        }
        return buffer.ToArray();
    }
}
