using FieldSalesDms.Web.Domain;

namespace FieldSalesDms.Web.Services;

/// <summary>Nhãn tiếng Việt của cờ và trạng thái phiếu đơn, một chỗ duy nhất (không hiện tên nội bộ trên giao diện, glossary.md).</summary>
public static class VisitFlagLabels
{
    public const string Backfilled = "Nhập bù";
    public const string NeedsFix = "Cần sửa";
    public const string Pending = "Chờ gửi";

    private static readonly (VisitFlags Flag, string Label)[] Labels =
    [
        (VisitFlags.FarFromOutlet, "Xa điểm bán"),
        (VisitFlags.NoGps, "Chưa có vị trí"),
        (VisitFlags.OffPlan, "Ngoài kế hoạch"),
        (VisitFlags.PhotoFallback, "Chụp dự phòng"),
        (VisitFlags.PhotoDuplicate, "Ảnh trùng"),
        (VisitFlags.PhotoStale, "Ảnh cũ"),
        (VisitFlags.ClockSkew, "Giờ máy lệch"),
        (VisitFlags.ImpossibleSpeed, "Di chuyển bất thường"),
        (VisitFlags.SameCoords, "Trùng tọa độ"),
        (VisitFlags.OddAccuracy, "Độ chính xác lạ"),
        (VisitFlags.PhotoFarFromOutlet, "Ảnh xa điểm bán"),
    ];

    /// <summary>Nhãn của một cờ đơn; rỗng nếu không phải cờ đơn đã biết.</summary>
    public static string Vi(VisitFlags single) => Labels.FirstOrDefault(x => x.Flag == single).Label ?? "";

    /// <summary>Các cờ có thể chọn để lọc (A3), theo thứ tự hiển thị.</summary>
    public static IReadOnlyList<(VisitFlags Flag, string Label)> Choices => Labels;

    /// <summary>Nhãn các cờ đang bật.</summary>
    public static IReadOnlyList<string> List(VisitFlags f) => Labels.Where(x => f.HasFlag(x.Flag)).Select(x => x.Label).ToList();

    /// <summary>Nhãn cờ cộng nhãn "Nhập bù" và "Cần sửa" khi phiếu như vậy.</summary>
    public static IReadOnlyList<string> All(VisitFlags f, EntryMode mode, VisitStatus status)
    {
        var list = List(f).ToList();
        if (mode == EntryMode.Backfilled) list.Add(Backfilled);
        if (status == VisitStatus.NeedsFix) list.Add(NeedsFix);
        return list;
    }
}
