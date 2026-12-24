namespace FieldSalesDms.Web.Services;

/// <summary>
/// Số sổ sách và số đếm của đối chiếu tháng đã duyệt, cho K12 (BR-115). null: chưa có đối chiếu được duyệt, K12 chưa chấm.
/// M6 đăng ký <see cref="NoStockAccuracySource"/>; M7 thay bằng bản đọc MonthlySettlementLine (BookClosing, Counted) khi đối chiếu tháng Approved.
/// </summary>
public interface IStockAccuracySource
{
    Task<IReadOnlyList<(int Book, int Counted)>?> GetApprovedLinesAsync(Guid repId, int year, int month, CancellationToken ct);
}

/// <summary>Bản tạm tới M7: chưa có đối chiếu tháng nên luôn null.</summary>
public sealed class NoStockAccuracySource : IStockAccuracySource
{
    public Task<IReadOnlyList<(int Book, int Counted)>?> GetApprovedLinesAsync(Guid repId, int year, int month, CancellationToken ct) =>
        Task.FromResult<IReadOnlyList<(int Book, int Counted)>?>(null);
}
