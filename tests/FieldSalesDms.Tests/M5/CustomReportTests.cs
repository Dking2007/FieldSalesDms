using System.Net;
using FieldSalesDms.Web.Domain;
using FieldSalesDms.Web.Services;
using FieldSalesDms.Tests.M4;
using ClosedXML.Excel;
using static FieldSalesDms.Tests.M5.ChainKit;

namespace FieldSalesDms.Tests.M5;

[Collection(nameof(AppCollection))]
public class CustomReportTests(AppFixture app)
{
    private const string AdminPhone = "0912000001", AnalystPhone = "0912000003";
    private static readonly DateOnly Dec1 = new(2026, 12, 1), Dec15 = new(2026, 12, 15);
    private const ReportColumns Sold = ReportColumns.RepSold, Revenue = ReportColumns.Revenue, Visits = ReportColumns.Visits, Spread = ReportColumns.SpreadOutlets;

    private readonly Dictionary<Guid, int> _isolated = [];

    private async Task<CustomReportResult> Run(Guid userId, CustomReportRequest r)
    {
        var (result, error) = await app.AsUser<CustomReportService, (CustomReportResult?, string?)>(userId,
            (svc, s) => svc.RunAsync(_isolated.TryGetValue(userId, out var b) ? s.OnlyBranch(b) : s, r));
        return result ?? throw new InvalidOperationException(error);
    }

    /// <summary>
    /// Phân hiệu mới có Giám sát riêng, báo cáo chạy với bộ lọc chỉ phân hiệu đó để số không lẫn với test khác
    /// (Giám sát xem cả phòng, BR-51; lọc phân hiệu là lựa chọn của người xem).
    /// </summary>
    private async Task<(int Branch, Guid Supervisor)> IsolatedBranchAsync()
    {
        var branch = await app.NewBranchAsync();
        var sup = (await app.NewSupervisorAsync(branch)).Id;
        _isolated[sup] = branch;
        return (branch, sup);
    }

    [Fact]
    public void BR192_quick_ranges()
    {
        var today = new DateOnly(2026, 12, 15); // Thứ Ba
        Assert.Equal((new DateOnly(2026, 12, 14), today), DateRanges.Resolve(QuickRange.ThisWeek, today));
        Assert.Equal((Dec1, today), DateRanges.Resolve(QuickRange.ThisMonth, today));
        Assert.Equal((new DateOnly(2026, 10, 1), today), DateRanges.Resolve(QuickRange.ThisQuarter, today));
        Assert.Equal((new DateOnly(2026, 1, 1), today), DateRanges.Resolve(QuickRange.ThisYear, today));
        Assert.Equal((new DateOnly(2025, 12, 1), new DateOnly(2025, 12, 15)), DateRanges.Resolve(QuickRange.SamePeriodLastYear, today, Dec1, Dec15));
        Assert.Equal((new DateOnly(2027, 2, 28), new DateOnly(2027, 2, 28)), DateRanges.Resolve(QuickRange.SamePeriodLastYear, today, new(2028, 2, 29), new(2028, 2, 29)));
    }

    [Fact]
    public async Task BR192_start_after_end_is_rejected_and_export_returns_400()
    {
        var bad = new CustomReportRequest(Dec15, Dec1, ReportGroupBy.Rep, Sold);
        Assert.Equal(DateRanges.StartAfterEnd, CustomReportService.Validate(bad));
        Assert.Equal(CustomReportService.NoColumns, CustomReportService.Validate(bad with { From = Dec1, To = Dec15, Columns = ReportColumns.None }));
        var (result, error) = await app.AsUser<CustomReportService, (CustomReportResult?, string?)>(await app.UserIdAsync(AdminPhone), (svc, s) => svc.RunAsync(s, bad));
        Assert.Null(result);
        Assert.Equal(DateRanges.StartAfterEnd, error);

        var c = await app.ClientAsync(AdminPhone);
        var export = await c.GetAsync("/admin/bao-cao/tuy-chon?handler=Export&tu=2026-12-15&den=2026-12-01&nhom=Rep&cot=RepSold");
        Assert.Equal(HttpStatusCode.BadRequest, export.StatusCode);
        Assert.NotEqual(ExcelStyle.ContentType, export.Content.Headers.ContentType?.MediaType);
        var page = WebUtility.HtmlDecode(await c.GetStringAsync("/admin/bao-cao/tuy-chon?tu=2026-12-15&den=2026-12-01&nhom=Rep&cot=RepSold&xem=true"));
        Assert.Contains(DateRanges.StartAfterEnd, page);
        Assert.DoesNotContain("<tfoot>", page);
    }

