using FieldSalesDms.Web.Domain;

namespace FieldSalesDms.Web.Services;

/// <summary>Số liệu tổng hợp một ngày từ các điểm vị trí (BR-121, 126). Hàm thuần; Task 9 (TravelService) dùng lại cho hành trình ngày.</summary>
public static class TravelSummary
{
    public sealed record Day(DateTime? FirstAtUtc, DateTime? LastAtUtc, int PlacesCount, double EstimatedMeters, int PingCount);

    /// <summary>
    /// Giờ đầu, giờ cuối, số điểm bán đã đến (phiếu đơn khác nhau), quãng đường ước tính (tổng đường chim bay giữa các điểm liên tiếp theo giờ), số điểm vị trí.
    /// </summary>
    public static Day Summarize(IEnumerable<LocationPing> pings)
    {
        var list = pings.OrderBy(p => p.AtUtc).ToList();
        if (list.Count == 0) return new(null, null, 0, 0, 0);
        double meters = 0;
        for (var i = 1; i < list.Count; i++)
            meters += Geo.DistanceMeters(list[i - 1].Latitude, list[i - 1].Longitude, list[i].Latitude, list[i].Longitude);
        var places = list.Where(p => p.Source == LocationSource.Visit && p.RefId is not null).Select(p => p.RefId).Distinct().Count();
        return new(list[0].AtUtc, list[^1].AtUtc, places, Math.Round(meters, 0), list.Count);
    }
}
