namespace FieldSalesDms.Web.Domain;

/// <summary>
/// Mẫu báo cáo theo mẫu giấy (excel-templates.md §4): một bản cho mỗi loại, nội dung là JSON (<c>ReportTemplateDefinition</c>).
/// Đổi chữ đầu trang, ô ký, cột tùy chọn không cần sửa code.
/// </summary>
public class ReportTemplate : IAudited
{
    /// <summary>MonthlySales, CustomerList hoặc MonthSummary.</summary>
    public string Kind { get; set; } = "";
    /// <summary>jsonb.</summary>
    public string Definition { get; set; } = "{}";
    public Guid? UpdatedById { get; set; }
    public DateTime UpdatedAtUtc { get; set; }

    public string AuditKey => Kind;
}

public enum SignedReportKind { MonthlySales, CustomerList }

/// <summary>
/// Ảnh bản báo cáo tháng đã ký, đóng dấu (BR-151). Tải bản mới thì bản cũ bị xóa mềm. Khóa theo ngày cuối tháng khi tháng đã chốt sổ (BR-75).
/// </summary>
public class SignedReport : IAudited, IRepOwned, IMonthLocked
{
    public int Id { get; set; }
    public Guid RepId { get; set; }
    public AppUser Rep { get; set; } = null!;
    public int Year { get; set; }
    public int Month { get; set; }
    public SignedReportKind Kind { get; set; }
    /// <summary>Đường dẫn tương đối dưới Storage:UploadsPath.</summary>
    public string ScanPath { get; set; } = "";
    public int? DistributorId { get; set; }
    public Guid UploadedById { get; set; }
    public DateTime UploadedAtUtc { get; set; }
    public bool IsDeleted { get; set; }
    public DateTime? DeletedAtUtc { get; set; }
    public Guid? DeletedById { get; set; }

    public string AuditKey => $"BCD-{Kind}-{Year}-{Month:00}-{RepId.ToString("N")[..6]}";

    DateOnly IMonthLocked.LockDate => MonthClose.LastDay(Year, Month);
}

/// <summary>Tối đa 3 dòng nhận xét thị trường của chuyên viên cho báo cáo bán hàng tháng (BR-155).</summary>
public class MonthlyMarketNote : IAudited, IRepOwned, IMonthLocked
{
    public const int MaxLines = 3;

    public int Id { get; set; }
    public Guid RepId { get; set; }
    public int Year { get; set; }
    public int Month { get; set; }
    public List<string> Lines { get; set; } = [];
    public Guid UpdatedById { get; set; }
    public DateTime UpdatedAtUtc { get; set; }

    public string AuditKey => $"NXTT-{Year}-{Month:00}-{RepId.ToString("N")[..6]}";

    DateOnly IMonthLocked.LockDate => MonthClose.LastDay(Year, Month);
}
