using FieldSalesDms.Web.Domain;
using Microsoft.EntityFrameworkCore;

namespace FieldSalesDms.Web.Services;

/// <summary>Các file Excel xuất ra, luôn theo phạm vi của người xuất (BR-53).</summary>
public partial class ExcelExportService(OutletService outlets, CustomFieldService fields)
{
    /// <summary>Danh sách điểm bán theo bộ lọc đang chọn. Tên cột khớp file nạp, nên sửa xong nạp lại được.</summary>
    public async Task<byte[]> OutletsAsync(UserScope s, OutletFilter f)
    {
        var defs = await fields.ActiveAsync(CustomFieldEntity.Outlet);
        var q = outlets.Filter(s, f);
        var extra = await q.Select(o => new { o.Id, o.Address, o.Latitude, o.Longitude, o.CustomFields }).ToDictionaryAsync(o => o.Id);

        using var book = ExcelStyle.NewBook();
        var sheet = book.AddWorksheet("Điểm bán");
        string[] headers = ["Mã", "Tên khách hàng", "Chủ", "Điện thoại", "Địa chỉ", "Phường/Xã", "Tỉnh/TP", "Khu vực", "Loại", "Chuyên viên", "Vĩ độ", "Kinh độ", .. defs.Select(d => d.Label)];
        for (var c = 0; c < headers.Length; c++) sheet.Cell(1, c + 1).Value = headers[c];
        var row = 1;
        foreach (var o in await outlets.Rows(q).ToListAsync())
        {
            if (!extra.TryGetValue(o.Id, out var x)) continue; // vừa được thêm giữa hai câu truy vấn
            row++;
            var answers = CustomFieldService.Parse(x.CustomFields);
            string?[] cells =
            [
                o.Code, o.Name, o.OwnerName, o.Phone is null ? null : PhoneNumber.Format(o.Phone), x.Address, o.Commune, o.Province, o.Area, Labels.Of(o.Type), o.Rep,
                GeoPoint.Text(x.Latitude), GeoPoint.Text(x.Longitude),
                .. defs.Select(d => answers.GetValueOrDefault(d.Key) is { } v && d.FieldType == CustomFieldType.Bool ? (v == "true" ? "Có" : "Không") : answers.GetValueOrDefault(d.Key)),
            ];
            for (var c = 0; c < cells.Length; c++)
                if (!string.IsNullOrEmpty(cells[c])) sheet.Cell(row, c + 1).SetValue(cells[c]); // ô chữ: giữ số 0 đầu, chữ bắt đầu bằng "=" không thành công thức
        }
        ExcelStyle.Table(sheet, 1, headers.Length);
        return ExcelStyle.Bytes(book);
    }

    /// <summary>
    /// Một bảng đơn giản: dòng 1 là tiêu đề, mỗi phần tử rows là một dòng. Số giữ kiểu số; chữ bắt đầu bằng = + - @ thêm dấu ' phía trước
    /// để Excel không chạy như công thức (operations-security 3.7).
    /// </summary>
    public static byte[] Table(string sheetName, IReadOnlyList<string> headers, IEnumerable<object?[]> rows)
    {
        using var book = ExcelStyle.NewBook();
        var sheet = book.AddWorksheet(sheetName);
        for (var c = 0; c < headers.Count; c++) sheet.Cell(1, c + 1).Value = headers[c];
        var row = 1;
        foreach (var cells in rows)
        {
            row++;
            for (var c = 0; c < cells.Length; c++)
            {
                var cell = sheet.Cell(row, c + 1);
                switch (cells[c])
                {
                    case null: break;
                    case string t when t.Length > 0 && t[0] is '=' or '+' or '-' or '@': cell.SetValue("'" + t); break;
                    case string t: cell.SetValue(t); break;
                    case int n: cell.SetValue(n); break;
                    case long n: cell.SetValue(n); break;
                    case decimal n: cell.SetValue(n); break;
                    case double n: cell.SetValue(n); break;
                    default: cell.SetValue(cells[c]!.ToString()); break;
                }
            }
        }
        ExcelStyle.Table(sheet, 1, headers.Count);
        return ExcelStyle.Bytes(book);
    }

    public const string CompanyName = "Công ty ABC";

