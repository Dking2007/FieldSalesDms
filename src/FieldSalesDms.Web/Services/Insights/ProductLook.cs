using System.Globalization;

namespace FieldSalesDms.Web.Services.Insights;

/// <summary>
/// Màu và logo bốn mặt hàng chính (design-system.md, mẫu design/parts/viz.js): Sản phẩm A xanh lá cây hình lá, Sản phẩm E vàng sóng nước,
/// Sản phẩm F nhịp cầu, Sản phẩm B ba nét mảnh. Nhận theo đầu tên sản phẩm; mặt hàng khác lấy màu theo thứ tự và hình thoi.
/// </summary>
public static class ProductLook
{
    private static readonly (string Prefix, string Color, Func<string, string, string> Glyph)[] Known =
    [
        ("Sản phẩm A", "#1F4FBF", (c, b) => $"<path d=\"M12 2.5C5.6 8 5 14.6 12 21.5c7-6.9 6.4-13.5 0-19z\" fill=\"{c}\"/><path d=\"M12 9v12.5M12 14l-2.8-2.6M12 17l2.8-2.8\" stroke=\"{b}\" stroke-width=\"1.7\" stroke-linecap=\"round\" fill=\"none\"/>"),
        ("Sản phẩm E", "#C68600", (c, _) => $"<path d=\"M2.5 7.5c3.2-3.4 6.3-3.4 9.5 0s6.3 3.4 9.5 0M2.5 13c3.2-3.4 6.3-3.4 9.5 0s6.3 3.4 9.5 0M2.5 18.5c3.2-3.4 6.3-3.4 9.5 0s6.3 3.4 9.5 0\" stroke=\"{c}\" stroke-width=\"2.6\" stroke-linecap=\"round\" fill=\"none\"/>"),
        ("Sản phẩm F", "#C2281D", (c, _) => $"<path d=\"M2 16.5h20M3.5 16.5c0-12.5 17-12.5 17 0M8 16.5V9.2M12 16.5V7.2M16 16.5V9.2M5 20.5h14\" stroke=\"{c}\" stroke-width=\"2.2\" stroke-linecap=\"round\" fill=\"none\"/>"),
        ("Sản phẩm B", "#0E8F7C", (c, _) => $"<path d=\"M6 8.5v11M12 4.5v15M18 8.5v11\" stroke=\"{c}\" stroke-width=\"3\" stroke-linecap=\"round\" fill=\"none\"/>"),
        // Hình thoi như mặt hàng khác, nhưng màu cố định để điện thoại và văn phòng giống nhau
        ("Sản phẩm C", "#6E8F72", Diamond),
        ("Sản phẩm D", "#8C6FA8", Diamond),
    ];

    private static string Diamond(string c, string _) => $"<path d=\"M12 3l8 9-8 9-8-9z\" fill=\"{c}\"/>";

    private static int? Find(string name) =>
        Array.FindIndex(Known, k => name.StartsWith(k.Prefix, true, CultureInfo.GetCultureInfo("vi-VN"))) is var i and >= 0 ? i : null;

    /// <summary>Màu của sản phẩm; <paramref name="index"/> là thứ tự trong danh sách, dùng khi không phải mặt hàng chính.</summary>
    public static string Color(string name, int index) => Find(name) is { } i ? Known[i].Color : ChartPalette.Of(index);

    /// <summary>Logo SVG: nền vuông bo góc màu sản phẩm, hình trắng ở giữa.</summary>
    public static string Mark(string name, int index, int size = 24)
    {
        var c = Color(name, index);
        var glyph = Find(name) is { } i ? Known[i].Glyph("#fff", c) : Diamond("#fff", c);
        return $"<svg class=\"mkl\" viewBox=\"0 0 32 32\" width=\"{size}\" height=\"{size}\" aria-hidden=\"true\"><rect width=\"32\" height=\"32\" rx=\"8\" fill=\"{c}\"/><g transform=\"translate(5 5) scale(.92)\">{glyph}</g></svg>";
    }

    /// <summary>Hình vỏ bao cách điệu màu sản phẩm (mẫu design/parts/viz.js), không phải ảnh bao thật.</summary>
    public static string Pack(string name, int index, int height)
    {
        var c = Color(name, index);
        var glyph = Find(name) is { } i ? Known[i].Glyph(c, "#fff") : Diamond(c, "#fff");
        string Dark(double k) => "#" + string.Concat(Enumerable.Range(0, 3).Select(n => ((int)(Convert.ToInt32(c.Substring(1 + 2 * n, 2), 16) * k)).ToString("X2")));
        var size = name.Length <= 8 ? 8 : Math.Max(4, 64 / name.Length);
        return $"<svg class=\"pack\" viewBox=\"0 0 62 86\" width=\"{height * 62 / 86}\" height=\"{height}\" aria-hidden=\"true\"><path d=\"M50 8l10-5v75l-10 6z\" fill=\"{Dark(.7)}\"/><path d=\"M4 8l10-5h46L50 8z\" fill=\"{Dark(.86)}\"/>"
            + $"<path d=\"M4 8h46v76H4z\" fill=\"{c}\"/><path d=\"M4 8h46v15H4z\" fill=\"{Dark(.86)}\"/><path d=\"M4 23h46\" stroke=\"#fff\" stroke-opacity=\".55\" stroke-width=\".8\"/><path d=\"M4 66h46v18H4z\" fill=\"{Dark(.52)}\"/>"
            + $"<circle cx=\"27\" cy=\"44\" r=\"14\" fill=\"#fff\"/><g transform=\"translate(18.5 35.5) scale(.71)\">{glyph}</g><text x=\"27\" y=\"78\" text-anchor=\"middle\" font-size=\"{size}\" font-weight=\"700\" fill=\"#fff\">{System.Net.WebUtility.HtmlEncode(name)}</text></svg>";
    }
}
