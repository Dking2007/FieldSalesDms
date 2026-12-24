using System.Globalization;
using ClosedXML.Excel;

namespace FieldSalesDms.Web.Services;

/// <summary>
/// Hai mẫu giấy (excel-templates.md §1–3): Báo cáo bán hàng tháng (A4 dọc) và Danh sách khách hàng tháng (A4 ngang).
/// Cột Cộng, Thành tiền, dòng Tổng cộng là công thức; một sản phẩm có hai giá trong ngày thì Thành tiền ngày đó ghi số.
/// Chữ người dùng nhập đi qua ExcelSafe.
/// </summary>
public partial class ExcelExportService
{
    private static readonly XLColor HeadFill = XLColor.FromHtml("#F2F2F2");

    private static string Fill(string text, string company) => text.Replace("{CompanyName}", company, StringComparison.Ordinal);

    private static void PaperPage(IXLWorksheet sheet, bool landscape, int repeatFrom, int repeatTo)
    {
        var p = sheet.PageSetup;
        p.PaperSize = XLPaperSize.A4Paper;
        p.PageOrientation = landscape ? XLPageOrientation.Landscape : XLPageOrientation.Portrait;
        (p.Margins.Left, p.Margins.Right, p.Margins.Top, p.Margins.Bottom) = (30 / 25.4, 15 / 25.4, 20 / 25.4, 20 / 25.4);
        p.FitToPages(1, 0);
        p.SetRowsToRepeatAtTop(repeatFrom, repeatTo);
        p.Footer.Center.AddText("Trang ").SetBold(false);
        p.Footer.Center.AddText(XLHFPredefinedText.PageNumber);
        p.Footer.Center.AddText("/");
        p.Footer.Center.AddText(XLHFPredefinedText.NumberOfPages);
        p.ShowGridlines = false;
        sheet.ShowGridLines = false;
    }

    private static void HeaderBlock(IXLWorksheet sheet, ReportTemplateDefinition t, string company, int lastCol, int mid)
    {
        for (var i = 0; i < 2; i++)
        {
            var row = i + 1;
            if (t.LeftHeader.Count > i)
            {
                var r = sheet.Range(row, 1, row, mid - 1).Merge();
                r.FirstCell().SetValue(ExcelSafe.Text(Fill(t.LeftHeader[i], company)));
                (r.Style.Font.Bold, r.Style.Alignment.Horizontal) = (true, XLAlignmentHorizontalValues.Center);
                if (i == 1) r.Style.Font.Underline = XLFontUnderlineValues.Single;
            }
            if (t.RightHeader.Count > i)
            {
                var r = sheet.Range(row, mid, row, lastCol).Merge();
                r.FirstCell().SetValue(ExcelSafe.Text(t.RightHeader[i]));
                (r.Style.Font.Bold, r.Style.Alignment.Horizontal) = (true, XLAlignmentHorizontalValues.Center);
                if (i == 1) r.Style.Font.Underline = XLFontUnderlineValues.Single;
            }
        }
    }

    private static void Box(IXLRange range, int headFrom, int headTo, int totalRow)
    {
        (range.Style.Border.InsideBorder, range.Style.Border.OutsideBorder) = (XLBorderStyleValues.Thin, XLBorderStyleValues.Thin);
        var ws = range.Worksheet;
        var head = ws.Range(headFrom, range.FirstColumn().ColumnNumber(), headTo, range.LastColumn().ColumnNumber());
        (head.Style.Font.Bold, head.Style.Font.FontSize, head.Style.Fill.BackgroundColor) = (true, 11, HeadFill);
        (head.Style.Alignment.Horizontal, head.Style.Alignment.Vertical, head.Style.Alignment.WrapText) = (XLAlignmentHorizontalValues.Center, XLAlignmentVerticalValues.Center, true);
        var total = ws.Range(totalRow, range.FirstColumn().ColumnNumber(), totalRow, range.LastColumn().ColumnNumber());
        (total.Style.Font.Bold, total.Style.Fill.BackgroundColor) = (true, HeadFill);
    }

    private static string Col(int c) => XLHelper.GetColumnLetterFromNumber(c);

