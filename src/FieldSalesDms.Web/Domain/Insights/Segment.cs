namespace FieldSalesDms.Web.Domain;

/// <summary>
/// Nhóm điểm bán theo thói quen mua (market-intelligence §2.3): 5 nhóm cố định tên. <see cref="Centroid"/> là tâm cụm lần chạy gần nhất (đặc trưng đã chuẩn hóa 0–1),
/// lần sau khởi tạo k-means bằng tâm này để tên nhóm ổn định qua các tháng. Không có "chiến lược" hay sản phẩm nên giới thiệu (BR-220).
/// </summary>
public class Segment
{
    public int Id { get; set; }
    public string Name { get; set; } = "";
    /// <summary>Đặc điểm hiện trên giao diện.</summary>
    public string Description { get; set; } = "";
    public double[] Centroid { get; set; } = [];
    public int SortOrder { get; set; }
}

/// <summary>Điểm bán thuộc nhóm nào trong một tháng, kèm số bao mỗi tháng và chu kỳ mua lúc tính để hiện bảng nhóm.</summary>
public class OutletSegment
{
    public long Id { get; set; }
    public int OutletId { get; set; }
    public int Year { get; set; }
    public int Month { get; set; }
    public int SegmentId { get; set; }
    public Segment Segment { get; set; } = null!;
    /// <summary>Số bao trung bình mỗi tháng trong 90 ngày tới hết tháng.</summary>
    public int MonthlyQty { get; set; }
    /// <summary>Số ngày giữa hai lần mua; null khi chưa đủ 3 lần mua (BR-183).</summary>
    public double? CycleDays { get; set; }
}
