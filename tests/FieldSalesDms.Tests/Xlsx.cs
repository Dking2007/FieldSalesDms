using ClosedXML.Excel;

namespace FieldSalesDms.Tests;

/// <summary>File Excel dựng trong bộ nhớ. Mỗi mảng là một dòng, null là ô trống.</summary>
public static class Xlsx
{
    public static MemoryStream Of(params object?[][] rows) => Of(_ => { }, rows);

    public static MemoryStream Of(Action<IXLWorksheet> more, params object?[][] rows)
    {
        using var book = new XLWorkbook();
        var sheet = book.AddWorksheet("Trang 1");
        for (var r = 0; r < rows.Length; r++)
            for (var c = 0; c < rows[r].Length; c++)
                if (rows[r][c] is { } v) sheet.Cell(r + 1, c + 1).Value = XLCellValue.FromObject(v);
        more(sheet);
        var ms = new MemoryStream();
        book.SaveAs(ms);
        ms.Position = 0;
        return ms;
    }
}
