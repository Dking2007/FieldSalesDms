using ClosedXML.Excel;

namespace FieldSalesDms.Web.Services;

/// <summary>Báo cáo tổng hợp tháng (BR-74): trang "Tổng hợp" (chuỗi hàng, sản phẩm, hoạt động theo phân hiệu, nhập – xuất – tồn theo phân hiệu) và trang "Theo chuyên viên".</summary>
public partial class ExcelExportService
{
    public static byte[] MonthSummary(MonthSummary m, string companyName = CompanyName, IReadOnlyList<MonthEndSpike>? spikes = null, string? closeNote = null)
    {
        using var book = ExcelStyle.NewBook();
        var sheet = book.AddWorksheet("Tổng hợp");
        sheet.Cell(1, 1).SetValue(ExcelSafe.Text(companyName));
        sheet.Cell(2, 1).SetValue($"Báo cáo tổng hợp tháng {m.Month:00}/{m.Year}");
        (sheet.Cell(2, 1).Style.Font.Bold, sheet.Cell(2, 1).Style.Font.FontSize) = (true, 14);
        if (!string.IsNullOrWhiteSpace(closeNote)) sheet.Cell(3, 1).SetValue(ExcelSafe.Text("Ghi chú chốt sổ: " + closeNote));
        var row = 5;

        void Section(string title) { sheet.Cell(row, 1).SetValue(title); sheet.Cell(row, 1).Style.Font.Bold = true; row++; }
        int Header(params string[] h)
        {
            for (var c = 0; c < h.Length; c++) sheet.Cell(row, c + 1).SetValue(h[c]);
            var r = sheet.Range(row, 1, row, h.Length);
            (r.Style.Font.Bold, r.Style.Fill.BackgroundColor, r.Style.Alignment.WrapText) = (true, XLColor.FromHtml("#F2F2F2"), true);
            return row++;
        }
        void Box(int head, int cols)
        {
            var r = sheet.Range(head, 1, row - 1, cols);
            (r.Style.Border.InsideBorder, r.Style.Border.OutsideBorder) = (XLBorderStyleValues.Thin, XLBorderStyleValues.Thin);
            sheet.Range(head + 1, 2, row - 1, cols).Style.NumberFormat.Format = "#,##0";
            row++;
        }
        void SumRow(string label, int first, int cols)
        {
            sheet.Cell(row, 1).SetValue(label);
            for (var c = 2; c <= cols; c++)
            {
                var l = XLHelper.GetColumnLetterFromNumber(c);
                sheet.Cell(row, c).FormulaA1 = row > first ? $"SUM({l}{first}:{l}{row - 1})" : "0";
            }
            sheet.Row(row).Style.Font.Bold = true;
            row++;
        }

        Section("1. Chuỗi hàng (bao)");
        var h = Header("Tầng", "Số bao");
        foreach (var (name, v) in new[] { ("Công ty xuất cho nhà phân phối", m.Chain.CompanyShipped), ("Nhà phân phối bán ra", m.Chain.DistributorSold),
                     ("Chuyên viên nhận hàng", m.Chain.RepReceived), ("Chuyên viên bán cho điểm bán", m.Chain.RepSold) })
        { sheet.Cell(row, 1).SetValue(name); sheet.Cell(row++, 2).SetValue(v); }
        Box(h, 2);

        Section("2. Doanh thu, sản lượng theo sản phẩm");
        h = Header("Sản phẩm", "Sản lượng (bao)", "Doanh thu (đồng)");
        foreach (var p in m.Products) { sheet.Cell(row, 1).SetValue(ExcelSafe.Text(p.Name)); sheet.Cell(row, 2).SetValue(p.Quantity); sheet.Cell(row++, 3).SetValue(p.Revenue); }
        SumRow("Cộng", h + 1, 3);
        Box(h, 3);

        Section("3. Hoạt động theo phân hiệu");
        string[] act = ["Phân hiệu", "Chuyên viên", "Phiếu đơn", "Điểm bán có đơn", "Điểm rải", "Sản lượng (bao)", "Doanh thu (đồng)", "Điểm bán có sản phẩm mới",
            "Nhập tại chỗ (%)", "Thực hiện kế hoạch (%)"];
        h = Header(act);
        void ActRow(BranchActivityRow a, bool bold)
        {
            sheet.Cell(row, 1).SetValue(ExcelSafe.Text(a.Name));
            object?[] v = [a.Reps, a.Visits, a.OutletsWithOrders, a.SpreadPoints, a.Quantity, a.Revenue, a.NewProductOutlets, a.OnSitePct, a.PlanExecutionPct];
            for (var c = 0; c < v.Length; c++)
                switch (v[c])
                {
                    case int i: sheet.Cell(row, c + 2).SetValue(i); break;
                    case decimal d: sheet.Cell(row, c + 2).SetValue(d); break;
                }
            if (bold) sheet.Row(row).Style.Font.Bold = true;
            row++;
        }
        foreach (var a in m.Activity) ActRow(a, false);
        ActRow(m.Totals, true);
        Box(h, act.Length);
        sheet.Range(h + 1, 9, row - 2, 10).Style.NumberFormat.Format = "0.0";

        string[] stock = ["", "Tồn đầu kỳ", "Nhận", "Bán", "Điều chỉnh", "Tồn sổ sách", "Tồn kiểm kê", "Chênh lệch"];
        void StockRow(StockSummaryRow s)
        {
            sheet.Cell(row, 1).SetValue(ExcelSafe.Text(s.Name));
            int[] v = [s.Opening, s.Received, s.Sold, s.Adjusted, s.BookClosing, s.Counted, s.Difference];
            for (var c = 0; c < v.Length; c++) sheet.Cell(row, c + 2).SetValue(v[c]);
            row++;
        }
        Section("4. Nhập – xuất – tồn theo phân hiệu (bao)");
        h = Header(["Phân hiệu", .. stock[1..]]);
        foreach (var b in m.BranchStock) StockRow(b);
        SumRow("Toàn phòng", h + 1, stock.Length);
        Box(h, stock.Length);

        if (spikes is { Count: > 0 })
        {
            Section("5. Dồn cuối tháng");
            h = Header("Chuyên viên", "Bình quân 5 ngày cuối (bao)", "Bình quân ngày cả tháng (bao)", "Gấp (lần)");
            foreach (var sp in spikes)
            {
                sheet.Cell(row, 1).SetValue(ExcelSafe.Text(sp.RepName));
                (sheet.Cell(row, 2).Value, sheet.Cell(row, 3).Value, sheet.Cell(row, 4).Value) = (Math.Round(sp.Last5DailyAvg, 1), Math.Round(sp.MonthDailyAvg, 1), sp.Ratio);
                row++;
            }
            Box(h, 4);
            sheet.Range(h + 1, 2, row - 2, 4).Style.NumberFormat.Format = "0.0";
        }
        sheet.Column(1).Width = 34;
        sheet.Columns(2, 10).Width = 14;

        var reps = book.AddWorksheet("Theo chuyên viên");
        string[] rh = ["Chuyên viên", "Phân hiệu", .. stock[1..], "Nguồn"];
        for (var c = 0; c < rh.Length; c++) reps.Cell(1, c + 1).SetValue(rh[c]);
        var r2 = 1;
        foreach (var s in m.RepStock)
        {
            r2++;
            reps.Cell(r2, 1).SetValue(ExcelSafe.Text(s.Name));
            reps.Cell(r2, 2).SetValue(ExcelSafe.Text(s.BranchName));
            int[] v = [s.Opening, s.Received, s.Sold, s.Adjusted, s.BookClosing, s.Counted, s.Difference];
            for (var c = 0; c < v.Length; c++) reps.Cell(r2, c + 3).SetValue(v[c]);
            reps.Cell(r2, rh.Length).SetValue(s.FromSettlement ? "Đối chiếu tháng" : "Tính từ chứng từ");
        }
        reps.Cell(++r2, 1).SetValue("Toàn phòng");
        for (var c = 3; c < rh.Length; c++)
        {
            var l = XLHelper.GetColumnLetterFromNumber(c);
            reps.Cell(r2, c).FormulaA1 = r2 > 2 ? $"SUM({l}2:{l}{r2 - 1})" : "0";
        }
        reps.Row(r2).Style.Font.Bold = true;
        reps.Columns(3, rh.Length - 1).Style.NumberFormat.Format = "#,##0";
        ExcelStyle.Table(reps, 1, rh.Length);
        return ExcelStyle.Bytes(book);
    }
}
