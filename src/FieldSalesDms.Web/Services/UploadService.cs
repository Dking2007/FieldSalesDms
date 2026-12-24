using Microsoft.Extensions.Options;

namespace FieldSalesDms.Web.Services;

/// <summary>Ảnh người dùng tải lên, nằm ngoài wwwroot và chỉ người đã đăng nhập mở được (/uploads/…).</summary>
public class UploadService(IOptions<StorageOptions> storage, IWebHostEnvironment env)
{
    private const int MaxBytes = 5 * 1024 * 1024;
    public const string NotAnImage = "Chỉ nhận ảnh JPG, PNG hoặc WebP, tối đa 5 MB.";

    private string Root => storage.Value.Root(env.ContentRootPath);

    /// <summary>Lưu ảnh, trả đường dẫn tương đối để ghi vào CSDL. Loại ảnh xét theo nội dung, không tin tên file.</summary>
    public async Task<string> SaveImageAsync(Stream content, string folder)
    {
        using var buffer = new MemoryStream();
        var chunk = new byte[81920];
        for (int n; (n = await content.ReadAsync(chunk)) > 0;)
        {
            buffer.Write(chunk, 0, n);
            if (buffer.Length > MaxBytes) throw new ArgumentException(NotAnImage);
        }
        var ext = Extension(buffer.GetBuffer().AsSpan(0, (int)buffer.Length)) ?? throw new ArgumentException(NotAnImage);

        var relative = $"{folder}/{DateTime.UtcNow:yyyy/MM}/{Guid.NewGuid():N}.{ext}";
        var path = Path.Combine(Root, relative);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        await File.WriteAllBytesAsync(path, buffer.ToArray());
        return relative;
    }

    /// <summary>Thư mục chỉ mở qua trang có kiểm phạm vi: ảnh nghiệp vụ (/photos/{id}), ảnh bản có dấu và file tổng hợp chốt sổ (trang cuối tháng, lưu trữ).</summary>
    public const string SignedReportsFolder = "signed-reports", ReportsFolder = "reports";
    private static readonly string[] PrivateFolders = [PhotoService.Folder, SignedReportsFolder, ReportsFolder];

    /// <summary>Đường dẫn thật của file cho /uploads/…, hoặc null nếu không có, nằm ngoài thư mục ảnh, hay thuộc thư mục riêng (chỉ mở sau khi kiểm phạm vi).</summary>
    public string? Resolve(string relativePath)
    {
        var path = ResolvePrivate(relativePath);
        return path is null || PrivateFolders.Any(f => path.StartsWith(Path.Combine(Root, f) + Path.DirectorySeparatorChar)) ? null : path;
    }

    /// <summary>Đường dẫn thật của file kể cả thư mục riêng; người gọi phải kiểm phạm vi trước.</summary>
    public string? ResolvePrivate(string relativePath)
    {
        var path = Path.GetFullPath(Path.Combine(Root, relativePath));
        return path.StartsWith(Root + Path.DirectorySeparatorChar) && File.Exists(path) ? path : null;
    }

    /// <summary>Ghi file do hệ thống tạo (ví dụ Excel tổng hợp lúc chốt sổ) vào đường dẫn tương đối cố định; trả đường dẫn thật.</summary>
    public async Task<string> SaveFileAsync(string relativePath, byte[] content, CancellationToken ct = default)
    {
        var path = Path.GetFullPath(Path.Combine(Root, relativePath));
        if (!path.StartsWith(Root + Path.DirectorySeparatorChar)) throw new ArgumentException("Đường dẫn không hợp lệ.", nameof(relativePath));
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        await File.WriteAllBytesAsync(path, content, ct);
        return path;
    }

    /// <summary>Xóa file hệ thống vừa ghi khi giao dịch hỏng (không dùng cho chứng từ).</summary>
    public void DeleteFile(string relativePath)
    {
        var path = Path.GetFullPath(Path.Combine(Root, relativePath));
        if (path.StartsWith(Root + Path.DirectorySeparatorChar) && File.Exists(path)) File.Delete(path);
    }

    public static string ContentType(string path) => Path.GetExtension(path) switch { ".png" => "image/png", ".webp" => "image/webp", _ => "image/jpeg" };

    private static string? Extension(ReadOnlySpan<byte> b) =>
        b.StartsWith<byte>([0xFF, 0xD8, 0xFF]) ? "jpg"
        : b.StartsWith<byte>([0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A]) ? "png"
        : b.Length > 12 && b.StartsWith("RIFF"u8) && b[8..12].SequenceEqual("WEBP"u8) ? "webp"
        : null;
}
