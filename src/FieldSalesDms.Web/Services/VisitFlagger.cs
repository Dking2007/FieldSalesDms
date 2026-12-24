using FieldSalesDms.Web.Domain;

namespace FieldSalesDms.Web.Services;

/// <summary>Ảnh gắn với phiếu: giờ chụp theo máy, GPS lúc chụp, dHash, chụp dự phòng (BR-161).</summary>
public sealed record PhotoInfo(DateTime TakenAt, double? Lat, double? Lng, long? Hash, bool IsFallback);

/// <summary>
/// Mọi thứ cần để gắn cờ một phiếu đơn, VisitService gom từ CSDL và cấu hình. Giờ đều là UTC.
/// LastVisitedAtSameDevice: giờ lập lớn nhất của các phiếu tại chỗ trước đó cùng máy (BR-202). PreviousVisit: phiếu tại chỗ có GPS liền trước trong ngày (BR-201).
/// OtherOutletsAtSameCoords: số điểm bán khác có phiếu cùng tọa độ tới 6 chữ số trong 30 ngày. LastTwoAccuracies: độ chính xác GPS của 2 phiếu tại chỗ gần nhất.
/// </summary>
public sealed record FlagContext(
    EntryMode Mode, double? Lat, double? Lng, double? Accuracy,
    double? OutletLat, double? OutletLng, int CheckInRadiusMeters,
    bool CommuneInPlan,
    DateTime VisitedAt, DateTime ReceivedAt, DateTime? SentAt, int ClockSkewMinutes,
    DateTime? LastVisitedAtSameDevice,
    (DateTime At, double Lat, double Lng)? PreviousVisit, int ImpossibleSpeedKmh,
    int OtherOutletsAtSameCoords, IReadOnlyList<double?> LastTwoAccuracies,
    PhotoInfo? Photo, int PhotoMaxAgeMinutes, IReadOnlyList<long> RecentHashes30d);

/// <summary>Gắn cờ cho Giám sát xem (BR-16, 32, 33, 38, 161, 201, 202). Chỉ là cờ, không chặn lưu, không tự phạt. Hàm thuần, không đọc CSDL.</summary>
public static class VisitFlagger
{
    /// <summary>Hai dHash khác nhau tối đa bấy nhiêu bit thì coi là ảnh trùng (BR-161).</summary>
    public const int DuplicateBits = 5;

    public static (VisitFlags Flags, int? DistanceMeters, bool SuggestOutletCoords) Compute(FlagContext c)
    {
        var f = VisitFlags.None;
        int? distance = null;
        var suggest = false;
        var hasOutlet = c.OutletLat is not null && c.OutletLng is not null;

        if (!c.CommuneInPlan) f |= VisitFlags.OffPlan;

        if (c.Mode == EntryMode.OnSite)
        {
            if (c.Lat is not { } lat || c.Lng is not { } lng) f |= VisitFlags.NoGps;
            else
            {
                if (hasOutlet)
                {
                    distance = (int)Math.Round(Geo.DistanceMeters(lat, lng, c.OutletLat!.Value, c.OutletLng!.Value));
                    if (distance > c.CheckInRadiusMeters) f |= VisitFlags.FarFromOutlet;
                }
                else suggest = true; // BR-38: phiếu tại chỗ đầu tiên có GPS đề xuất lấy làm vị trí điểm bán

                if (c.PreviousVisit is { } prev)
                {
                    var meters = Geo.DistanceMeters(prev.Lat, prev.Lng, lat, lng);
                    var hours = (c.VisitedAt - prev.At).TotalHours;
                    if (hours <= 0 ? meters > c.CheckInRadiusMeters : meters / 1000 / hours > c.ImpossibleSpeedKmh) f |= VisitFlags.ImpossibleSpeed;
                }
                if (c.OtherOutletsAtSameCoords >= 2) f |= VisitFlags.SameCoords;
            }
            if (c.Accuracy is { } acc && (acc == 0 || (c.LastTwoAccuracies.Count >= 2 && c.LastTwoAccuracies.Take(2).All(a => a == acc)))) f |= VisitFlags.OddAccuracy;
            // Giờ lập đi lùi so với phiếu trước của cùng máy (dung sai 1 phút). Không so với giờ gửi: hàng đợi gửi theo thứ tự lập là hợp lệ (BR-202)
            if (c.LastVisitedAtSameDevice is { } last && c.VisitedAt < last.AddMinutes(-1)) f |= VisitFlags.ClockSkew;
        }

        // Lúc gửi, giờ máy lệch giờ máy chủ quá ClientClockSkewMinutes (BR-202)
        if (c.SentAt is { } sent && Math.Abs((sent - c.ReceivedAt).TotalMinutes) > c.ClockSkewMinutes) f |= VisitFlags.ClockSkew;

        if (c.Photo is { } p)
        {
            if (p.IsFallback) f |= VisitFlags.PhotoFallback;
            if (c.VisitedAt - p.TakenAt > TimeSpan.FromMinutes(c.PhotoMaxAgeMinutes)) f |= VisitFlags.PhotoStale;
            if (hasOutlet && p.Lat is { } pl && p.Lng is { } pg && Geo.DistanceMeters(pl, pg, c.OutletLat!.Value, c.OutletLng!.Value) > c.CheckInRadiusMeters)
                f |= VisitFlags.PhotoFarFromOutlet;
            if (p.Hash is { } h && c.RecentHashes30d.Any(old => PhotoService.HammingDistance(old, h) <= DuplicateBits)) f |= VisitFlags.PhotoDuplicate;
        }
        return (f, distance, suggest);
    }
}
