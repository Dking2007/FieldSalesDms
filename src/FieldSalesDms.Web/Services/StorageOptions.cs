namespace FieldSalesDms.Web.Services;

/// <summary>Mục "Storage" trong cấu hình. Thư mục ảnh luôn nằm ngoài wwwroot.</summary>
public sealed class StorageOptions
{
    public string UploadsPath { get; set; } = "uploads";

    /// <summary>Thư mục gói lưu trữ đã niêm phong (BR-164): ngoài wwwroot và ngoài thư mục ảnh, phải nằm trong bản sao lưu.</summary>
    public string ArchivePath { get; set; } = "archive";

    /// <summary>Đường dẫn tuyệt đối; đường dẫn tương đối tính từ thư mục gốc của ứng dụng.</summary>
    public string Root(string contentRoot) => Path.GetFullPath(Path.Combine(contentRoot, UploadsPath));

    public string ArchiveRoot(string contentRoot) => Path.GetFullPath(Path.Combine(contentRoot, ArchivePath));
}
