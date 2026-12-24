using System.Net;
using FieldSalesDms.Tests.M5;
using FieldSalesDms.Web.Domain;
using FieldSalesDms.Web.Services;
using ClosedXML.Excel;
using Microsoft.EntityFrameworkCore;
using static FieldSalesDms.Tests.M6.KpiScenario;

namespace FieldSalesDms.Tests.M6;

/// <summary>
/// Báo cáo theo ngày (A43, BR-195) tại /admin/so-lieu-ngay/bao-cao. Hôm nay là thứ Tư 11/11/2026 lúc 10:00 giờ Việt Nam; "tuần này" là 09/11–11/11.
/// Thứ Hai 9: O1 bán 10 và 5, O2 bán 30, O3 không bán, nhận 100 bao. Thứ Ba 10: O1 bán 20 lúc 06:30 (23:30 UTC hôm trước), một phiếu 40 bao đã hủy, thêm 1 điểm mới.
/// Thứ Tư 11: O2 bán 7 lúc 08:00. Tuần trước: thứ Ba 3 bán 10; thứ Tư 4 bán 5 lúc 08:00 và 50 lúc 15:00 (sau giờ hiện tại nên không so).
/// </summary>
[Collection(nameof(AppCollection))]
public class DailyReportTests(AppFixture app)
{
    private static DateOnly D(int d) => new(2026, 11, d);
    private static readonly DateOnly Today = D(11);

    private async Task<TravelKit> WeekAsync()
    {
        var k = await TravelKit.CreateAsync(app, day: false);
        await k.VisitAsync(k.Outlets[0], Vn(D(9), 9), 10);
        await k.VisitAsync(k.Outlets[0], Vn(D(9), 15), 5);
        await k.VisitAsync(k.Outlets[1], Vn(D(9), 10), 30);
        await k.VisitAsync(k.Outlets[2], Vn(D(9), 11), 0);
        await k.VisitAsync(k.Outlets[0], Vn(D(10), 6, 30), 20);
        await k.VisitAsync(k.Outlets[1], Vn(D(10), 9), 40, cancelled: true);
        await k.VisitAsync(k.Outlets[1], Vn(D(11), 8), 7);
        await k.VisitAsync(k.Outlets[2], Vn(D(3), 9), 10);
        await k.VisitAsync(k.Outlets[1], Vn(D(4), 8), 5);
        await k.VisitAsync(k.Outlets[1], Vn(D(4), 15), 50);
        var distributor = await app.NewDistributorAsync(k.BranchId);
        await app.ReceiptAsync(k.Rep.Id, distributor, Vn(D(9), 7), (k.ProductId, 100));
        await Db(app, async db =>
        {
            var o = new Outlet { Code = "N" + TestData.Unique(), Name = "Điểm mới thứ Ba", CommuneId = k.CommuneId, AssignedRepId = k.Rep.Id, CreatedById = k.Rep.Id };
            db.Outlets.Add(o);
            await db.SaveChangesAsync();
            // Giờ tạo do máy chủ ghi khi lưu; đặt lại về 14:00 thứ Ba cho cố định
            return await db.Outlets.Where(x => x.Id == o.Id).ExecuteUpdateAsync(x => x.SetProperty(y => y.CreatedAtUtc, Vn(D(10), 14)));
        });
        return k;
    }

    private Task<DailyReport> AsAdminAsync(TravelKit k, DailyRange range = DailyRange.ThisWeek) =>
        app.AsAdminAsync<DailyReportService, DailyReport>((d, s) => d.GetAsync(s, range, k.BranchId, Today));

    [Fact]
    public async Task BR195_daily_rows_by_business_date_compare_same_weekday_last_week_to_same_hour()
    {
        var k = await WeekAsync();
        using var _ = app.Clock.Freeze(Vn(Today, 10));
        var r = await AsAdminAsync(k);
        Assert.Equal((D(9), D(11)), (r.From, r.To));
        Assert.Equal([D(9), D(10), D(11)], r.Days);
        var (mon, tue, wed) = (r.DayRows[0], r.DayRows[1], r.DayRows[2]);
        Assert.Equal((45, 4, 3, 2, 100, 0, 45 * 25_000m, 1), (mon.Cell.Quantity, mon.Cell.Visits, mon.Cell.SoldVisits, mon.Cell.Spread, mon.Cell.Received, mon.Cell.NewOutlets, mon.Cell.Revenue, mon.Cell.Active));
        Assert.Null(mon.Prev);
        Assert.Equal((20, 1, 1, 1), (tue.Cell.Quantity, tue.Cell.Visits, tue.Cell.Spread, tue.Cell.NewOutlets));
        Assert.Equal((10, 100m), (tue.Prev, tue.PctVsPrev));
        Assert.True(wed.IsToday);
        Assert.Equal((7, 5, 40m), (wed.Cell.Quantity, wed.Prev, wed.PctVsPrev));
        // Dòng cộng: điểm rải cả khoảng đếm mỗi điểm một lần (O1, O2), không cộng dồn 2 + 1 + 1
        Assert.Equal((72, 6, 5, 2, 100, 1), (r.Total.Quantity, r.Total.Visits, r.Total.SoldVisits, r.Total.Spread, r.Total.Received, r.Total.NewOutlets));
        var row = Assert.Single(Assert.Single(r.Groups).Reps);
        Assert.Equal(k.Rep.Id, row.RepId);
        Assert.Equal([45, 20, 7], row.Days.Select(c => c.Quantity));
    }