    [Fact]
    public async Task BR192_not_applicable_cell_is_null_not_zero()
    {
        var (branch, sup) = await IsolatedBranchAsync();
        var rep = await app.NewRepAsync(branch);
        var p = await app.NewProductAsync("Báo cáo " + TestData.Unique());
        await app.SellAsync(rep.Id, await app.NewOutletAtAsync(rep.Id), Vn(2026, 12, 3), (p.Id, 10));
        var r = await Run(sup, new(Dec1, Dec15, ReportGroupBy.Rep, ReportColumns.CompanyShipped | Sold));
        var row = Assert.Single(r.Rows);
        Assert.Null(row.Values[ReportColumns.CompanyShipped]);
        Assert.Equal(10m, row.Values[Sold]);
        Assert.Null(r.Total.Values[ReportColumns.CompanyShipped]);
        Assert.False(CustomReportService.Applies(ReportColumns.CompanyShipped, ReportGroupBy.Rep));

        using var book = new XLWorkbook(new MemoryStream(ExcelExportService.CustomReport(r)));
        var sheet = book.Worksheet(1);
        var data = sheet.RowsUsed().First(x => x.Cell(1).GetString() == rep.FullName);
        Assert.Equal("—", data.Cell(2).GetString());
        Assert.Equal(10, data.Cell(3).GetValue<int>());
    }

    [Fact]
    public async Task BR192_group_by_rep_sums_sold_revenue_visits()
    {
        var (branch, sup) = await IsolatedBranchAsync();
        var (a, b) = (await app.NewRepAsync(branch), await app.NewRepAsync(branch));
        var p = await app.NewProductAsync("Báo cáo " + TestData.Unique());
        var (oa, ob) = (await app.NewOutletAtAsync(a.Id), await app.NewOutletAtAsync(b.Id));
        await app.SellAsync(a.Id, oa, Vn(2026, 12, 2), (p.Id, 10));
        await app.SellAsync(a.Id, oa, Vn(2026, 12, 9), (p.Id, 20));
        await app.InsertVisitAsync(a.Id, oa, visitedAtUtc: Vn(2026, 12, 10)); // không bán: chỉ tính lượt ghé
        await app.SellAsync(b.Id, ob, Vn(2026, 12, 4), (p.Id, 5));
        await app.InsertVisitAsync(b.Id, ob, lines: [(p.Id, 99)], visitedAtUtc: Vn(2026, 12, 5), cancelled: true);

        var r = await Run(sup, new(Dec1, Dec15, ReportGroupBy.Rep, Sold | Revenue | Visits));
        var ra = Assert.Single(r.Rows, x => x.Key == a.Id.ToString());
        var rb = Assert.Single(r.Rows, x => x.Key == b.Id.ToString());
        Assert.Equal((a.FullName, 30m, 450_000m, 3m), (ra.Label, ra.Values[Sold], ra.Values[Revenue], ra.Values[Visits]));
        Assert.Equal((5m, 75_000m, 1m), (rb.Values[Sold], rb.Values[Revenue], rb.Values[Visits]));
        Assert.Equal((35m, 525_000m, 4m), (r.Total.Values[Sold], r.Total.Values[Revenue], r.Total.Values[Visits]));
    }

    [Fact]
    public async Task BR154_spread_outlets_is_sum_of_daily_distinct_outlets()
    {
        var (branch, sup) = await IsolatedBranchAsync();
        var rep = await app.NewRepAsync(branch);
        var p = await app.NewProductAsync("Báo cáo " + TestData.Unique());
        var (x, y) = (await app.NewOutletAtAsync(rep.Id), await app.NewOutletAtAsync(rep.Id));
        await app.SellAsync(rep.Id, x, Vn(2026, 12, 2, 9), (p.Id, 10));
        await app.SellAsync(rep.Id, x, Vn(2026, 12, 2, 15), (p.Id, 10));
        await app.SellAsync(rep.Id, x, Vn(2026, 12, 3), (p.Id, 10));
        await app.SellAsync(rep.Id, y, Vn(2026, 12, 2), (p.Id, 10));
        var r = await Run(sup, new(Dec1, Dec15, ReportGroupBy.Rep, Spread));
        Assert.Equal(3m, Assert.Single(r.Rows).Values[Spread]);
        Assert.Equal(3m, r.Total.Values[Spread]);
    }

