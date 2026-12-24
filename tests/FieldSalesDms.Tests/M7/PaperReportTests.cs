using System.Net;
using FieldSalesDms.Tests.M4;
using FieldSalesDms.Web.Data.Seed;
using FieldSalesDms.Web.Domain;
using FieldSalesDms.Web.Services;
using ClosedXML.Excel;
using Microsoft.EntityFrameworkCore;
using static FieldSalesDms.Tests.M7.M7Kit;

namespace FieldSalesDms.Tests.M7;

/// <summary>Báo cáo theo mẫu giấy (BR-150, 151, 154, 155), tháng 6/2024. Mỗi test một chuyên viên, sản phẩm mới.</summary>
[Collection(nameof(AppCollection))]
public class PaperReportTests(AppFixture app)
{
    private const int Y = 2024, M = 6;
    private static readonly DateTime Now = Vn(2024, 7, 2, 9);

    private async Task<T> AsAnalyst<T>(Func<ReportService, UserScope, Task<T>> act)
    {
        using var _ = app.Clock.Freeze(Now);
        return await app.AsUser(await app.UserIdAsync(Analyst), act);
    }

    private Task<PaperSalesReport> SalesAsync(AppUser rep) => AsAnalyst(async (svc, s) => (await svc.GetMonthlySalesReportAsync(s, rep.Id, Y, M))!);
    private Task<PaperCustomerList> CustomersAsync(AppUser rep) => AsAnalyst(async (svc, s) => (await svc.GetCustomerListAsync(s, rep.Id, Y, M))!);

    private Task<int> SellAsync(AppUser rep, int outlet, int day, params (int P, int Q)[] lines) =>
        app.InsertVisitAsync(rep.Id, outlet, lines: lines, visitedAtUtc: Vn(Y, M, day, 9 + Random.Shared.Next(0, 8)));

    private Task SetPriceAsync(int visitId, decimal price) =>
        app.Db(db => db.VisitLines.Where(l => l.VisitId == visitId).ExecuteUpdateAsync(x => x.SetProperty(l => l.UnitPrice, price).SetProperty(l => l.Amount, l => price * l.Quantity)));

    private static XLWorkbook Book(byte[] bytes) => new(new MemoryStream(bytes));

    private static IXLRow TotalRow(IXLWorksheet sheet) => sheet.RowsUsed().Single(r => r.Cell(1).GetString() == "Tổng cộng");

    private static int ColumnOf(IXLWorksheet sheet, int headerRow, string header) =>
        sheet.Row(headerRow).CellsUsed().Single(c => c.GetString() == header).Address.ColumnNumber;

    [Fact]
    public async Task BR150_monthly_sales_columns_only_products_sold_or_always_shown()
    {
        var rep = await app.NewRepAsync();
        var o = await app.NewOutletAtAsync(rep.Id);
        var (p1, p2, p3) = ((await app.NewProductAsync()).Id, (await app.NewProductAsync()).Id, (await app.NewProductAsync()).Id);
        await app.Db(async db =>
        {
            await db.Products.Where(p => p.Id == p1).ExecuteUpdateAsync(x => x.SetProperty(p => p.SortOrder, 30).SetProperty(p => p.ShortName, "Sản phẩm A"));
            await db.Products.Where(p => p.Id == p2).ExecuteUpdateAsync(x => x.SetProperty(p => p.SortOrder, 10));
            return await db.Products.Where(p => p.Id == p3).ExecuteUpdateAsync(x => x.SetProperty(p => p.SortOrder, 20));
        });
        await SellAsync(rep, o, 3, (p1, 10), (p2, 5));

        var cols = (await SalesAsync(rep)).Columns.Where(c => c.ProductId == p1 || c.ProductId == p2 || c.ProductId == p3).ToList();
        Assert.Equal(new[] { p2, p1 }, cols.Select(c => c.ProductId));
        Assert.Equal("Sản phẩm A", cols[1].Header);
        try
        {
            await app.Db(db => db.Products.Where(p => p.Id == p3).ExecuteUpdateAsync(x => x.SetProperty(p => p.ShowInReportAlways, true)));
            cols = (await SalesAsync(rep)).Columns.Where(c => c.ProductId == p1 || c.ProductId == p2 || c.ProductId == p3).ToList();
            Assert.Equal(new[] { p2, p3, p1 }, cols.Select(c => c.ProductId));
        }
        finally
        {
            await app.Db(db => db.Products.Where(p => p.Id == p3).ExecuteUpdateAsync(x => x.SetProperty(p => p.ShowInReportAlways, false)));
        }
    }

