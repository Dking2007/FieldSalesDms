namespace FieldSalesDms.Web.Services;

public enum DuplicateReason { SamePhone, SimilarNameNearby }

/// <summary>Phần thông tin một điểm bán dùng để so trùng.</summary>
public sealed record OutletGeo(int Id, string Name, string? Phone, string? SecondaryPhone, double? Lat, double? Lng);

/// <summary>
/// Nghi trùng điểm bán (BR-57, operations-security 2.6). Hàm thuần: trùng số điện thoại chuẩn hóa ở bất kỳ khoảng cách nào,
/// hoặc tên chuẩn hóa cách nhau ≤ 2 chữ và hai điểm cách nhau ≤ 300 m. Phần mềm chỉ gợi ý, Giám sát quyết định.
/// </summary>
public static class DuplicateRules
{
    public const int MaxNameDistance = 2;
    public const double NearbyMeters = 300;

    private static readonly string[] Prefixes = ["tap hoa", "cua hang", "quan", "dai ly"];

    /// <summary>Bỏ dấu, chữ thường, bỏ chữ chỉ loại cửa hàng ở đầu ("tạp hóa", "cửa hàng", "quán", "đại lý"), gộp khoảng trắng.</summary>
    public static string NormalizeName(string? name)
    {
        var s = TextSearch.Fold(name);
        s = new string(s.Select(c => char.IsLetterOrDigit(c) ? c : ' ').ToArray());
        s = string.Join(' ', s.Split(' ', StringSplitOptions.RemoveEmptyEntries));
        foreach (var p in Prefixes)
            if (s.StartsWith(p + " ")) { s = s[(p.Length + 1)..]; break; }
        return s;
    }

    public static int Levenshtein(string a, string b)
    {
        if (a.Length == 0) return b.Length;
        if (b.Length == 0) return a.Length;
        var prev = new int[b.Length + 1];
        var cur = new int[b.Length + 1];
        for (var j = 0; j <= b.Length; j++) prev[j] = j;
        for (var i = 1; i <= a.Length; i++)
        {
            cur[0] = i;
            for (var j = 1; j <= b.Length; j++)
                cur[j] = Math.Min(Math.Min(cur[j - 1] + 1, prev[j] + 1), prev[j - 1] + (a[i - 1] == b[j - 1] ? 0 : 1));
            (prev, cur) = (cur, prev);
        }
        return prev[b.Length];
    }

    /// <summary>Khoảng cách hai điểm (mét), null khi một trong hai chưa có vị trí.</summary>
    public static double? Distance(OutletGeo a, OutletGeo b) =>
        a is { Lat: { } la, Lng: { } lna } && b is { Lat: { } lb, Lng: { } lnb } ? Geo.DistanceMeters(la, lna, lb, lnb) : null;

    public static DuplicateReason? Match(OutletGeo a, OutletGeo b)
    {
        if (a.Id == b.Id && a.Id != 0) return null;
        var pa = Phones(a);
        if (pa.Count > 0 && Phones(b).Overlaps(pa)) return DuplicateReason.SamePhone;
        if (Distance(a, b) is { } d && d <= NearbyMeters)
        {
            var (na, nb) = (NormalizeName(a.Name), NormalizeName(b.Name));
            if (na.Length > 0 && nb.Length > 0 && Levenshtein(na, nb) <= MaxNameDistance) return DuplicateReason.SimilarNameNearby;
        }
        return null;
    }

    private static HashSet<string> Phones(OutletGeo o) =>
        new[] { o.Phone, o.SecondaryPhone }.Select(PhoneNumber.NormalizeContact).OfType<string>().ToHashSet();

    /// <summary>Câu lý do hiện cho Giám sát, ví dụ "Trùng số điện thoại, cách nhau 80 m".</summary>
    public static string Describe(DuplicateReason reason, double? meters)
    {
        var what = reason == DuplicateReason.SamePhone ? "Trùng số điện thoại" : "Tên gần giống";
        return meters is { } m ? $"{what}, cách nhau {Meters(m)}" : what;
    }

    public static string Meters(double m) => m < 1000 ? $"{Math.Round(m):0} m" : $"{m / 1000:0.#} km".Replace('.', ',');
}
