using FieldSalesDms.Web.Domain;

namespace FieldSalesDms.Web.Services.Import;

/// <summary>Nhận ra cột sản phẩm theo tên, tên ngắn, tên gọi khác. Chỉ gần giống thì gợi ý và phải hỏi lại (excel-templates.md §5).</summary>
public sealed class ProductMatcher(IReadOnlyList<Product> products)
{
    private readonly List<(string Key, int Id)> _names = products
        .SelectMany(p => p.Aliases.Append(p.Name).Append(p.ShortName).Select(n => (Key: ExcelSheetReader.Key(n), p.Id))).Where(x => x.Key != "").Distinct().ToList();

    public ImportColumn Match(string header)
    {
        var key = ExcelSheetReader.Key(header);
        var exact = _names.Where(n => n.Key == key).Select(n => n.Id).Distinct().ToList();
        if (exact.Count == 1) return new() { Header = header, ProductId = exact[0], Confirmed = true };

        // "Sản phẩm E" là phần đầu của cả "Sản phẩm E" và "Sản phẩm F": không đoán
        if (exact.Count > 1 || _names.Where(n => n.Key.StartsWith(key)).Select(n => n.Id).Distinct().Count() > 1) return new() { Header = header };

        var near = _names.Select(n => (n.Id, Distance: Distance(n.Key, key), SameEnds: key.Length >= 7 && n.Key.Length >= 7 && n.Key[..3] == key[..3] && n.Key[^4..] == key[^4..]))
            .Where(x => x.Distance <= 2 || x.SameEnds).OrderBy(x => x.Distance).ToList();
        var best = near.Where(x => x.Distance == near[0].Distance).Select(x => x.Id).Distinct().ToList();
        return new() { Header = header, ProductId = best.Count == 1 ? best[0] : null };
    }

    /// <summary>Số chữ phải thêm, bớt, đổi để a thành b (Levenshtein).</summary>
    private static int Distance(string a, string b)
    {
        var row = Enumerable.Range(0, b.Length + 1).ToArray();
        for (var i = 1; i <= a.Length; i++)
        {
            var diagonal = row[0];
            row[0] = i;
            for (var j = 1; j <= b.Length; j++)
            {
                var up = row[j];
                row[j] = Math.Min(Math.Min(up, row[j - 1]) + 1, diagonal + (a[i - 1] == b[j - 1] ? 0 : 1));
                diagonal = up;
            }
        }
        return row[^1];
    }
}
