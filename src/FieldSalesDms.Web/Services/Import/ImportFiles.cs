using FieldSalesDms.Web.Domain;
using ClosedXML.Excel;

namespace FieldSalesDms.Web.Services.Import;

/// <summary>File mẫu để điền và file các dòng chưa nhập được.</summary>
public static class ImportFiles
{
    public static byte[] Template(IRowImporter importer, IEnumerable<Product> products)
    {
        using var book = ExcelStyle.NewBook();
        var sheet = book.AddWorksheet("Dữ liệu");
        var headers = importer.Fields.Select(f => f.Label).Concat(importer.HasProductColumns ? products.Select(p => p.ShortName) : []).ToList();
        for (var c = 0; c < headers.Count; c++)
        {
            sheet.Cell(1, c + 1).Value = headers[c];
            sheet.Column(c + 1).Style.NumberFormat.Format = c < importer.Fields.Count ? "@" : "#,##0"; // cột chữ giữ số 0 đầu của điện thoại
        }
        ExcelStyle.Table(sheet, 1, headers.Count);

        var guide = book.AddWorksheet("Hướng dẫn");
        guide.Cell(1, 1).Value = "Điền vào trang Dữ liệu, mỗi dòng một mục. Đổi chỗ các cột cũng được, giữ nguyên tên cột.";
        string[][] lines =
        [
            ["Cột", "Cách điền", "Ví dụ"],
            .. importer.Fields.Select(f => new[] { f.Label, f.Hint, f.Example }),
            .. importer.HasProductColumns ? new[] { new[] { "Tên sản phẩm", "Mỗi sản phẩm một cột, điền số bao. Thêm, bớt cột được.", "120" } } : [],
        ];
        for (var r = 0; r < lines.Length; r++)
            for (var c = 0; c < 3; c++) guide.Cell(r + 3, c + 1).SetValue(lines[r][c]);
        ExcelStyle.Table(guide, 3, 3, freeze: false);
        return ExcelStyle.Bytes(book);
    }

    /// <summary>Các dòng chưa nhập, chữ đỏ, thêm cột Lý do. Sửa xong tải lên lại được.</summary>
    public static byte[] Errors(IRowImporter importer, ImportBatch batch)
    {
        using var book = ExcelStyle.NewBook();
        var sheet = book.AddWorksheet("Chưa nhập được");
        var columns = importer.Fields.Select(f => (f.Key, f.Label)).Concat(batch.Columns.Select(c => (Key: c.Header, Label: c.Header))).ToList();
        for (var c = 0; c < columns.Count; c++) sheet.Cell(1, c + 1).Value = columns[c].Label;
        sheet.Cell(1, columns.Count + 1).Value = "Lý do";
        var row = 1;
        foreach (var r in batch.Rows.Where(r => !r.Writable))
        {
            row++;
            for (var c = 0; c < columns.Count; c++) sheet.Cell(row, c + 1).SetValue(r.Raw.GetValueOrDefault(columns[c].Key, ""));
            sheet.Cell(row, columns.Count + 1).Value = r.Action == ImportRowAction.Skip ? "Đã chọn bỏ qua" : string.Join("; ", r.Messages);
            sheet.Range(row, 1, row, columns.Count + 1).Style.Font.FontColor = XLColor.FromHtml("#B91C1C");
        }
        ExcelStyle.Table(sheet, 1, columns.Count + 1);
        return ExcelStyle.Bytes(book);
    }
}