    /// <summary>
    /// Báo cáo tùy chọn (BR-192): dòng tên công ty, tên báo cáo, khoảng ngày, rồi bảng và dòng Cộng. Ô không áp dụng ghi "—".
    /// Chữ bắt đầu bằng = + - @ thêm dấu ' (operations-security 3.7).
    /// </summary>
    public static byte[] CustomReport(CustomReportResult r, string companyName = CompanyName)
    {
        using var book = ExcelStyle.NewBook();
        var sheet = book.AddWorksheet("Báo cáo tùy chọn");
        sheet.Cell(1, 1).SetValue(companyName);
        sheet.Cell(2, 1).SetValue("Báo cáo tùy chọn, xem theo " + CustomReportService.GroupLabel(r.Request.GroupBy).ToLowerInvariant());
        sheet.Cell(2, 1).Style.Font.Bold = true;
        sheet.Cell(3, 1).SetValue($"Từ ngày {r.Request.From:dd/MM/yyyy} đến ngày {r.Request.To:dd/MM/yyyy}");
        if (r.ExcludedPartialReports > 0) sheet.Cell(4, 1).SetValue($"Có {r.ExcludedPartialReports} báo cáo bán ra chỉ nằm một phần trong khoảng ngày, chưa tính.");
        const int head = 6;
        sheet.Cell(head, 1).SetValue(CustomReportService.GroupLabel(r.Request.GroupBy));
        for (var c = 0; c < r.Columns.Count; c++) sheet.Cell(head, c + 2).SetValue(CustomReportService.ColumnLabel(r.Columns[c]));
        var row = head;
        foreach (var line in r.Rows.Append(r.Total))
        {
            row++;
            Text(sheet.Cell(row, 1), line.Label);
            for (var c = 0; c < r.Columns.Count; c++)
            {
                var cell = sheet.Cell(row, c + 2);
                if (line.Values[r.Columns[c]] is { } v) cell.SetValue(v);
                else cell.SetValue("—");
            }
        }
        sheet.Row(row).Style.Font.Bold = true;
        ExcelStyle.Table(sheet, head, r.Columns.Count + 1);
        return ExcelStyle.Bytes(book);
    }

    /// <summary>
    /// Bảng báo cáo theo mẫu chung (excel-templates.md §1): dòng tên công ty, tên báo cáo, kỳ, rồi bảng; dòng "Cộng" là công thức SUM ở cột có cộng.
    /// Phông Times New Roman, số dạng #,##0, đóng băng và lặp dòng tiêu đề khi in, khổ A4. Chữ bắt đầu bằng = + - @ thêm dấu '.
    /// </summary>
    public static byte[] Build(ReportTable table, string title, string periodLabel, string companyName = CompanyName)
    {
        using var book = ExcelStyle.NewBook();
        var sheet = book.AddWorksheet(SheetName(title));
        sheet.Cell(1, 1).SetValue(companyName);
        sheet.Cell(2, 1).SetValue(title);
        sheet.Cell(2, 1).Style.Font.Bold = true;
        sheet.Cell(3, 1).SetValue(periodLabel);
        const int head = 5;
        var cols = table.Columns;
        for (var c = 0; c < cols.Count; c++) sheet.Cell(head, c + 1).SetValue(cols[c].Header);
        var row = head;
        foreach (var cells in table.Rows)
        {
            row++;
            for (var c = 0; c < cols.Count && c < cells.Length; c++) Put(sheet.Cell(row, c + 1), cells[c]);
        }
        if (cols.Any(c => c.Sum))
        {
            row++;
            sheet.Cell(row, 1).SetValue("Cộng");
            for (var c = 0; c < cols.Count; c++)
                if (cols[c].Sum)
                {
                    var letter = ClosedXML.Excel.XLHelper.GetColumnLetterFromNumber(c + 1);
                    sheet.Cell(row, c + 1).FormulaA1 = row > head + 1 ? $"SUM({letter}{head + 1}:{letter}{row - 1})" : "SUM(0)";
                }
            sheet.Row(row).Style.Font.Bold = true;
        }
        for (var c = 0; c < cols.Count; c++)
        {
            var format = cols[c].Kind switch { ColumnKind.Integer or ColumnKind.Money => "#,##0", ColumnKind.Decimal => "#,##0.00", ColumnKind.Percent => "0.0", _ => null };
            if (format is not null) sheet.Column(c + 1).Style.NumberFormat.Format = format;
        }
        if (cols.Count > 0) ExcelStyle.Table(sheet, head, cols.Count);
        return ExcelStyle.Bytes(book);
    }

