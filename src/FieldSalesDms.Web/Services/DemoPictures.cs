using System.Net;
using System.Text;

namespace FieldSalesDms.Web.Services;

/// <summary>Hình vẽ minh họa cho dữ liệu mẫu (BR-182), chép từ bản mẫu design/parts/viz.js: mặt tiền cửa hàng, phiếu xuất kho, chữ ký. Không phải ảnh thật.</summary>
internal static class DemoPictures
{
    private const string Font = "font-family=\"Be Vietnam Pro,Segoe UI,sans-serif\"";
    private static string Pick(Random r, params string[] a) => a[r.Next(a.Length)];
    private static string N(FormattableString s) => FormattableString.Invariant(s);

    public static string Shop(string name, int seed)
    {
        var r = new Random(seed);
        var kind = r.Next(3);
        var (sign, wall, awning) = (Pick(r, "#A51C22", "#1C4FA3", "#17693B", "#B4560C", "#0E6A78"), Pick(r, "#EFE3C8", "#DCE6E0", "#F0D9C4", "#E3E0EC", "#F5EBD0"), Pick(r, "#C8322B", "#2F6FB5", "#2E8B57"));
        var sky = new[] { "#9CC7E8", "#B7CEDD", "#F1CFA6" }[kind];
        var sb = new StringBuilder("<svg xmlns=\"http://www.w3.org/2000/svg\" viewBox=\"30 0 180 120\" width=\"720\" height=\"480\">");
        sb.Append($"<defs><linearGradient id=\"s\" x1=\"0\" y1=\"0\" x2=\"0\" y2=\"1\"><stop offset=\"0\" stop-color=\"{sky}\"/><stop offset=\"1\" stop-color=\"#EEF4F4\"/></linearGradient></defs><rect width=\"240\" height=\"120\" fill=\"url(#s)\"/>");
        if (kind != 1) sb.Append("<rect x=\"200\" y=\"62\" width=\"4\" height=\"40\" fill=\"#7A5A3A\"/><circle cx=\"202\" cy=\"52\" r=\"17\" fill=\"#4E8B57\"/><circle cx=\"192\" cy=\"60\" r=\"11\" fill=\"#5F9C66\"/>");
        sb.Append(kind switch
        {
            0 => $"<polygon points=\"30,40 120,14 210,40\" fill=\"#9B4A34\"/><rect x=\"38\" y=\"40\" width=\"164\" height=\"64\" fill=\"{wall}\"/>",
            1 => $"<rect x=\"34\" y=\"4\" width=\"172\" height=\"100\" fill=\"{wall}\"/><rect x=\"34\" y=\"4\" width=\"172\" height=\"5\" fill=\"#B9AE97\"/><g fill=\"#7FA3BD\" stroke=\"#fff\" stroke-width=\"2\"><rect x=\"56\" y=\"12\" width=\"26\" height=\"16\"/><rect x=\"107\" y=\"12\" width=\"26\" height=\"16\"/><rect x=\"158\" y=\"12\" width=\"26\" height=\"16\"/></g>",
            _ => $"<rect x=\"32\" y=\"26\" width=\"176\" height=\"78\" fill=\"{wall}\"/><polygon points=\"26,28 214,28 206,20 34,20\" fill=\"#8492A0\"/>",
        });
        sb.Append("<rect y=\"103\" width=\"240\" height=\"17\" fill=\"#A7A39A\"/><rect y=\"103\" width=\"240\" height=\"2.5\" fill=\"#C9C5BA\"/>");
        sb.Append($"<rect x=\"54\" y=\"33\" width=\"132\" height=\"17\" fill=\"{sign}\"/><text x=\"120\" y=\"45.5\" text-anchor=\"middle\" font-size=\"10.5\" font-weight=\"700\" fill=\"#fff\" {Font}>{WebUtility.HtmlEncode(name)}</text><rect x=\"52\" y=\"54\" width=\"136\" height=\"50\" fill=\"#3D3A38\"/>");
        Goods(57, 10);
        sb.Append("<rect x=\"132\" y=\"60\" width=\"22\" height=\"44\" fill=\"#7A5230\"/><rect x=\"135\" y=\"64\" width=\"16\" height=\"18\" fill=\"#A9C4CF\"/>");
        Goods(158, 4);
        sb.Append("<rect x=\"56\" y=\"92\" width=\"58\" height=\"12\" fill=\"#8B6238\"/><rect x=\"54\" y=\"90\" width=\"62\" height=\"3\" fill=\"#B98A55\"/>");
        for (var i = 0; i < 10; i++)
        {
            var stripe = i % 2 == 1 ? "#fff" : awning;
            sb.Append(N($"<path d=\"M{48 + i * 14.4:0.#} 51h14.4l-1 9q-6.2 4-12.4 0z\" fill=\"{stripe}\"/>"));
        }
        if (r.Next(3) > 0)
            sb.Append($"<g transform=\"translate({60 + r.Next(60)} 101)\" fill=\"none\"><g stroke=\"#1F2937\" stroke-width=\"2.4\"><circle cy=\"7\" r=\"5.5\"/><circle cx=\"24\" cy=\"7\" r=\"5.5\"/></g><path d=\"M0 7 8-1 17-1 24 7M17-1 21-8\" stroke=\"{sign}\" stroke-width=\"3.4\" stroke-linecap=\"round\"/><path d=\"M5-3 16-3\" stroke=\"#111827\" stroke-width=\"3\" stroke-linecap=\"round\"/></g>");
        return sb.Append("</svg>").ToString();

        void Goods(int x, int count)
        {
            for (var j = 0; j < 3; j++)
            {
                sb.Append($"<rect x=\"{x - 1}\" y=\"{71 + j * 12}\" width=\"{count * 7 + 1}\" height=\"1.6\" fill=\"#6B4A2B\"/>");
                for (var i = 0; i < count; i++) sb.Append($"<rect x=\"{x + i * 7}\" y=\"{63 + j * 12 + r.Next(2)}\" width=\"5.6\" height=\"8\" fill=\"{Pick(r, "#D8483E", "#E7B53C", "#3C7FC0", "#F1EFE6", "#4B9E67", "#C96A2B")}\"/>");
            }
        }
    }

    public static string Receipt(string distributor, string no, DateOnly day, string rep, IEnumerable<(string Product, int Qty)> lines)
    {
        static string T(int x, int y, string text, string attr) => $"<text x=\"{x}\" y=\"{y}\" {attr}>{WebUtility.HtmlEncode(text)}</text>";
        var sb = new StringBuilder("<svg xmlns=\"http://www.w3.org/2000/svg\" viewBox=\"0 0 320 400\" width=\"800\" height=\"1000\"><rect width=\"320\" height=\"400\" fill=\"#6F5640\"/><g transform=\"rotate(-2.2 160 200)\"><rect x=\"33\" y=\"27\" width=\"262\" height=\"352\" opacity=\".28\"/><rect x=\"28\" y=\"20\" width=\"262\" height=\"352\" fill=\"#FBF8EF\"/>");
        sb.Append($"<g {Font} fill=\"#23304A\">").Append(T(44, 44, distributor, "font-size=\"11\" font-weight=\"700\"")).Append(T(274, 44, "Số " + no, "font-size=\"10\" fill=\"#B3261E\" font-weight=\"700\" text-anchor=\"end\""))
            .Append(T(159, 88, "PHIẾU XUẤT KHO", "font-size=\"16\" font-weight=\"700\" text-anchor=\"middle\"")).Append(T(159, 104, $"Ngày {day:dd/MM/yyyy}", "font-size=\"9.5\" text-anchor=\"middle\""))
            .Append(T(44, 128, "Người nhận: " + rep, "font-size=\"10\"")).Append(T(52, 158, "Tên hàng", "font-size=\"9.5\" font-weight=\"600\"")).Append(T(266, 158, "Số bao", "font-size=\"9.5\" font-weight=\"600\" text-anchor=\"end\""))
            .Append(T(90, 298, "Người nhận", "font-size=\"9.5\" text-anchor=\"middle\"")).Append(T(226, 298, "Thủ kho", "font-size=\"9.5\" text-anchor=\"middle\"")).Append("</g>");
        sb.Append("<path d=\"M44 142H274V270H44zM44 166H274M44 192H274M44 218H274M44 244H274M206 142V270\" stroke=\"#5E6B85\" stroke-width=\".8\" fill=\"none\"/><g font-family=\"Segoe Script,cursive\" fill=\"#22409A\" font-size=\"14\">");
        foreach (var ((product, qty), i) in lines.Take(4).Select((l, i) => (l, i))) sb.Append(T(52, 184 + i * 26, product, "")).Append(T(264, 184 + i * 26, qty.ToString(), "text-anchor=\"end\""));
        return sb.Append("</g><path d=\"M64 330q10-24 18-4t16-2 18-4M198 334q8-28 20-8t14 0 20-12\" stroke=\"#22409A\" stroke-width=\"1.8\" fill=\"none\"/><circle cx=\"236\" cy=\"326\" r=\"27\" fill=\"none\" stroke=\"#C4342C\" stroke-width=\"2.2\" opacity=\".7\"/></g></svg>").ToString();
    }

    public const string Signature = "<svg xmlns=\"http://www.w3.org/2000/svg\" viewBox=\"0 0 300 120\" width=\"600\" height=\"240\"><path d=\"M40 80q24-70 44-10t38-6 40-14 34 20 50-34\" stroke=\"#22409A\" stroke-width=\"4\" fill=\"none\" stroke-linecap=\"round\"/></svg>";
}
