using System.Text;

namespace FieldSalesDms.Web.Services.Import;

/// <summary>Đọc CSV UTF-8 tối giản: dấu phẩy, ô trong ngoặc kép, "" là một dấu ngoặc kép. Không hỗ trợ xuống dòng trong ô.</summary>
public static class Csv
{
    /// <summary>Các dòng có dữ liệu kèm số dòng trong file, bỏ dòng tiêu đề và dòng trống.</summary>
    public static async Task<List<(int Line, string[] Cells)>> ReadAsync(string path)
    {
        var lines = await File.ReadAllLinesAsync(path, Encoding.UTF8);
        return lines.Select((text, i) => (Line: i + 1, text)).Skip(1)
            .Where(x => !string.IsNullOrWhiteSpace(x.text))
            .Select(x => (x.Line, Split(x.text))).ToList();
    }

    public static string[] Split(string line)
    {
        var cells = new List<string>();
        var cell = new StringBuilder();
        var quoted = false;
        for (var i = 0; i < line.Length; i++)
        {
            var c = line[i];
            if (quoted)
            {
                if (c != '"') cell.Append(c);
                else if (i + 1 < line.Length && line[i + 1] == '"') { cell.Append('"'); i++; }
                else quoted = false;
            }
            else if (c == '"') quoted = true;
            else if (c == ',') { cells.Add(cell.ToString().Trim()); cell.Clear(); }
            else cell.Append(c);
        }
        cells.Add(cell.ToString().Trim());
        return [.. cells];
    }
}