    [Fact]
    public async Task BR192_group_by_week_starts_monday()
    {
        var (branch, sup) = await IsolatedBranchAsync();
        var rep = await app.NewRepAsync(branch);
        var p = await app.NewProductAsync("Báo cáo " + TestData.Unique());
        var o = await app.NewOutletAtAsync(rep.Id);
        await app.SellAsync(rep.Id, o, Vn(2026, 12, 6), (p.Id, 1));  // Chủ nhật: tuần 30/11
        await app.SellAsync(rep.Id, o, Vn(2026, 12, 7), (p.Id, 2));  // Thứ Hai: tuần 07/12
        await app.SellAsync(rep.Id, o, Vn(2026, 12, 12), (p.Id, 4)); // Thứ Bảy: tuần 07/12
        var r = await Run(sup, new(Dec1, Dec15, ReportGroupBy.Week, Sold));
        Assert.Equal(["2026-11-30", "2026-12-07"], r.Rows.Select(x => x.Key));
        Assert.Equal([1m, 6m], r.Rows.Select(x => x.Values[Sold]!.Value));
        Assert.Equal("Tuần 01/12 – 06/12/2026", r.Rows[0].Label); // tuần bị cắt ở đầu khoảng ngày
    }

    [Fact]
    public async Task BR192_range_across_months()
    {
        var (branch, sup) = await IsolatedBranchAsync();
        var rep = await app.NewRepAsync(branch);
        var p = await app.NewProductAsync("Báo cáo " + TestData.Unique());
        var o = await app.NewOutletAtAsync(rep.Id);
        await app.SellAsync(rep.Id, o, Vn(2026, 10, 30), (p.Id, 3));
        await app.SellAsync(rep.Id, o, Vn(2026, 11, 15), (p.Id, 5));
        await app.SellAsync(rep.Id, o, Vn(2026, 12, 2), (p.Id, 7));
        var r = await Run(sup, new(new(2026, 10, 15), Dec15, ReportGroupBy.Month, Sold));
        Assert.Equal(["Tháng 10/2026", "Tháng 11/2026", "Tháng 12/2026"], r.Rows.Select(x => x.Label));
        Assert.Equal(15m, r.Total.Values[Sold]);
    }

    [Fact]
    public async Task BR51_supervisor_report_covers_reps_of_every_branch()
    {
        var branch = await app.NewBranchAsync();
        var sup = (await app.NewSupervisorAsync(branch)).Id;
        var (mine, other) = (await app.NewRepAsync(branch), await app.NewRepAsync(app.BranchBId));
        var p = await app.NewProductAsync("Báo cáo " + TestData.Unique());
        await app.SellAsync(mine.Id, await app.NewOutletAtAsync(mine.Id), Vn(2026, 12, 3), (p.Id, 10));
        await app.SellAsync(other.Id, await app.NewOutletAtAsync(other.Id), Vn(2026, 12, 3), (p.Id, 10));
        var keys = (await Run(sup, new(Dec1, Dec15, ReportGroupBy.Rep, Sold | ReportColumns.Stock))).Rows.Select(x => x.Key).ToList();
        Assert.Contains(mine.Id.ToString(), keys);
        Assert.Contains(other.Id.ToString(), keys);
        Assert.Contains(other.Id.ToString(), (await Run(await app.UserIdAsync(AdminPhone), new(Dec1, Dec15, ReportGroupBy.Rep, Sold))).Rows.Select(x => x.Key));
    }

    [Fact]
    public async Task BR192_stock_column_uses_on_hand_at_end_date()
    {
        var (branch, sup) = await IsolatedBranchAsync();
        var rep = await app.NewRepAsync(branch);
        var p = await app.NewProductAsync("Báo cáo " + TestData.Unique());
        var d = await app.NewDistributorAsync(branch);
        await app.ReceiptAsync(rep.Id, d, Vn(2026, 12, 2), (p.Id, 100));
        await app.SellAsync(rep.Id, await app.NewOutletAtAsync(rep.Id), Vn(2026, 12, 5), (p.Id, 30));
        await app.ReceiptAsync(rep.Id, d, Vn(2026, 12, 20), (p.Id, 50));
        Assert.Equal(70m, Assert.Single((await Run(sup, new(Dec1, Dec15, ReportGroupBy.Rep, ReportColumns.Stock))).Rows).Values[ReportColumns.Stock]);
        Assert.Equal(100m, Assert.Single((await Run(sup, new(Dec1, new(2026, 12, 4), ReportGroupBy.Rep, ReportColumns.Stock))).Rows).Values[ReportColumns.Stock]);
        var byProduct = await Run(sup, new(Dec1, Dec15, ReportGroupBy.Product, ReportColumns.Stock | ReportColumns.RepReceived));
        var row = Assert.Single(byProduct.Rows, x => x.Key == p.Id.ToString());
        Assert.Equal((70m, 100m), (row.Values[ReportColumns.Stock], row.Values[ReportColumns.RepReceived]));
    }

