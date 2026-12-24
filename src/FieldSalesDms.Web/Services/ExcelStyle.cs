using ClosedXML.Excel;

namespace FieldSalesDms.Web.Services;

/// <summary>Định dạng chung của mọi file Excel phần mềm tạo ra (excel-templates.md §1).</summary>
public static class ExcelStyle
{
    public const string ContentType = "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet";

    public static XLWorkbook NewBook()
    {
        var book = new XLWorkbook();
        (book.Style.Font.FontName, book.Style.Font.FontSize) = ("Times New Roman", 12);
        return book;
    }

    /// <summary>Kẻ khung, tô tiêu đề, giãn cột, lặp dòng tiêu đề khi in.</summary>
    public static void Table(IXLWorksheet sheet, int headerRow, int columns, bool freeze = true)
    {
        var head = sheet.Range(headerRow, 1, headerRow, columns);
        (head.Style.Font.Bold, head.Style.Fill.BackgroundColor) = (true, XLColor.FromHtml("#F2F2F2"));
        var all = sheet.Range(headerRow, 1, sheet.LastRowUsed()!.RowNumber(), columns);
        (all.Style.Border.InsideBorder, all.Style.Border.OutsideBorder) = (XLBorderStyleValues.Thin, XLBorderStyleValues.Thin);
        sheet.Columns(1, columns).AdjustToContents(headerRow, headerRow + 200, 10, 45);
        if (freeze) sheet.SheetView.FreezeRows(headerRow);
        sheet.PageSetup.PaperSize = XLPaperSize.A4Paper;
        sheet.PageSetup.PageOrientation = XLPageOrientation.Landscape;
        sheet.PageSetup.FitToPages(1, 0);
        sheet.PageSetup.SetRowsToRepeatAtTop(headerRow, headerRow);
    }

    public static byte[] Bytes(XLWorkbook book)
    {
        using var ms = new MemoryStream();
        book.SaveAs(ms);
        return ms.ToArray();
    }
}
