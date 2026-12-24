namespace FieldSalesDms.Web.Services;

public enum PhoneFixKind { Ok, Cleaned, PrefixChanged, Empty, Invalid }

/// <summary>Kết quả chuẩn hóa một số liên hệ; Note là câu tiếng Việt cho người nhập biết đã sửa gì.</summary>
public record PhoneFix(string? Value, PhoneFixKind Kind, string? Note);

/// <summary>Chuẩn hóa số điện thoại Việt Nam để làm tên đăng nhập: chỉ giữ chữ số, đổi +84/84 thành 0, đúng 10 số.</summary>
public static class PhoneNumber
{
    public static string? Normalize(string? input)
    {
        if (string.IsNullOrWhiteSpace(input)) return null;
        var d = new string(input.Where(char.IsAsciiDigit).ToArray());
        if (d.StartsWith("84") && d.Length == 11) d = "0" + d[2..];
        return d.Length == 10 && d[0] == '0' ? d : null;
    }

    /// <summary>Đầu số 11 số cũ → đầu số 10 số (chuyển đổi năm 2018).</summary>
    public static readonly IReadOnlyDictionary<string, string> LegacyPrefixes = new Dictionary<string, string>
    {
        ["0120"] = "070", ["0121"] = "079", ["0122"] = "077", ["0126"] = "076", ["0128"] = "078",
        ["0123"] = "083", ["0124"] = "084", ["0125"] = "085", ["0127"] = "081", ["0129"] = "082",
        ["0162"] = "032", ["0163"] = "033", ["0164"] = "034", ["0165"] = "035",
        ["0166"] = "036", ["0167"] = "037", ["0168"] = "038", ["0169"] = "039",
        ["0186"] = "056", ["0188"] = "058", ["0199"] = "059",
    };

    /// <summary>
    /// Chuẩn hóa số liên hệ của điểm bán, nhà phân phối (BR-152): nhận cả số 11 số cũ và máy bàn.
    /// Khác Normalize: tên đăng nhập chỉ nhận di động 10 số.
    /// </summary>
    public static PhoneFix Fix(string? input)
    {
        var raw = input?.Trim() ?? "";
        if (raw.Length == 0) return new(null, PhoneFixKind.Empty, null);

        var d = new string(raw.Where(char.IsAsciiDigit).ToArray());
        if (d.StartsWith("84") && d.Length is (11 or 12)) d = "0" + d[2..];

        if (d.Length == 11 && LegacyPrefixes.TryGetValue(d[..4], out var now))
            return new(now + d[4..], PhoneFixKind.PrefixChanged, $"Đổi đầu số cũ {d[..4]} sang {now}");

        var mobile = d.Length == 10 && d[0] == '0' && "35789".Contains(d[1]);
        var landline = d.Length is 10 or 11 && d.StartsWith("02");
        if (!mobile && !landline) return new(null, PhoneFixKind.Invalid, "Số điện thoại không đúng");

        return d == raw ? new(d, PhoneFixKind.Ok, null) : new(d, PhoneFixKind.Cleaned, "Bỏ dấu chấm, dấu cách trong số điện thoại");
    }

    public static string? NormalizeContact(string? input) => Fix(input).Value;

    /// <summary>Hiện dạng 0912 345 678, máy bàn 11 số dạng 0203 3000 001.</summary>
    public static string Format(string normalized) => normalized.Length switch
    {
        10 => $"{normalized[..4]} {normalized[4..7]} {normalized[7..]}",
        11 => $"{normalized[..4]} {normalized[4..8]} {normalized[8..]}",
        _ => normalized,
    };
}