    [Fact]
    public async Task BR150_total_equals_visit_lines()
    {
        var rep = await app.NewRepAsync();
        var (o1, o2) = (await app.NewOutletAtAsync(rep.Id), await app.NewOutletAtAsync(rep.Id));
        var (p1, p2) = ((await app.NewProductAsync()).Id, (await app.NewProductAsync()).Id);
        await SellAsync(rep, o1, 3, (p1, 120), (p2, 30));
        await SellAsync(rep, o2, 3, (p1, 80));
        await SellAsync(rep, o1, 11, (p2, 45));
        await app.InsertVisitAsync(rep.Id, o2, lines: [(p1, 999)], visitedAtUtc: Vn(Y, M, 12), cancelled: true);
        var expected = await app.Db(db => SalesQuery.ValidLines(db).Where(l => l.Visit.RepId == rep.Id).SumAsync(l => l.Quantity));

        var report = await SalesAsync(rep);
        using var book = Book(ExcelExportService.MonthlySales(report, DefaultReportTemplates.MonthlySales));
        var sheet = book.Worksheet(1);
        var total = TotalRow(sheet);
        var cong = ColumnOf(sheet, 8, "Cộng");
        Assert.True(total.Cell(cong).HasFormula);
        Assert.StartsWith("SUM(", total.Cell(cong).FormulaA1);
        Assert.Equal(expected, total.Cell(cong).GetValue<int>());
        Assert.Equal(275, expected);
        Assert.Equal(2, report.Days.Count);
    }

    [Fact]
    public async Task BR150_amount_uses_price_at_sale_day()
    {
        var rep = await app.NewRepAsync();
        var o = await app.NewOutletAtAsync(rep.Id);
        var prodA = (await app.NewProductAsync()).Id;
        await SetPriceAsync(await SellAsync(rep, o, 10, (prodA, 10)), 15_000);
        await SetPriceAsync(await SellAsync(rep, o, 20, (prodA, 5)), 16_000);
        await SetPriceAsync(await SellAsync(rep, o, 25, (prodA, 2)), 15_000); // ngày 25 có hai giá
        await SetPriceAsync(await SellAsync(rep, o, 25, (prodA, 3)), 16_000);
        var expected = await app.Db(db => SalesQuery.ValidLines(db).Where(l => l.Visit.RepId == rep.Id).SumAsync(l => l.Amount));

        var report = await SalesAsync(rep);
        Assert.Equal(expected, report.Days.Sum(d => d.Amount));
        Assert.Equal(new[] { false, false, true }, report.Days.Select(d => d.MixedPrice));
        using var book = Book(ExcelExportService.MonthlySales(report, DefaultReportTemplates.MonthlySales));
        var sheet = book.Worksheet(1);
        var money = ColumnOf(sheet, 7, "Thành tiền (đồng)");
        Assert.Equal(150_000 + 80_000 + 30_000 + 48_000, expected);
        Assert.Equal(expected, TotalRow(sheet).Cell(money).GetValue<decimal>());
        Assert.True(sheet.Cell(9, money).HasFormula);                // 10/6: một giá → công thức
        Assert.Contains("*15000", sheet.Cell(9, money).FormulaA1);
        Assert.False(sheet.Cell(11, money).HasFormula);              // 25/6: hai giá → ghi số
        Assert.Equal(78_000m, sheet.Cell(11, money).GetValue<decimal>());
    }

    [Fact]
    public async Task BR154_outlets_with_orders_vs_visits()
    {
        var rep = await app.NewRepAsync();
        var p = (await app.NewProductAsync()).Id;
        var outlets = new List<int>();
        for (var i = 0; i < 5; i++) outlets.Add(await app.NewOutletAtAsync(rep.Id));
        for (var i = 0; i < 4; i++) await SellAsync(rep, outlets[i], 3, (p, 10));
        await app.InsertVisitAsync(rep.Id, outlets[4], visitedAtUtc: Vn(Y, M, 3, 15));
        await app.InsertVisitAsync(rep.Id, outlets[0], visitedAtUtc: Vn(Y, M, 3, 16));

        var day = Assert.Single((await SalesAsync(rep)).Days);
        Assert.Equal((4, 6), (day.OutletsWithOrders, day.Visits));
        using var book = Book(ExcelExportService.MonthlySales(await SalesAsync(rep), DefaultReportTemplates.MonthlySales with { ShowVisitCount = true }));
        var sheet = book.Worksheet(1);
        Assert.Equal(4, sheet.Cell(9, ColumnOf(sheet, 7, "Điểm rải")).GetValue<int>());
        Assert.Equal(6, sheet.Cell(9, ColumnOf(sheet, 7, "Lượt ghé")).GetValue<int>());
    }

