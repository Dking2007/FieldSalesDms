using System.Globalization;

namespace FieldSalesDms.Web.Services;

/// <summary>Đường dẫn các nút trên thẻ nơi quen và màn Hôm nay: Phiếu đơn (F3), Thêm điểm bán (F8), Nhận hàng (F12).</summary>
public static class FieldLinks
{
    public static string NewVisit(int outletId) => $"/field/phieu-don/{outletId}";

    public static string NewOutlet(double lat, double lng) =>
        $"/field/diem-ban/moi?lat={lat.ToString("0.######", CultureInfo.InvariantCulture)}&lng={lng.ToString("0.######", CultureInfo.InvariantCulture)}";

    public static string NewReceipt(int distributorId) => $"/field/hang/nhap-hang?npp={distributorId}";

    /// <summary>"cách 150 m", "cách 1,2 km" (khoảng cách hiện cho chuyên viên, làm tròn 10 m).</summary>
    public static string Distance(double meters) => meters < 1000
        ? $"cách {Math.Round(meters / 10) * 10:0} m"
        : $"cách {(meters / 1000).ToString("0.#", CultureInfo.GetCultureInfo("vi-VN"))} km";
}
