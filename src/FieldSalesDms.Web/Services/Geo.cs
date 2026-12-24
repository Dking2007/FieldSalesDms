namespace FieldSalesDms.Web.Services;

/// <summary>Khoảng cách trên mặt đất (Haversine, bán kính Trái Đất 6 371 000 m).</summary>
public static class Geo
{
    private const double EarthRadius = 6_371_000;

    public static double DistanceMeters(double lat1, double lng1, double lat2, double lng2)
    {
        static double Rad(double d) => d * Math.PI / 180;
        var dLat = Rad(lat2 - lat1);
        var dLng = Rad(lng2 - lng1);
        var a = Math.Sin(dLat / 2) * Math.Sin(dLat / 2) + Math.Cos(Rad(lat1)) * Math.Cos(Rad(lat2)) * Math.Sin(dLng / 2) * Math.Sin(dLng / 2);
        return 2 * EarthRadius * Math.Asin(Math.Min(1, Math.Sqrt(a)));
    }

    /// <summary>Hình chữ nhật bao quanh vòng tròn bán kính meters, để lọc thô bằng SQL trước khi tính khoảng cách thật.</summary>
    public static (double MinLat, double MaxLat, double MinLng, double MaxLng) Box(double lat, double lng, double meters)
    {
        var dLat = meters / EarthRadius * 180 / Math.PI;
        var dLng = dLat / Math.Max(0.01, Math.Cos(lat * Math.PI / 180));
        return (lat - dLat, lat + dLat, lng - dLng, lng + dLng);
    }
}
