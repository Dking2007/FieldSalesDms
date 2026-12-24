using FieldSalesDms.Web.Domain;

namespace FieldSalesDms.Web.Services;

/// <summary>
/// Khi nào phiếu đơn phải có ảnh (BR-37, BR-161, BR-193). Tắt RequireVisitPhoto thì không bắt. Nhập bù không chụp được tại chỗ nên không bắt (quyết định M4).
/// Nơi quen (điểm đã xác minh, có ảnh mặt tiền, GPS trong FamiliarPlaceRadiusMeters): có bán cần 1 ảnh hàng, không bán không cần ảnh.
/// Còn lại: cần ảnh mặt tiền cả khi không bán.
/// </summary>
public static class PhotoRule
{
    public static bool IsFamiliar(bool verified, bool hasFrontPhoto, double? distanceMeters, int familiarRadiusMeters) =>
        verified && hasFrontPhoto && distanceMeters is { } d && d <= familiarRadiusMeters;

    public static (bool WhenSold, bool WhenNotSold) Required(bool requireVisitPhoto, bool familiar, EntryMode mode) =>
        !requireVisitPhoto || mode == EntryMode.Backfilled ? (false, false) : familiar ? (true, false) : (true, true);

    public static bool HasFrontPhoto(Outlet o) => o.FrontPhotoId is not null || !string.IsNullOrEmpty(o.FrontPhotoPath);

    /// <summary>Khoảng cách từ GPS hiện tại tới điểm bán, null khi thiếu một trong hai.</summary>
    public static double? Distance(Outlet o, double? lat, double? lng) =>
        lat is { } la && lng is { } ln && o.Latitude is { } ol && o.Longitude is { } og ? Geo.DistanceMeters(la, ln, ol, og) : null;
}