    [Fact]
    public async Task BR155_market_situation_counts_notes_and_reasons_max_3_rep_lines()
    {
        var rep = await app.NewRepAsync();
        var o = await app.NewOutletAtAsync(rep.Id);
        var p = (await app.NewProductAsync()).Id;
        var text = "Đối thủ giảm giá " + TestData.Unique();
        await app.Db(async db => { db.QuickNotes.Add(new QuickNote { Text = text, SortOrder = 99 }); return await db.SaveChangesAsync(); });
        for (var i = 0; i < 5; i++) await app.InsertVisitAsync(rep.Id, o, lines: [(p, 5)], visitedAtUtc: Vn(Y, M, 4 + i), note: $"{text}, khách hỏi thêm");
        var reason = await app.ReasonIdAsync("Chê giá");
        for (var i = 0; i < 3; i++)
        {
            var v = await app.InsertVisitAsync(rep.Id, o, visitedAtUtc: Vn(Y, M, 12 + i));
            await app.Db(db => db.Visits.Where(x => x.Id == v).ExecuteUpdateAsync(x => x.SetProperty(x => x.NoSaleReasonId, reason)));
        }

        var market = (await AsAnalyst((svc, s) => svc.GetMarketSituationAsync(s, rep.Id, Y, M)))!;
        Assert.Contains((text, 5), market.QuickNotes);
        Assert.Contains(("Chê giá", 3), market.NoSaleReasons);

        Assert.Equal("Tối đa 3 dòng nhận xét.", await AsAnalyst((svc, s) => svc.SaveMarketNotesAsync(s, rep.Id, Y, M, ["Một", "Hai", "Ba", "Bốn"])));
        Assert.Null(await AsAnalyst((svc, s) => svc.SaveMarketNotesAsync(s, rep.Id, Y, M, ["Một", "", "Hai", "Ba"])));
        Assert.Equal(new[] { "Một", "Hai", "Ba" }, (await SalesAsync(rep)).Market.RepLines);
    }

    [Fact]
    public async Task BR150_customer_list_care_count_includes_not_sold()
    {
        var rep = await app.NewRepAsync();
        var p = (await app.NewProductAsync()).Id;
        var visited = await app.NewOutletAtAsync(rep.Id, name: "Tạp hóa Có ghé");
        var idle = await app.NewOutletAtAsync(rep.Id, name: "Tạp hóa Chưa ghé");
        await SellAsync(rep, visited, 3, (p, 10));
        await SellAsync(rep, visited, 10, (p, 20));
        await SellAsync(rep, visited, 17, (p, 15));
        await app.InsertVisitAsync(rep.Id, visited, visitedAtUtc: Vn(Y, M, 24));

        var rows = (await CustomersAsync(rep)).Rows;
        var v = Assert.Single(rows, r => r.OutletName == "Tạp hóa Có ghé");
        Assert.Equal((4, 45), (v.CareCount, v.QtyByProduct[p]));
        Assert.Equal(0, Assert.Single(rows, r => r.OutletName == "Tạp hóa Chưa ghé").CareCount);
    }

    [Fact]
    public async Task BR150_company_name_from_setting_and_phone_as_text()
    {
        var rep = await app.NewRepAsync();
        var p = (await app.NewProductAsync()).Id;
        var o = await app.NewOutletAtAsync(rep.Id, phone: "0900000001");
        await SellAsync(rep, o, 3, (p, 10));
        var company = await app.Db(db => db.Settings.Where(x => x.Key == "CompanyName").Select(x => x.Value).SingleAsync());

        using var sales = Book(ExcelExportService.MonthlySales(await SalesAsync(rep), DefaultReportTemplates.MonthlySales));
        Assert.Equal(company, sales.Worksheet(1).Cell(1, 1).GetString());
        using var list = Book(ExcelExportService.CustomerList(await CustomersAsync(rep), DefaultReportTemplates.CustomerList));
        var sheet = list.Worksheet(1);
        Assert.Equal(company, sheet.Cell(1, 1).GetString());
        var phone = sheet.Cell(10, 5);
        Assert.Equal(XLDataType.Text, phone.DataType);
        Assert.StartsWith("0900", phone.GetString());
    }

