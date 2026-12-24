using FieldSalesDms.Web.Domain;

namespace FieldSalesDms.Web.Services;

/// <summary>Một điểm trên bản đồ: chỉ có số (không có chuỗi người dùng nhập, ops-security 3.2). Health null khi chưa có đơn.</summary>
public sealed record MapPoint(int Id, double Lat, double Lng, OutletType Type, OutletTier Tier, int? Health, OutletLabels Labels, LifecycleStage Stage);
public sealed record MapCluster(double Lat, double Lng, int Count);
public sealed record MapData(IReadOnlyList<MapCluster> Clusters, IReadOnlyList<MapPoint> Points);

/// <summary>
/// Gom cụm theo lưới phía máy chủ (BR-104), thay cho Leaflet.markercluster (chưa duyệt, quy ước chung mục 4).
/// Chiếu Web Mercator ở mức zoom, chia ô cellPx điểm ảnh; ô có ≥ 2 điểm thành một cụm (tâm = trung bình); zoom ≥ disableAtZoom thì trả hết điểm.
/// </summary>
public static class GridCluster
{
    public static MapData Build(IReadOnlyList<MapPoint> points, int zoom, int cellPx = 60, int disableAtZoom = 15)
    {
        if (points.Count == 0) return new([], []);
        if (zoom >= disableAtZoom) return new([], points);
        var clusters = new List<MapCluster>();
        var singles = new List<MapPoint>();
        foreach (var cell in points.GroupBy(p => Cell(p.Lat, p.Lng, zoom, cellPx)))
        {
            var list = cell.ToList();
            if (list.Count == 1) singles.Add(list[0]);
            else clusters.Add(new MapCluster(list.Average(p => p.Lat), list.Average(p => p.Lng), list.Count));
        }
        return new(clusters, singles);
    }

    /// <summary>Tọa độ điểm ảnh Web Mercator ở mức zoom (ô 256 px).</summary>
    public static (double X, double Y) Pixel(double lat, double lng, int zoom)
    {
        var scale = 256d * Math.Pow(2, zoom);
        var s = Math.Sin(Math.Clamp(lat, -85.05112878, 85.05112878) * Math.PI / 180);
        return ((lng + 180) / 360 * scale, (0.5 - Math.Log((1 + s) / (1 - s)) / (4 * Math.PI)) * scale);
    }

    private static (long, long) Cell(double lat, double lng, int zoom, int cellPx)
    {
        var (x, y) = Pixel(lat, lng, zoom);
        return ((long)Math.Floor(x / cellPx), (long)Math.Floor(y / cellPx));
    }
}
