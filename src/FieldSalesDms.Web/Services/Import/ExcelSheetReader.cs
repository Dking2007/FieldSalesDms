using System.Globalization;
using System.Text.RegularExpressions;
using FieldSalesDms.Web.Domain;
using ClosedXML.Excel;

namespace FieldSalesDms.Web.Services.Import;

/// <summary>Một cột quen thuộc. Label vừa là tiêu đề ở file mẫu vừa là chữ hiện trên bảng xem trước; Aliases là cách gọi khác.</summary>
public record ImportField(string Key, string Label, string Hint, string Example = "", params string[] Aliases);

public record SheetTable(IReadOnlyList<string> OtherHeaders, List<ImportRow> Rows);

/// <summary>File không đọc hoặc không ghi được; Message là câu cho người dùng.</summary>
public class ImportFileException(string message) : Exception(message);

/// <summary>
/// Đọc trang đầu của file Excel theo tên cột, không theo vị trí (excel-templates.md §5): tiêu đề nằm trong 20 dòng đầu,
/// 1 đến 3 tầng, dừng ở "Tổng cộng" hoặc 3 dòng trống liền nhau.
/// </summary>
public static partial class ExcelSheetReader
{
    private const int HeaderScanRows = 20, MaxRows = 5000;
    private static readonly CultureInfo Vi = CultureInfo.GetCultureInfo("vi-VN");
    private static readonly HashSet<string> Ignored = ["stt", "tt", "cong", "tongcong", "thanhtien", "ghichu"];

    /// <summary>fields[0] là cột mốc để nhận ra dòng tiêu đề.</summary>
    public static SheetTable Read(Stream xlsx, IReadOnlyList<ImportField> fields)
    {
        XLWorkbook book;
        try { book = new XLWorkbook(xlsx); }
        catch (Exception e) when (e is not OutOfMemoryException) { throw new ImportFileException("Không mở được file. Hãy lưu lại dạng Excel (.xlsx) rồi thử lại."); }
        using (book)
        {
            var sheet = book.Worksheets.First();
            var (lastRow, lastCol) = (sheet.LastRowUsed()?.RowNumber() ?? 0, Math.Min(sheet.LastColumnUsed()?.ColumnNumber() ?? 0, 200));

            string? FieldOf(string header)
            {
                var key = Key(header);
                return key == "" ? null : fields.FirstOrDefault(f => f.Aliases.Append(f.Label).Select(Key).Any(a => a == key || (a.Length >= 8 && key.StartsWith(a))))?.Key;
            }

            var anchor = (from r in Enumerable.Range(1, Math.Min(lastRow, HeaderScanRows))
                          from c in Enumerable.Range(1, lastCol)
                          where FieldOf(Text(sheet.Cell(r, c))) == fields[0].Key
                          select sheet.Cell(r, c)).FirstOrDefault()
                ?? throw new ImportFileException($"Không thấy cột \"{fields[0].Label}\" trong {HeaderScanRows} dòng đầu. Tải file mẫu để xem tên cột.");
            var first = anchor.Address.RowNumber;
            var last = Math.Min(anchor.MergedRange()?.LastRow().RowNumber() ?? first, first + 2);

            var (known, other) = (new Dictionary<int, string>(), new Dictionary<int, string>());
            for (var c = 1; c <= lastCol; c++)
            {
                // Tầng dưới cùng nói rõ nhất: "Địa chỉ" ở trên, "Phường/Xã" ở dưới
                var levels = Enumerable.Range(first, last - first + 1).Reverse().Select(r => Text(Top(sheet.Cell(r, c)))).Where(t => t != "").ToList();
                if (levels.Select(FieldOf).FirstOrDefault(f => f is not null) is { } field)
                {
                    if (!known.ContainsValue(field)) known[c] = field;
                }
                else if (levels.Count > 0 && !Ignored.Contains(Key(levels[0])) && !other.ContainsValue(levels[0])) other[c] = levels[0];
            }

            var rows = new List<ImportRow>();
            var blanks = 0;
            for (var r = last + 1; r <= lastRow && blanks < 3; r++)
            {
                if (Enumerable.Range(1, 3).Any(c => Key(Text(sheet.Cell(r, c))).StartsWith("tongcong"))) break;
                var raw = known.Concat(other).Select(x => (x.Value, Text: Text(sheet.Cell(r, x.Key)))).Where(x => x.Text != "").ToDictionary(x => x.Value, x => x.Text);
                if (raw.Count == 0) { blanks++; continue; }
                blanks = 0;
                if (rows.Count == MaxRows) throw new ImportFileException($"File quá {MaxRows:N0} dòng. Hãy chia nhỏ rồi nạp từng phần.");
                // Ô kiểu số làm mất số 0 đầu của số điện thoại
                foreach (var (c, f) in known)
                    if (f == "Phone" && raw.TryGetValue(f, out var phone) && sheet.Cell(r, c).DataType == XLDataType.Number && phone[0] != '0' && !(phone.Length == 11 && phone.StartsWith("84")))
                        raw[f] = "0" + phone;
                rows.Add(new ImportRow { No = r, Raw = raw });
            }
            if (rows.Count == 0) throw new ImportFileException("File chưa có dòng dữ liệu nào dưới tiêu đề.");
            return new([.. other.Values], rows);
        }
    }

    /// <summary>Chữ để so tên cột, tên sản phẩm: bỏ dấu, bỏ khoảng trắng và dấu câu.</summary>
    public static string Key(string? text) => new(TextSearch.Fold(text).Where(char.IsLetterOrDigit).ToArray());

    /// <summary>Số bao, giá tiền: nhận "1.200", "1200", "25.000 đ". Trống là null, không phải số nguyên không âm thì -1.</summary>
    public static int? Whole(string text)
    {
        var t = text.Trim().TrimEnd('đ', 'Đ', ' ');
        if (t == "") return null;
        return WholeNumber().IsMatch(t) && int.TryParse(t.Replace(".", ""), out var n) ? n : -1;
    }

    /// <summary>Ngày gõ kiểu Việt Nam hoặc ô kiểu ngày.</summary>
    public static DateOnly? Date(string text) =>
        DateOnly.TryParseExact(text.Trim(), ["yyyy-MM-dd", "d/M/yyyy", "d-M-yyyy", "d.M.yyyy"], CultureInfo.InvariantCulture, DateTimeStyles.None, out var d) ? d : null;

    [GeneratedRegex(@"^(\d+|\d{1,3}(\.\d{3})+)$")]
    private static partial Regex WholeNumber();

    private static IXLCell Top(IXLCell cell) => cell.MergedRange()?.FirstCell() ?? cell;

    private static string Text(IXLCell cell)
    {
        var v = cell.HasFormula ? cell.CachedValue : cell.Value;
        return v.Type switch
        {
            XLDataType.Number => v.GetNumber().ToString("0.######", Vi),
            XLDataType.DateTime => v.GetDateTime().ToString("yyyy-MM-dd"),
            XLDataType.Text => v.GetText().Trim(),
            _ => "",
        };
    }
}
