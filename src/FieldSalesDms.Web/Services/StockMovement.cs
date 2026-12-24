namespace FieldSalesDms.Web.Services;

public enum StockMovementKind { Receipt, Sale, Adjustment }

/// <summary>
/// Một dòng làm đổi hàng trên tay của chuyên viên, ghép từ chứng từ (BR-21): nhận cộng, bán trừ, điều chỉnh cộng hoặc trừ.
/// Dựng bằng gán thuộc tính (không dùng hàm dựng) để EF dịch được Concat thành UNION ALL.
/// </summary>
public sealed record StockMovement
{
    public Guid RepId { get; init; }
    public int ProductId { get; init; }
    public DateTime AtUtc { get; init; }
    public DateOnly BusinessDate { get; init; }
    public int Quantity { get; init; }
    public StockMovementKind Kind { get; init; }
}
