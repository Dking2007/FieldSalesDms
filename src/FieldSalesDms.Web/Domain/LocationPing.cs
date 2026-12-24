namespace FieldSalesDms.Web.Domain;

public enum LocationSource { Visit, Receipt, DayClose, AppOpen }

/// <summary>Điểm vị trí, chỉ ghi khi chuyên viên đang dùng app, trong giờ làm việc (BR-120). Không theo dõi nền.</summary>
public class LocationPing : IRepOwned
{
    public long Id { get; set; }
    public Guid RepId { get; set; }
    public DateTime AtUtc { get; set; }
    public DateOnly BusinessDate { get; set; }
    public double Latitude { get; set; }
    public double Longitude { get; set; }
    public double? AccuracyMeters { get; set; }
    public LocationSource Source { get; set; }
    /// <summary>Mã phiếu đơn, phiếu nhận hoặc chốt ngày sinh ra điểm này.</summary>
    public int? RefId { get; set; }
}