    /// <summary>Báo cáo bán hàng tháng (BR-150, 154, 155) theo mẫu. Tên file: BaoCaoBanHang_{MaNV}_{yyyy-MM}.xlsx.</summary>
    public static byte[] MonthlySales(PaperSalesReport r, ReportTemplateDefinition t)
    {
        using var book = ExcelStyle.NewBook();
        var sheet = book.AddWorksheet("Báo cáo bán hàng");
        var n = r.Columns.Count;
        int colSpread = 3, colVisits = t.ShowVisitCount ? 4 : 0, firstProd = t.ShowVisitCount ? 5 : 4, colTotal = firstProd + n, colAmount = t.ShowAmount ? colTotal + 1 : 0;
        var lastCol = Math.Max(t.ShowAmount ? colAmount : colTotal, 6);
        var mid = Math.Max(3, lastCol / 2 + 1);
        var (from, to) = (new DateOnly(r.Year, r.Month, 1), new DateOnly(r.Year, r.Month, 1).AddMonths(1).AddDays(-1));

        HeaderBlock(sheet, t, r.CompanyName, lastCol, mid);
        sheet.Range(3, 1, 3, mid - 1).Merge().FirstCell().SetValue(ExcelSafe.Text("Tên nhân viên: " + r.Rep.Name));
        sheet.Range(4, 1, 4, mid - 1).Merge().FirstCell().SetValue(ExcelSafe.Text("Khu vực: " + r.Rep.AreaText));
        var title = sheet.Range(3, mid, 3, lastCol).Merge();
        title.FirstCell().SetValue(ExcelSafe.Text(t.Title));
        (title.Style.Font.Bold, title.Style.Font.FontSize, title.Style.Alignment.Horizontal) = (true, 14, XLAlignmentHorizontalValues.Center);
        var range = sheet.Range(4, mid, 4, lastCol).Merge();
        range.FirstCell().SetValue($"(Từ ngày {from:dd/MM/yyyy} đến ngày {to:dd/MM/yyyy})");
        (range.Style.Font.Italic, range.Style.Alignment.Horizontal) = (true, XLAlignmentHorizontalValues.Center);
        sheet.Cell(6, 1).SetValue("1. Công tác bán hàng hằng ngày");
        sheet.Cell(6, 1).Style.Font.Bold = true;

        const int h1 = 7, h2 = 8, first = 9;
        void Head2(int c, string text) { sheet.Range(h1, c, h2, c).Merge().FirstCell().SetValue(text); }
        Head2(1, "Ngày tháng");
        Head2(2, "Khu vực bán hàng");
        Head2(colSpread, "Điểm rải");
        if (colVisits > 0) Head2(colVisits, "Lượt ghé");
        sheet.Range(h1, firstProd, h1, colTotal).Merge().FirstCell().SetValue("SẢN LƯỢNG (BAO)");
        for (var i = 0; i < n; i++) sheet.Cell(h2, firstProd + i).SetValue(ExcelSafe.Text(t.ProductHeaderPrefix + r.Columns[i].Header));
        sheet.Cell(h2, colTotal).SetValue("Cộng");
        if (colAmount > 0) Head2(colAmount, "Thành tiền (đồng)");

        var row = first - 1;
        foreach (var d in r.Days)
        {
            row++;
            sheet.Cell(row, 1).SetValue(d.Date.ToDateTime(TimeOnly.MinValue));
            sheet.Cell(row, 1).Style.DateFormat.Format = "dd/MM/yyyy";
            sheet.Cell(row, 2).SetValue(ExcelSafe.Text(d.AreaText));
            sheet.Cell(row, colSpread).SetValue(d.OutletsWithOrders);
            if (colVisits > 0) sheet.Cell(row, colVisits).SetValue(d.Visits);
            var terms = new List<string>();
            for (var i = 0; i < n; i++)
            {
                var p = r.Columns[i].ProductId;
                if (d.QtyByProduct.GetValueOrDefault(p) is var q and not 0)
                {
                    sheet.Cell(row, firstProd + i).SetValue(q);
                    if (d.UnitPriceByProduct.TryGetValue(p, out var price)) terms.Add($"{Col(firstProd + i)}{row}*{price.ToString("0", CultureInfo.InvariantCulture)}");
                }
            }
            sheet.Cell(row, colTotal).FormulaA1 = n > 0 ? $"SUM({Col(firstProd)}{row}:{Col(colTotal - 1)}{row})" : "0";
            if (colAmount > 0)
            {
                if (d.MixedPrice || terms.Count == 0) sheet.Cell(row, colAmount).SetValue(d.Amount);
                else sheet.Cell(row, colAmount).FormulaA1 = string.Join("+", terms);
            }
        }
        var total = row + 1;
        sheet.Range(total, 1, total, 2).Merge().FirstCell().SetValue("Tổng cộng");
        foreach (var c in new[] { colSpread, colVisits }.Concat(Enumerable.Range(firstProd, n + 1)).Append(colAmount).Where(c => c > 0))
            sheet.Cell(total, c).FormulaA1 = row >= first ? $"SUM({Col(c)}{first}:{Col(c)}{row})" : "0";
        var dataLast = t.ShowAmount ? colAmount : colTotal;
        Box(sheet.Range(h1, 1, total, dataLast), h1, h2, total);
        sheet.Range(first, colSpread, total, dataLast).Style.NumberFormat.Format = "#,##0";

        row = total + 2;
        sheet.Cell(row, 1).SetValue("2. Tình hình thị trường:");
        sheet.Cell(row, 1).Style.Font.Bold = true;
        var market = r.Market.QuickNotes.Select(x => $"- {x.Text}: {x.Count} lần")
            .Concat(r.Market.NoSaleReasons.Select(x => $"- Không bán vì {x.Reason.ToLower(CultureInfo.CurrentCulture)}: {x.Count} lần"))
            .Concat(r.Market.RepLines.Select(l => "- " + l)).ToList();
        if (market.Count == 0) market.Add("(Không có ghi chú)");
        foreach (var line in market) sheet.Range(++row, 1, row, lastCol).Merge().FirstCell().SetValue(ExcelSafe.Text(line));

        row += 2;
        var date = sheet.Range(row, mid, row, lastCol).Merge();
        date.FirstCell().SetValue("Ngày … tháng … năm …");
        (date.Style.Font.Italic, date.Style.Alignment.Horizontal) = (true, XLAlignmentHorizontalValues.Center);
        if (t.Signatures.Count > 0)
        {
            row++;
            var k = t.Signatures.Count;
            for (var i = 0; i < k; i++)
            {
                var (c1, c2) = (1 + i * lastCol / k, Math.Max(1 + i * lastCol / k, (i + 1) * lastCol / k));
                var sig = sheet.Range(row, c1, row, c2).Merge();
                sig.FirstCell().SetValue(ExcelSafe.Text(t.Signatures[i]));
                (sig.Style.Font.Bold, sig.Style.Alignment.Horizontal, sig.Style.Alignment.WrapText) = (true, XLAlignmentHorizontalValues.Center, true);
                var hint = sheet.Range(row + 1, c1, row + 1, c2).Merge();
                hint.FirstCell().SetValue(t.Signatures[i].Contains("phân phối", StringComparison.OrdinalIgnoreCase) ? "(Ký, ghi rõ họ tên, đóng dấu)" : "(Ký, ghi rõ họ tên)");
                (hint.Style.Font.Italic, hint.Style.Alignment.Horizontal) = (true, XLAlignmentHorizontalValues.Center);
                if (i == k - 1)
                {
                    var name = sheet.Range(row + 6, c1, row + 6, c2).Merge();
                    name.FirstCell().SetValue(ExcelSafe.Text(r.Rep.Name));
                    (name.Style.Font.Bold, name.Style.Alignment.Horizontal) = (true, XLAlignmentHorizontalValues.Center);
                }
            }
        }

        sheet.Column(1).Width = 12;
        sheet.Column(2).Width = 24;
        for (var c = 3; c <= lastCol; c++) sheet.Column(c).Width = 10;
        if (colAmount > 0) sheet.Column(colAmount).Width = 16;
        sheet.SheetView.FreezeRows(h2);
        PaperPage(sheet, t.Orientation == "landscape", h1, h2);
        return ExcelStyle.Bytes(book);
    }

