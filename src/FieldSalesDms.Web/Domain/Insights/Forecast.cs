namespace FieldSalesDms.Web.Domain;

/// <summary>
/// Dự báo số bao một tuần của một chuyên viên (khu vực phụ trách, BR-179) × một sản phẩm, tạo ở lần chạy thứ Hai <see cref="RunDate"/> (market-intelligence §2.2).
/// <see cref="Horizon"/> 1 là tuần bắt đầu đúng ngày chạy, 8 là tuần thứ tám. Chỉ để tham khảo, không phải mức phải đạt (BR-114).
/// </summary>
public class Forecast : IRepOwned
{
    public long Id { get; set; }
    public DateOnly RunDate { get; set; }
    public Guid RepId { get; set; }
    public int ProductId { get; set; }
    public DateOnly WeekStart { get; set; }
    public int Horizon { get; set; }
    public double Predicted { get; set; }
    public double Low80 { get; set; }
    public double High80 { get; set; }
    public string Model { get; set; } = "";
    public DateTime CreatedAtUtc { get; set; }
}

/// <summary>
/// Sai số dự báo đo được của một tuần (BR-168): so số thật với dự báo làm từ thứ Hai tuần trước đó, theo phạm vi
/// (<c>all</c>, <c>b{phân hiệu}</c>, <c>r{chuyên viên}</c>, mỗi loại kèm hoặc không kèm <c>|p{sản phẩm}</c>). <see cref="Mape"/> tính bằng %.
/// </summary>
public class ForecastAccuracy
{
    public long Id { get; set; }
    public DateOnly WeekStart { get; set; }
    public string Scope { get; set; } = "";
    public double Mape { get; set; }
    public int PointCount { get; set; }
}