    [Fact]
    public async Task BR222_daily_report_days_match_shared_report_service()
    {
        var k = await WeekAsync();
        using var _ = app.Clock.Freeze(Vn(Today, 10));
        var r = await AsAdminAsync(k, DailyRange.LastWeek);
        Assert.Equal((D(2), D(8)), (r.From, r.To));
        var days = await app.AsAdminAsync<ReportService, IReadOnlyList<SalesRow>>((x, s) => x.SalesSummaryAsync(s, D(2), D(8), SalesGroupBy.Day, k.BranchId));
        Assert.Equal(days.Select(d => (d.Key, d.Quantity)), r.DayRows.Where(d => d.Cell.Quantity > 0).Select(d => (d.Date.ToString("yyyy-MM-dd"), d.Cell.Quantity)));
        Assert.Equal(65, r.Total.Quantity);
        Assert.DoesNotContain(D(8), r.Days); // Chủ nhật không có phiếu thì không có cột
    }

    [Fact]
    public async Task BR51_daily_report_opens_on_assigned_branch_and_other_branch_is_selectable()
    {
        var (k1, k2) = (await WeekAsync(), await WeekAsync());
        var sup = await app.NewSupervisorAsync(k1.BranchId);
        using var _ = app.Clock.Freeze(Vn(Today, 10));
        var r = await app.AsAsync<DailyReportService, DailyReport>(sup.Id, (d, s) => d.GetAsync(s, DailyRange.ThisWeek, k2.BranchId, Today));
        Assert.Equal(k2.BranchId, r.BranchId);
        Assert.Contains(k2.Rep.Id, r.Groups.SelectMany(g => g.Reps).Select(x => x.RepId));
        var c = await app.ClientAsync(sup.PhoneNumber!);
        var mine = WebUtility.HtmlDecode(await c.GetStringAsync("/admin/so-lieu-ngay/bao-cao"));
        Assert.Contains(k1.Rep.FullName, mine);
        Assert.DoesNotContain(k2.Rep.FullName, mine);
        var other = WebUtility.HtmlDecode(await c.GetStringAsync($"/admin/so-lieu-ngay/bao-cao?ph={k2.BranchId}"));
        Assert.Contains(k2.Rep.FullName, other);
        Assert.DoesNotContain(k1.Rep.FullName, other);
        Assert.Contains("Tất cả phân hiệu", mine);
    }

    [Fact]
    public async Task BR195_excel_has_one_row_per_rep_and_day()
    {
        var k = await WeekAsync();
        using var _ = app.Clock.Freeze(Vn(Today, 10));
        var res = await (await app.ClientAsync(M6Kit.Admin)).GetAsync($"/admin/so-lieu-ngay/bao-cao?khoang=tuan-nay&ph={k.BranchId}&handler=Excel");
        Assert.Equal(HttpStatusCode.OK, res.StatusCode);
        Assert.Equal("BaoCaoTheoNgay_2026-11-09_2026-11-11.xlsx", res.Content.Headers.ContentDisposition!.FileNameStar ?? res.Content.Headers.ContentDisposition.FileName);
        using var book = new XLWorkbook(await res.Content.ReadAsStreamAsync());
        var sheet = book.Worksheet(1);
        Assert.Equal("Ngày", sheet.Cell(5, 1).GetString());
        Assert.Equal("Chuyên viên", sheet.Cell(5, 4).GetString());
        var total = sheet.Row(5).CellsUsed().First(c => c.GetString() == "Tổng bán (bao)").Address.ColumnNumber;
        Assert.Equal(["09/11/2026", "10/11/2026", "11/11/2026"], Enumerable.Range(6, 3).Select(r => sheet.Cell(r, 1).GetString()));
        Assert.Equal([45, 20, 7], Enumerable.Range(6, 3).Select(r => sheet.Cell(r, total).GetValue<int>()));
        Assert.Equal("Cộng", sheet.Cell(9, 1).GetString());
        Assert.StartsWith("SUM(", sheet.Cell(9, total).FormulaA1);
    }

    [Fact]
    public async Task BR126_analyst_cells_open_documents_not_journey()
    {
        var k = await WeekAsync();
        using var _ = app.Clock.Freeze(Vn(Today, 10));
        var url = $"/admin/so-lieu-ngay/bao-cao?ph={k.BranchId}";
        var analyst = await (await app.ClientAsync(M6Kit.Analyst)).GetStringAsync(url);
        Assert.DoesNotContain("hanh-trinh", analyst);
        Assert.Contains($"/admin/tra-cuu/phieu-don?From=2026-11-09&amp;To=2026-11-09&amp;cv={k.Rep.Id}", analyst);
        var admin = await (await app.ClientAsync(M6Kit.Admin)).GetStringAsync(url);
        Assert.Contains($"/admin/doi-ngu/{k.Rep.Id}/hanh-trinh?thang=2026-11&amp;ngay=2026-11-09", admin);
    }
}
