using FieldSalesDms.Web.Domain;

namespace FieldSalesDms.Web.Services;

/// <summary>Trạng thái đối chiếu tháng của một chuyên viên (BR-73), để quét hồ sơ C8.</summary>
public sealed record SettlementState(Guid RepId, int Year, int Month, SettlementStatus Status, int SettlementId);

/// <summary>
/// Chỗ nối cho việc cuối tháng làm sau quét hồ sơ: đối chiếu tháng (C8, M7 Task 7) và bản có dấu (C9, M7 Task 9).
/// Bản tạm NoMonthEndStatusSource: chưa có đối chiếu nào, chưa có bản có dấu nào. Task 7/9 thay bằng bản đọc bảng thật.
/// </summary>
public interface IMonthEndStatusSource
{
    Task<IReadOnlyList<SettlementState>> SettlementsAsync(int year, int month, CancellationToken ct = default);

    /// <summary>Chuyên viên đã có ảnh bản có dấu "Báo cáo bán hàng tháng" của tháng đó (BR-151).</summary>
    Task<IReadOnlySet<Guid>> SignedReportRepsAsync(int year, int month, CancellationToken ct = default);
}

public sealed class NoMonthEndStatusSource : IMonthEndStatusSource
{
    public Task<IReadOnlyList<SettlementState>> SettlementsAsync(int year, int month, CancellationToken ct = default) =>
        Task.FromResult<IReadOnlyList<SettlementState>>([]);

    public Task<IReadOnlySet<Guid>> SignedReportRepsAsync(int year, int month, CancellationToken ct = default) =>
        Task.FromResult<IReadOnlySet<Guid>>(new HashSet<Guid>());
}
