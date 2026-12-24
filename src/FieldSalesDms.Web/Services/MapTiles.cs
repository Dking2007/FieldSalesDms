namespace FieldSalesDms.Web.Services;

/// <summary>Nền bản đồ Leaflet (BR-100) đọc từ cấu hình Map:*; mặc định OpenStreetMap, vệ tinh để trống nếu chưa cấu hình.</summary>
public sealed record MapTiles(string StreetUrl, string StreetAttribution, string SatelliteUrl, string SatelliteAttribution)
{
    public static MapTiles From(IConfiguration config) => new(
        config["Map:StreetUrl"] ?? "https://tile.openstreetmap.org/{z}/{x}/{y}.png", config["Map:StreetAttribution"] ?? "© OpenStreetMap",
        config["Map:SatelliteUrl"] ?? "", config["Map:SatelliteAttribution"] ?? "");
}