    /// <summary>Danh sách khách hàng tháng (BR-150), đầu bảng 3 tầng. Điện thoại lưu dạng chữ. Tên file: DanhSachKhachHang_{MaNV}_{yyyy-MM}.xlsx.</summary>
    public static byte[] CustomerList(PaperCustomerList r, ReportTemplateDefinition t)
    {
        using var book = ExcelStyle.NewBook();
        var sheet = book.AddWorksheet("Danh sách khách hàng");
        var n = r.Columns.Count;
        const int firstProd = 7;
        var lastCol = Math.Max(firstProd + n - 1, 8);
        var mid = Math.Max(4, lastCol / 2 + 1);
        var (from, to) = (new DateOnly(r.Year, r.Month, 1), new DateOnly(r.Year, r.Month, 1).AddMonths(1).AddDays(-1));

        HeaderBlock(sheet, t, r.CompanyName, lastCol, mid);
        var title = sheet.Range(3, 1, 3, lastCol).Merge();
        title.FirstCell().SetValue(ExcelSafe.Text(t.Title));
        (title.Style.Font.Bold, title.Style.Font.FontSize, title.Style.Alignment.Horizontal) = (true, 14, XLAlignmentHorizontalValues.Center);
        var who = sheet.Range(4, 1, 4, lastCol).Merge();
        who.FirstCell().SetValue(ExcelSafe.Text($"Tên nhân viên: {r.Rep.Name}" + (r.Rep.AreaText.Length > 0 ? $" · Khu vực: {r.Rep.AreaText}" : "")));
        who.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
        var range = sheet.Range(5, 1, 5, lastCol).Merge();
        range.FirstCell().SetValue($"(Từ ngày {from:dd/MM/yyyy} đến ngày {to:dd/MM/yyyy})");
        (range.Style.Font.Italic, range.Style.Alignment.Horizontal) = (true, XLAlignmentHorizontalValues.Center);

        const int h1 = 7, h2 = 8, h3 = 9, first = 10;
        sheet.Range(h1, 1, h3, 1).Merge().FirstCell().SetValue("STT");
        sheet.Range(h1, 2, h3, 2).Merge().FirstCell().SetValue("Tên khách hàng");
        sheet.Range(h1, 3, h1, 5).Merge().FirstCell().SetValue("Nội dung");
        sheet.Range(h2, 3, h2, 4).Merge().FirstCell().SetValue("Địa chỉ");
        sheet.Range(h2, 5, h3, 5).Merge().FirstCell().SetValue("Điện thoại");
        sheet.Cell(h3, 3).SetValue("Phường/Xã");
        sheet.Cell(h3, 4).SetValue("Tỉnh/TP");
        sheet.Range(h1, 6, h3, 6).Merge().FirstCell().SetValue("Số lần chăm sóc khách hàng");
        if (n > 0)
        {
            sheet.Range(h1, firstProd, h1, firstProd + n - 1).Merge().FirstCell().SetValue("Sản lượng bán hàng trong tháng (bao)");
            for (var i = 0; i < n; i++) sheet.Range(h2, firstProd + i, h3, firstProd + i).Merge().FirstCell().SetValue(ExcelSafe.Text(t.ProductHeaderPrefix + r.Columns[i].Header));
        }

        var row = first - 1;
        var stt = 0;
        foreach (var o in r.Rows)
        {
            row++;
            sheet.Cell(row, 1).SetValue(++stt);
            sheet.Cell(row, 2).SetValue(ExcelSafe.Text(o.OutletName));
            sheet.Cell(row, 3).SetValue(ExcelSafe.Text(o.Commune));
            sheet.Cell(row, 4).SetValue(ExcelSafe.Text(o.Province));
            if (!string.IsNullOrWhiteSpace(o.Phone)) ExcelSafe.Put(sheet.Cell(row, 5), PhoneNumber.Normalize(o.Phone) is { } p ? PhoneNumber.Format(p) : o.Phone);
            sheet.Cell(row, 6).SetValue(o.CareCount);
            for (var i = 0; i < n; i++)
                if (o.QtyByProduct.GetValueOrDefault(r.Columns[i].ProductId) is var q and not 0) sheet.Cell(row, firstProd + i).SetValue(q);
        }
        var total = row + 1;
        sheet.Range(total, 1, total, 5).Merge().FirstCell().SetValue("Tổng cộng");
        foreach (var c in Enumerable.Range(firstProd, n).Prepend(6))
            sheet.Cell(total, c).FormulaA1 = row >= first ? $"SUM({Col(c)}{first}:{Col(c)}{row})" : "0";
        var dataLast = Math.Max(6, firstProd + n - 1);
        Box(sheet.Range(h1, 1, total, dataLast), h1, h3, total);
        sheet.Range(first, 6, total, dataLast).Style.NumberFormat.Format = "#,##0";

        sheet.Column(1).Width = 6;
        sheet.Column(2).Width = 28;
        (sheet.Column(3).Width, sheet.Column(4).Width, sheet.Column(5).Width, sheet.Column(6).Width) = (18, 14, 15, 12);
        for (var c = firstProd; c <= lastCol; c++) sheet.Column(c).Width = 10;
        sheet.SheetView.Freeze(h3, 2);
        PaperPage(sheet, t.Orientation != "portrait", h1, h3);
        return ExcelStyle.Bytes(book);
    }
}