    /// <summary>
    /// Đối chiếu tháng một chuyên viên (BR-73, A22): mỗi dòng một sản phẩm, dòng Cộng là công thức SUM; doanh thu, số phiếu, giải trình ở đầu trang.
    /// Tên chuyên viên, sản phẩm, giải trình qua Text (chữ bắt đầu bằng = + - @ thêm dấu ').
    /// </summary>
    public static byte[] Settlement(MonthlySettlement st, string repName, string branchName, string companyName = CompanyName)
    {
        using var book = ExcelStyle.NewBook();
        var sheet = book.AddWorksheet("Đối chiếu tháng");
        sheet.Cell(1, 1).SetValue(companyName);
        sheet.Cell(2, 1).SetValue($"Đối chiếu tháng {st.Month:00}/{st.Year}");
        sheet.Cell(2, 1).Style.Font.Bold = true;
        Text(sheet.Cell(3, 1), $"Chuyên viên: {repName}" + (branchName.Length > 0 ? $" · {branchName}" : ""));
        sheet.Cell(4, 1).SetValue($"Doanh thu {st.TotalRevenue:#,##0} đ · {st.VisitCount} phiếu đơn · {st.ReceiptCount} phiếu nhận" + (st.IsProvisionalOpening ? " · tồn đầu kỳ tạm" : ""));
        if (!string.IsNullOrWhiteSpace(st.Explanation)) Text(sheet.Cell(5, 1), "Giải trình: " + st.Explanation);
        const int head = 7;
        string[] headers = ["Sản phẩm", "Tồn đầu kỳ", "Nhận", "Bán", "Điều chỉnh", "Tồn sổ sách", "Tồn kiểm kê", "Chênh lệch", "Đã điều chỉnh"];
        for (var c = 0; c < headers.Length; c++) sheet.Cell(head, c + 1).SetValue(headers[c]);
        var row = head;
        foreach (var l in st.Lines.OrderBy(l => l.Product?.SortOrder ?? 0).ThenBy(l => l.Product?.Name))
        {
            row++;
            Text(sheet.Cell(row, 1), l.Product?.Name ?? l.ProductId.ToString(System.Globalization.CultureInfo.InvariantCulture));
            int[] v = [l.Opening, l.Received, l.Sold, l.Adjusted, l.BookClosing, l.Counted, l.Difference, l.Corrected];
            for (var c = 0; c < v.Length; c++) sheet.Cell(row, c + 2).SetValue(v[c]);
        }
        row++;
        sheet.Cell(row, 1).SetValue("Cộng");
        for (var c = 2; c <= headers.Length; c++)
        {
            var letter = ClosedXML.Excel.XLHelper.GetColumnLetterFromNumber(c);
            sheet.Cell(row, c).FormulaA1 = row > head + 1 ? $"SUM({letter}{head + 1}:{letter}{row - 1})" : "SUM(0)";
        }
        sheet.Row(row).Style.Font.Bold = true;
        sheet.Columns(2, headers.Length).Style.NumberFormat.Format = "#,##0";
        ExcelStyle.Table(sheet, head, headers.Length);
        return ExcelStyle.Bytes(book);
    }

    /// <summary>Tên trang tính tối đa 31 ký tự, không có ký tự cấm.</summary>
    private static string SheetName(string title)
    {
        var clean = new string(title.Where(ch => ch is not ('\\' or '/' or '?' or '*' or '[' or ']' or ':')).ToArray()).Trim();
        return clean.Length == 0 ? "Báo cáo" : clean.Length > 31 ? clean[..31] : clean;
    }

    private static void Put(ClosedXML.Excel.IXLCell cell, object? value)
    {
        switch (value)
        {
            case null: break;
            case string t: Text(cell, t); break;
            case int n: cell.SetValue(n); break;
            case long n: cell.SetValue(n); break;
            case decimal n: cell.SetValue(n); break;
            case double n: cell.SetValue(n); break;
            case DateOnly d: cell.SetValue(d.ToDateTime(TimeOnly.MinValue)); cell.Style.DateFormat.Format = "dd/MM/yyyy"; break;
            default: Text(cell, value.ToString() ?? ""); break;
        }
    }

    private static void Text(ClosedXML.Excel.IXLCell cell, string t) => cell.SetValue(t.Length > 0 && t[0] is '=' or '+' or '-' or '@' ? "'" + t : t);
}
