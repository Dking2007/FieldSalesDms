namespace FieldSalesDms.Web.Domain;

/// <summary>Mẫu Báo cáo tùy chọn của một người (BR-192). Definition là jsonb: nút nhanh hoặc khoảng ngày, cách xem, cột.</summary>
public class SavedReport : ITimestamped
{
    public int Id { get; set; }
    public Guid OwnerId { get; set; }
    public string Name { get; set; } = "";
    public string Definition { get; set; } = "{}";
    public DateTime CreatedAtUtc { get; set; }
    public DateTime UpdatedAtUtc { get; set; }
}
