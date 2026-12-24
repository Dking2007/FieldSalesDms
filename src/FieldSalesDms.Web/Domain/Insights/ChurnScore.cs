namespace FieldSalesDms.Web.Domain;

/// <summary>
/// Khả năng điểm đang mua thôi mua trong 60 ngày tới (market-intelligence §2.4), tính hằng tháng tới ngày <see cref="AsOf"/>.
/// <see cref="Method"/> "Rule" khi lịch sử chưa đủ ca mất để học (dùng điểm sức khỏe), "Logistic" khi đủ. Kèm tối đa 3 lý do lớn nhất.
/// </summary>
public class ChurnScore
{
    public long Id { get; set; }
    public int OutletId { get; set; }
    public DateOnly AsOf { get; set; }
    public DateTime ComputedAtUtc { get; set; }
    public double Probability { get; set; }
    public string[] TopReasons { get; set; } = [];
    public string Method { get; set; } = "";
}