    [Fact]
    public async Task Security_excel_cells_starting_with_formula_chars_are_escaped()
    {
        var rep = await app.NewRepAsync();
        var o = await app.NewOutletAtAsync(rep.Id, name: "=HYPERLINK(\"x\")");
        await app.InsertVisitAsync(rep.Id, o, visitedAtUtc: Vn(Y, M, 3));
        using var list = Book(ExcelExportService.CustomerList(await CustomersAsync(rep), DefaultReportTemplates.CustomerList));
        var cell = list.Worksheet(1).Cell(10, 2);
        Assert.False(cell.HasFormula);
        Assert.Equal("=HYPERLINK(\"x\")", cell.GetString()); // ClosedXML giữ dấu ' thành cờ QuotePrefix: Excel không chạy công thức
        Assert.True(cell.Style.IncludeQuotePrefix);
    }

    [Fact]
    public async Task BR151_upload_scan_replaces_previous_and_marks_status()
    {
        var rep = await app.NewRepAsync();
        var png = TestImages.Png(400, 300);
        for (var i = 0; i < 2; i++)
            Assert.Null(await AsAnalyst((svc, s) => svc.UploadSignedAsync(s, rep.Id, Y, M, SignedReportKind.MonthlySales, new MemoryStream(png), png.Length)));
        Assert.Equal(ReportService.BadScan, await AsAnalyst((svc, s) => svc.UploadSignedAsync(s, rep.Id, Y, M, SignedReportKind.MonthlySales, new MemoryStream("not an image"u8.ToArray()), 12)));

        var docs = await app.Db(db => db.SignedReports.Where(r => r.RepId == rep.Id).OrderBy(r => r.Id).ToListAsync());
        Assert.Equal(new[] { true, false }, docs.Select(d => d.IsDeleted));
        Assert.Contains(rep.Id, await app.AsUser<IMonthEndStatusSource, IReadOnlySet<Guid>>(rep.Id, (src, _) => src.SignedReportRepsAsync(Y, M)));

        using var _ = app.Clock.Freeze(Now);
        var c = await app.ClientAsync(Analyst);
        var html = WebUtility.HtmlDecode(await c.GetStringAsync($"/admin/cuoi-thang/mau-giay?thang=2024-06&nguoi={rep.Id}"));
        Assert.Contains("Đã có bản dấu", html);
        Assert.Contains($"?handler=Scan&amp;id={docs[1].Id}".Replace("&amp;", "&"), html);
        Assert.Equal(HttpStatusCode.OK, (await c.GetAsync($"/admin/cuoi-thang/mau-giay?handler=Scan&id={docs[1].Id}")).StatusCode);
    }

    [Fact]
    public async Task A28_BR51_supervisor_exports_reps_of_whole_department()
    {
        var mine = await app.NewRepAsync(app.BranchAId);
        var other = await app.NewRepAsync(app.BranchBId);
        using var _ = app.Clock.Freeze(Now);
        var c = await app.ClientAsync("0912000006"); // Giám sát Lạng Sơn (phân hiệu A)
        Assert.Equal(HttpStatusCode.OK, (await c.GetAsync($"/admin/cuoi-thang/mau-giay?thang=2024-06&nguoi={mine.Id}&handler=Excel&loai=ban-hang")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await c.GetAsync($"/admin/cuoi-thang/mau-giay?thang=2024-06&nguoi={other.Id}&handler=Excel&loai=ban-hang")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await c.GetAsync($"/admin/cuoi-thang/mau-giay?thang=2024-06&nguoi={other.Id}")).StatusCode);
        var html = WebUtility.HtmlDecode(await c.GetStringAsync($"/admin/cuoi-thang/mau-giay?thang=2024-06&nguoi={mine.Id}"));
        Assert.Contains("Báo cáo bán hàng tháng", html);
        Assert.Contains("Danh sách khách hàng tháng", html);

        var rep = await app.ClientAsync(mine.PhoneNumber!);
        Assert.NotEqual(HttpStatusCode.OK, (await rep.GetAsync("/admin/cuoi-thang/mau-giay")).StatusCode);
    }
}