    [Fact]
    public async Task BR192_template_saved_per_user_and_overwritten_by_same_name()
    {
        var (me, other) = (await app.NewUserAsync(AppRoles.Supervisor), await app.NewUserAsync(AppRoles.Supervisor));
        var name = "Chuỗi theo tỉnh " + TestData.Unique();
        Task<string?> Save(Guid user, SavedReportDefinition d) => app.AsUser<CustomReportService, string?>(user, (svc, s) => svc.SaveTemplateAsync(s, name, d));
        Task<List<SavedReport>> List(Guid user) => app.AsUser<CustomReportService, List<SavedReport>>(user, (svc, s) => svc.ListTemplatesAsync(s));

        Assert.Null(await Save(me.Id, new(QuickRange.ThisQuarter, null, null, ReportGroupBy.Province, ReportColumns.CompanyShipped)));
        Assert.Null(await Save(me.Id, new(null, Dec1, Dec15, ReportGroupBy.Rep, Sold | Visits)));
        var saved = Assert.Single(await List(me.Id));
        Assert.Equal(new SavedReportDefinition(null, Dec1, Dec15, ReportGroupBy.Rep, Sold | Visits), CustomReportService.ReadDefinition(saved));
        Assert.Empty(await List(other.Id));
        Assert.Equal(CustomReportService.NeedName, await app.AsUser<CustomReportService, string?>(me.Id, (svc, s) => svc.SaveTemplateAsync(s, " ", new(null, Dec1, Dec15, ReportGroupBy.Rep, Sold))));

        var c = await app.ClientAsync(other.UserName!);
        Assert.Equal(HttpStatusCode.OK, (await c.GetAsync($"/admin/bao-cao/tuy-chon?mau={saved.Id}")).StatusCode);
        Assert.DoesNotContain(name, await c.GetStringAsync($"/admin/bao-cao/tuy-chon?mau={saved.Id}"));
    }

    [Fact]
    public void Security_excel_cells_starting_with_formula_chars_are_prefixed()
    {
        var rows = new[] { new CustomReportRow("1", "=HYPERLINK(1)", new Dictionary<ReportColumns, decimal?> { [Sold] = 5 }) };
        var r = new CustomReportResult(new(Dec1, Dec15, ReportGroupBy.Rep, Sold), [Sold], rows, new CustomReportRow("", "Cộng", new Dictionary<ReportColumns, decimal?> { [Sold] = 5 }), 0);
        using var book = new XLWorkbook(new MemoryStream(ExcelExportService.CustomReport(r)));
        var cell = book.Worksheet(1).CellsUsed().Single(c => c.GetString().Contains("HYPERLINK"));
        Assert.Equal(XLDataType.Text, cell.DataType);
        Assert.Equal("=HYPERLINK(1)", cell.GetString()); // ClosedXML giữ dấu ' thành cờ QuotePrefix: Excel hiện '=HYPERLINK(1) và không chạy công thức
        Assert.True(cell.Style.IncludeQuotePrefix);
        Assert.False(cell.HasFormula);
    }

    [Fact]
    public async Task A37_analyst_has_menu_and_can_export()
    {
        var c = await app.ClientAsync(AnalystPhone);
        var home = await c.GetStringAsync("/admin/ho-so"); // trang chủ Tổng hợp (/admin chuyển hướng tới đây)
        Assert.Contains("href=\"/admin/bao-cao/tuy-chon\"", home);
        var page = WebUtility.HtmlDecode(await c.GetStringAsync("/admin/bao-cao/tuy-chon"));
        foreach (var text in new[] { "Từ ngày", "Đến ngày", "Tuần này", "Cùng kỳ năm trước", "Xem theo", "Điểm rải", "Xuất Excel", "Lưu làm mẫu" })
            Assert.Contains(text, page);
        var export = await c.GetAsync("/admin/bao-cao/tuy-chon?handler=Export&tu=2026-12-01&den=2026-12-15&nhom=Product&cot=RepSold&cot=CompanyShipped");
        Assert.Equal(HttpStatusCode.OK, export.StatusCode);
        Assert.Equal(ExcelStyle.ContentType, export.Content.Headers.ContentType?.MediaType);
        Assert.Contains("BaoCaoTuyChon_20261201_20261215.xlsx", export.Content.Headers.ContentDisposition?.ToString());

        var preview = WebUtility.HtmlDecode(await c.GetStringAsync("/admin/bao-cao/tuy-chon?handler=Preview&tu=2026-12-01&den=2026-12-15&nhom=Product&cot=RepSold"));
        Assert.Contains("Cộng", preview);
        Assert.DoesNotContain("<html", preview);
        var rep = await (await app.ClientAsync("0912000004")).GetAsync("/admin/bao-cao/tuy-chon");
        Assert.NotEqual(HttpStatusCode.OK, rep.StatusCode);
    }
}
