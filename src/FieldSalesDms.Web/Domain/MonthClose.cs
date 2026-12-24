namespace FieldSalesDms.Web.Domain;

public enum MonthCloseStatus { Open, Closed }

/// <summary>
/// Chốt sổ một tháng cho toàn phòng (BR-75): chốt xong mọi chứng từ của tháng bị khóa với mọi vai trò (MonthLockInterceptor).
/// Mở sổ chỉ Trưởng phòng, bắt buộc lý do (BR-76). Chốt lại thì Version tăng, Snapshot mới; bản cũ còn trong nhật ký sửa đổi.
/// </summary>
public class MonthClose : IAudited
{
    public int Id { get; set; }
    public int Year { get; set; }
    public int Month { get; set; }
    public MonthCloseStatus Status { get; set; }
    /// <summary>Tăng mỗi lần chốt (1 là lần chốt đầu).</summary>
    public int Version { get; set; }
    public Guid? ClosedById { get; set; }
    public DateTime? ClosedAtUtc { get; set; }
    /// <summary>Lý do chốt khi chưa đủ đối chiếu tháng đã duyệt.</summary>
    public string? CloseNote { get; set; }
    public Guid? ReopenedById { get; set; }
    public DateTime? ReopenedAtUtc { get; set; }
    public string? ReopenReason { get; set; }
    /// <summary>jsonb: ảnh chụp số liệu báo cáo tổng hợp lúc chốt.</summary>
    public string? Snapshot { get; set; }
    /// <summary>Đường dẫn file Excel tổng hợp dưới Storage:UploadsPath.</summary>
    public string? ExcelPath { get; set; }

    public string AuditKey => $"{Year}-{Month:00}";

    /// <summary>Ngày cuối của tháng (year, month).</summary>
    public static DateOnly LastDay(int year, int month) => new DateOnly(year, month, 1).AddMonths(1).AddDays(-1);
}

/// <summary>
/// Chứng từ thuộc về một ngày nghiệp vụ, bị khóa khi tháng của ngày đó đã chốt sổ (BR-75).
/// Dòng chứng từ không implement: MonthLockInterceptor tìm phiếu cha qua navigation.
/// </summary>
public interface IMonthLocked
{
    DateOnly LockDate { get; }
}

/// <summary>Ghi vào chứng từ của tháng đã chốt sổ (BR-75). Câu báo hiện thẳng cho người dùng.</summary>
public sealed class MonthLockedException(int year, int month)
    : InvalidOperationException($"Tháng {month:00}/{year} đã chốt sổ. Muốn sửa phải nhờ Trưởng phòng mở sổ.")
{
    public int Year { get; } = year;
    public int Month { get; } = month;
}
