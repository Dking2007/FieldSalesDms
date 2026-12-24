using System.Globalization;
using Microsoft.AspNetCore.Html;

namespace FieldSalesDms.Web.Services;

/// <summary>Hình nhỏ đi kèm con số (design-system.md): vạch so cùng kỳ và đường 8 tuần. Chỉ ghép số, không có chữ người dùng nhập.</summary>
public static class MiniChart
{
    private static readonly CultureInfo Vi = CultureInfo.GetCultureInfo("vi-VN");
    private static string F(double v) => v.ToString("0.#", CultureInfo.InvariantCulture);

    /// <summary>Thanh = đã đạt bao nhiêu phần của cả kỳ năm trước; vạch đen = phần thời gian đã qua.</summary>
    public static IHtmlContent Bullet(int qty, int target, decimal elapsed, string band)
    {
        var pct = target <= 0 ? 0 : Math.Min(100, 100.0 * qty / target);
        var tip = target <= 0 ? $"Đã bán {qty.ToString("N0", Vi)} bao|Chưa có số cùng kỳ năm trước"
            : $"Bằng {(100.0 * qty / target).ToString("0", Vi)}% cả kỳ này năm trước|{qty.ToString("N0", Vi)} / {target.ToString("N0", Vi)} bao|Vạch đen: {F((double)elapsed * 100)}% thời gian đã qua";
        return new HtmlString($"<span class=\"blt\" data-tt=\"{tip}\" aria-label=\"{tip.Replace("|", ". ")}\"><i class=\"{band}\" style=\"width:{F(pct)}%\"></i><em style=\"left:{F(Math.Min(100, (double)elapsed * 100))}%\"></em></span>");
    }

    /// <summary>So với kỳ khác: luôn có dấu và chữ, không chỉ dựa vào màu. versus rỗng khi nơi đặt đã nói rõ so với gì. versus, unit do code đặt, không nhận chữ người dùng nhập.</summary>
    public static IHtmlContent Delta(decimal? pct, string versus = "", string unit = "%")
    {
        if (pct is not { } p) return new HtmlString("<em class=\"dl\">Chưa đủ số để so sánh</em>");
        var n = Math.Abs(p).ToString("0.#", Vi);
        if (n == "0") return new HtmlString($"<em class=\"dl\">{(versus == "" ? "Không đổi" : "Bằng " + versus)}</em>");
        var (css, mark, word) = p > 0 ? ("up", "▲", "Tăng") : ("down", "▼", "Giảm");
        return new HtmlString($"<em class=\"dl {css}\"><span class=\"visually-hidden\">{word}</span><i class=\"dp\"><span aria-hidden=\"true\">{mark}</span> {n}{unit}</i>{(versus == "" ? "" : " so " + versus)}</em>");
    }

    /// <summary>Chiều cao cột theo %: luôn tính từ 0 để cột tỷ lệ đúng với số; tối thiểu 4% để cột nhỏ vẫn thấy được.</summary>
    public static double BarPct(double value, double max) => max <= 0 ? 4 : Math.Max(4, value / max * 100);

    public static IHtmlContent Spark(IReadOnlyList<int> data, string band, int w = 84, int h = 30, string unit = "tuần")
    {
        if (data.Count < 2 || data.All(v => v == 0)) return new HtmlString("<span></span>");
        var (min, max) = (data.Min(), data.Max());
        double X(int i) => 3 + (w - 8.0) * i / (data.Count - 1);
        double Y(int v) => max == min ? h / 2.0 : 4 + (h - 8.0) * (max - v) / (max - min);
        var points = string.Join(' ', data.Select((v, i) => F(X(i)) + "," + F(Y(v))));
        return new HtmlString($"<svg class=\"spk {band}\" width=\"{w}\" height=\"{h}\" viewBox=\"0 0 {w} {h}\" role=\"img\" aria-label=\"{data.Count} {unit}: từ {data[0].ToString("N0", Vi)} tới {data[^1].ToString("N0", Vi)}\" data-tt=\"{data.Count} {unit} gần nhất|Từ {data[0].ToString("N0", Vi)} tới {data[^1].ToString("N0", Vi)}|Cao nhất {max.ToString("N0", Vi)}, thấp nhất {min.ToString("N0", Vi)}\"><polyline points=\"{points}\"/><circle cx=\"{F(X(data.Count - 1))}\" cy=\"{F(Y(data[^1]))}\" r=\"3.5\"/></svg>");
    }
}
