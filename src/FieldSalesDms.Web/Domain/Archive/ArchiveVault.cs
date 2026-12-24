namespace FieldSalesDms.Web.Domain;

/// <summary>
/// Kho lưu trữ có khóa (BR-166), đúng một dòng (Id = 1). Không lưu khóa khôi phục: chỉ lưu mã băm PBKDF2 của nó (để so) và khóa riêng RSA 3072
/// đã mã hóa bằng khóa sinh từ khóa khôi phục. Khóa công khai bọc thêm khóa dữ liệu của từng gói để mở lại khi quên mật khẩu.
/// Không đánh dấu IAudited để khóa đã bọc không bị chép vào nhật ký; lần tạo kho ghi ArchiveAccess (có nhật ký).
/// </summary>
public class ArchiveVault
{
    public const int SingletonId = 1;

    public int Id { get; set; } = SingletonId;
    public byte[] RecoveryKeyHash { get; set; } = [];
    public byte[] RecoveryHashSalt { get; set; } = [];
    /// <summary>Khóa công khai RSA 3072, dạng SubjectPublicKeyInfo.</summary>
    public byte[] PublicKey { get; set; } = [];
    /// <summary>Khóa riêng PKCS#8 mã hóa AES-256-GCM (bản mã || thẻ 16 byte).</summary>
    public byte[] EncryptedPrivateKey { get; set; } = [];
    public byte[] PrivateKeySalt { get; set; } = [];
    public byte[] PrivateKeyNonce { get; set; } = [];
    /// <summary>Số vòng PBKDF2-SHA256 dùng cho cả mã băm và khóa bọc khóa riêng.</summary>
    public int KdfIterations { get; set; }
    public DateTime CreatedAtUtc { get; set; }
    public Guid CreatedById { get; set; }
}
