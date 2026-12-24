namespace FieldSalesDms.Web.Domain;

public enum ArchivePeriodKind { Month, Quarter, Year }

/// <summary>
/// Gói lưu trữ đã niêm phong của một kỳ đã chốt sổ (BR-164). Tệp mã hóa AES-256-GCM theo khối nằm dưới Storage:ArchivePath (ngoài wwwroot).
/// Máy chủ không lưu mật khẩu: chỉ lưu salt, số vòng PBKDF2, khóa dữ liệu đã bọc bằng khóa từ mật khẩu (thẻ GCM của lần bọc là phần kiểm mật khẩu)
/// và khóa dữ liệu bọc bằng khóa công khai của kho (BR-166). Không đánh dấu IAudited; mỗi thao tác ghi ArchiveAccess (có nhật ký).
/// </summary>
public class ArchivePackage
{
    public const int MaxFailedAttempts = 5;
    public static readonly TimeSpan LockFor = TimeSpan.FromMinutes(15);

    public int Id { get; set; }
    public Guid PackageGuid { get; set; }
    public ArchivePeriodKind PeriodKind { get; set; }
    /// <summary>Ngày đầu kỳ (ngày 1 của tháng, quý, năm).</summary>
    public DateOnly PeriodStart { get; set; }
    /// <summary>Null = toàn phòng.</summary>
    public int? BranchId { get; set; }
    public Branch? Branch { get; set; }
    /// <summary>Đường dẫn tương đối dưới Storage:ArchivePath.</summary>
    public string FilePath { get; set; } = "";
    /// <summary>Salt của PBKDF2 sinh khóa từ mật khẩu.</summary>
    public byte[] Salt { get; set; } = [];
    public int KdfIterations { get; set; }
    /// <summary>Tiền tố nonce 4 byte của các khối (cũng nằm trong phần đầu tệp).</summary>
    public byte[] Nonce { get; set; } = [];
    /// <summary>Khóa dữ liệu bọc AES-GCM bằng khóa từ mật khẩu: bản mã || thẻ.</summary>
    public byte[] WrappedDek { get; set; } = [];
    public byte[] WrapNonce { get; set; } = [];
    /// <summary>Khóa dữ liệu bọc RSA-OAEP-SHA256 bằng khóa công khai của kho.</summary>
    public byte[] RecoveryWrappedDek { get; set; } = [];
    /// <summary>SHA-256 (hex) của bản rõ (tệp zip).</summary>
    public string ContentSha256 { get; set; } = "";
    /// <summary>SHA-256 (hex) của cả tệp mã hóa, để kiểm hằng đêm không cần mật khẩu.</summary>
    public string CipherSha256 { get; set; } = "";
    public long SizeBytes { get; set; }
    public int FileCount { get; set; }
    public Guid CreatedById { get; set; }
    public AppUser? CreatedBy { get; set; }
    public DateTime CreatedAtUtc { get; set; }
    public DateTime? PasswordChangedAt { get; set; }
    public int FailedAttempts { get; set; }
    public DateTime? LockedUntil { get; set; }
    /// <summary>Đặt khi một tháng trong kỳ bị mở sổ sau lúc niêm phong (BR-76): gói vẫn mở được nhưng không còn là bản đang hiệu lực.</summary>
    public DateTime? SupersededAtUtc { get; set; }
    public DateTime? LastIntegrityCheckUtc { get; set; }
    public bool IntegrityOk { get; set; } = true;
}

public enum ArchiveAccessKind { CreateVault, Seal, Open, Download, ChangePassword, FailedAttempt, Recover }

/// <summary>Nhật ký truy cập kho (BR-165): ai, lúc nào, làm gì, được hay không. Không có mật khẩu, không có khóa. Mỗi dòng tự có một dòng AuditLog.</summary>
public class ArchiveAccess : IAudited
{
    public long Id { get; set; }
    /// <summary>Null với lần tạo kho.</summary>
    public int? PackageId { get; set; }
    public Guid UserId { get; set; }
    public DateTime AtUtc { get; set; }
    public ArchiveAccessKind Kind { get; set; }
    public bool Success { get; set; }

    public string AuditKey => PackageId is { } p ? $"{p}/{Kind}" : Kind.ToString();
}
