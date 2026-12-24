using System.Globalization;

namespace FieldSalesDms.Web.Services;

/// <summary>Tọa độ gõ trên form. Trang dùng số kiểu Việt Nam nên tọa độ đọc, ghi riêng theo dấu chấm thập phân.</summary>
public static class GeoPoint
{
    /// <summary>Cả hai ô trống là chưa có vị trí. Error khác null thì không dùng được.</summary>
    public static (double? Lat, double? Lng, string? Error) Parse(string? lat, string? lng)
    {
        var (a, b) = (lat?.Trim() ?? "", lng?.Trim() ?? "");
        if (a == "" && b == "") return (null, null, null);
        if (!double.TryParse(a, NumberStyles.Float, CultureInfo.InvariantCulture, out var x) || !double.TryParse(b, NumberStyles.Float, CultureInfo.InvariantCulture, out var y))
            return (null, null, "Vị trí chưa đủ, hãy chọn lại trên bản đồ.");
        return x is >= 8 and <= 23.5 && y is >= 102 and <= 110 ? (Math.Round(x, 6), Math.Round(y, 6), null) : (null, null, "Vị trí nằm ngoài Việt Nam, hãy chọn lại trên bản đồ.");
    }

    public static string Text(double? v) => v?.ToString("0.######", CultureInfo.InvariantCulture) ?? "";
}

/// <summary>Model của _LatLngPicker.cshtml. CenterLat, CenterLng là chỗ mở bản đồ khi chưa có vị trí.</summary>
public record LatLngPicker(string? Lat, string? Lng, double CenterLat, double CenterLng, string Prefix = "Input");
