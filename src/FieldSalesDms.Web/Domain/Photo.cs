namespace FieldSalesDms.Web.Domain;

/// <summary>Signature: chữ ký chốt ngày, không tính vào giới hạn ảnh trong ngày.</summary>
public enum PhotoKind { ReceiptDocument, VisitCheckIn, OutletFront, Other, Signature }

/// <summary>
/// Ảnh nghiệp vụ chuyên viên gửi lên trước, nhận mã rồi mới gắn vào chứng từ (operations-security 2.1).
/// File nằm ngoài wwwroot, chỉ mở qua /photos/{id} sau khi kiểm phạm vi. Không phải chứng từ nên không ghi nhật ký.
/// </summary>
public class Photo : IRepOwned
{
    public Guid Id { get; set; }
    public Guid RepId { get; set; }
    public PhotoKind Kind { get; set; }
    /// <summary>Đường dẫn dưới thư mục Storage:UploadsPath, ví dụ photos/2026/12/&lt;guid&gt;.jpg.</summary>
    public string RelativePath { get; set; } = "";
    public string ContentType { get; set; } = "";
    public int SizeBytes { get; set; }
    public int Width { get; set; }
    public int Height { get; set; }
    /// <summary>Ngày nghiệp vụ lúc gửi, để đếm giới hạn ảnh trong ngày (BR-206).</summary>
    public DateOnly BusinessDate { get; set; }
    public DateTime UploadedAtUtc { get; set; }

    /// <summary>Giờ chụp theo máy (BR-161), GPS lúc chụp, dHash 64 bit tính ở trình duyệt, chụp dự phòng qua input capture.</summary>
    public DateTime? TakenAtUtc { get; set; }
    public double? Lat { get; set; }
    public double? Lng { get; set; }
    public long? Hash { get; set; }
    public bool IsFallback { get; set; }
    /// <summary>Ảnh nhỏ cạnh &lt;guid&gt;_t.jpg, null khi máy không gửi.</summary>
    public string? ThumbRelativePath { get; set; }
}
