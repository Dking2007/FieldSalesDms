using System.Net;
using FieldSalesDms.Web.Domain;
using FieldSalesDms.Web.Services;
using ClosedXML.Excel;
using Microsoft.EntityFrameworkCore;
using static FieldSalesDms.Tests.M6.KpiScenario;

namespace FieldSalesDms.Tests.M6;

/// <summary>ReportService (nguồn số chung, BR-222) và A9 Báo cáo tổng hợp tại /admin/bao-cao (BR-53, 154).</summary>
[Collection(nameof(AppCollection))]
public class ReportTests(AppFixture app)
{
    private static readonly DateOnly From = new(2026, 11, 1), To = new(2026, 11, 30);
    private static DateOnly D(int d) => new(2026, 11, d);

    /// <summary>O1 mua ngày 2 (2 phiếu) và ngày 3, O2 mua ngày 2, O3 không mua ngày 2; thêm 1 phiếu hủy và 1 phiếu cần sửa (không tính).</summary>
    private static async Task<TravelKit> SalesAsync(AppFixture app)
    {
        var k = await TravelKit.CreateAsync(app, day: false);
        await k.VisitAsync(k.Outlets[0], Vn(D(2), 9), 10);
        await k.VisitAsync(k.Outlets[0], Vn(D(2), 15), 5);
        await k.VisitAsync(k.Outlets[0], Vn(D(3), 9), 20);
        await k.VisitAsync(k.Outlets[1], Vn(D(2), 10), 30);
        await k.VisitAsync(k.Outlets[2], Vn(D(2), 11), 0);
        await k.VisitAsync(k.Outlets[2], Vn(D(4), 11), 40, cancelled: true);
        var fix = await k.VisitAsync(k.Outlets[2], Vn(D(5), 11), 50);
        await Db(app, db => db.Visits.Where(v => v.Id == fix).ExecuteUpdateAsync(x => x.SetProperty(v => v.Status, VisitStatus.NeedsFix)));
        return k;
    }

    [Fact]
    public async Task BR154_spread_points_sum_daily_distinct_outlets_with_orders()
    {
        var k = await SalesAsync(app);
        var t = await app.AsAdminAsync<ReportService, SalesTotals>((r, s) => r.TotalsAsync(s, From, To, k.BranchId));
        Assert.Equal(new SalesTotals(65 * 25_000m, 65, 5, 4, 2, 3), t);
        var row = Assert.Single(await app.AsAdminAsync<ReportService, IReadOnlyList<SalesRow>>((r, s) => r.SalesSummaryAsync(s, From, To, SalesGroupBy.Rep, k.BranchId)));
        Assert.Equal((k.Rep.FullName, 65, 5, 4, 2, 3), (row.Name, row.Quantity, row.Visits, row.SoldVisits, row.OutletsWithOrder, row.SpreadPoints));
        var days = await app.AsAdminAsync<ReportService, IReadOnlyList<SalesRow>>((r, s) => r.SalesSummaryAsync(s, From, To, SalesGroupBy.Day, k.BranchId));
        Assert.Equal([("2026-11-02", 45, 4, 2), ("2026-11-03", 20, 1, 1)], days.Select(d => (d.Key, d.Quantity, d.Visits, d.SpreadPoints)));
        var product = Assert.Single(await app.AsAdminAsync<ReportService, IReadOnlyList<SalesRow>>((r, s) => r.SalesSummaryAsync(s, From, To, SalesGroupBy.Product, k.BranchId)));
        Assert.Equal((65, 2, 3), (product.Quantity, product.OutletsWithOrder, product.SpreadPoints));
    }

    [Fact]
    public async Task BR222_BR114_each_rep_vs_same_period_last_year_uses_the_report_numbers_and_sets_no_target()
    {
        var k = await SalesAsync(app);
        await k.VisitAsync(k.Outlets[0], Vn(new DateOnly(2025, 11, 2), 9), 50);
        await k.VisitAsync(k.Outlets[1], Vn(new DateOnly(2025, 11, 20), 9), 100);
        var month = Period.Of(PeriodKind.Month, From);
        var asOf = D(3);
        var r = Assert.Single(await app.AsAdminAsync<ReportService, IReadOnlyList<RepYearOnYear>>((svc, s) => svc.RepsVsLastYearAsync(s, month, asOf, k.BranchId)));
        var table = Assert.Single(await app.AsAdminAsync<ReportService, IReadOnlyList<SalesRow>>((svc, s) => svc.SalesSummaryAsync(s, From, asOf, SalesGroupBy.Rep, k.BranchId)));
        Assert.Equal((k.Rep.Id, table.Quantity), (r.RepId, r.Sold));          // cùng một nguồn với bảng theo chuyên viên
        Assert.Equal((65, 50, 150, 130), (r.Sold, r.LastYearToDate, r.LastYearFull, r.Pct));
        Assert.Equal((decimal)WorkCalendar.Count(From, asOf) / WorkCalendar.Count(From, To), r.Elapsed);
        // Không có mục tiêu hay chỉ tiêu: chỉ số năm nay và năm trước
        Assert.DoesNotContain(typeof(RepYearOnYear).GetProperties(), p => p.Name.Contains("Target") || p.Name.Contains("Quota"));
        var c = await app.ClientAsync(M6Kit.Admin);
        var html = await c.GetStringAsync($"/admin/bao-cao?ky=thang&ngay=2026-11-01&ph={k.BranchId}");
        Assert.Contains("Từng người so với cùng kỳ năm trước", html);
        Assert.Contains("không phải mức phải đạt", html);
    }

    [Fact]
    public async Task BR51_supervisor_report_opens_on_assigned_branch_and_other_branch_is_selectable()
    {
        var (k1, k2) = (await SalesAsync(app), await SalesAsync(app));
        var sup = await app.NewSupervisorAsync(k1.BranchId);
        var rows = await app.AsAsync<ReportService, IReadOnlyList<SalesRow>>(sup.Id, (r, s) => r.SalesSummaryAsync(s, From, To, SalesGroupBy.Rep));
        Assert.Contains(rows, x => x.Key == k1.Rep.Id.ToString());
        Assert.Contains(rows, x => x.Key == k2.Rep.Id.ToString());
        Assert.NotEqual(SalesTotals.Zero, await app.AsAsync<ReportService, SalesTotals>(sup.Id, (r, s) => r.TotalsAsync(s, From, To, k2.BranchId)));
        var c = await app.ClientAsync(sup.PhoneNumber!);
        var mine = await c.GetStringAsync("/admin/bao-cao?ky=thang&ngay=2026-11-01");
        Assert.Contains(k1.Rep.FullName, mine);
        Assert.DoesNotContain(k2.Rep.FullName, mine);
        var other = await c.GetStringAsync($"/admin/bao-cao?ky=thang&ngay=2026-11-01&ph={k2.BranchId}");
        Assert.Contains(k2.Rep.FullName, other);
        Assert.DoesNotContain(k1.Rep.FullName, other);
    }

    [Fact]
    public async Task A5_A9_totals_match_and_exclude_cancelled_visits()
    {
        var k = await SalesAsync(app);
        var a9 = await app.AsAdminAsync<ReportService, SalesTotals>((r, s) => r.TotalsAsync(s, From, To, k.BranchId));
        var a5 = await app.AsAdminAsync<StockService, IReadOnlyList<FlowRow>>((st, s) => st.GetFlowAsync(s, From, To, k.BranchId));
        Assert.Equal(a5.Where(f => f.RepId == k.Rep.Id).Sum(f => f.Sold), a9.Quantity);
        Assert.Equal(65, a9.Quantity);
    }

    [Fact]
    public async Task A9_excel_by_rep_matches_service_and_uses_sum_formula()
    {
        var k = await SalesAsync(app);
        var res = await (await app.ClientAsync(M6Kit.Admin)).GetAsync($"/admin/bao-cao/theo-chuyen-vien?ky=thang&ngay=2026-11-01&ph={k.BranchId}&handler=Excel");
        Assert.Equal(HttpStatusCode.OK, res.StatusCode);
        Assert.Equal($"BaoCao_theo-chuyen-vien_2026-11-01_2026-11-30.xlsx", res.Content.Headers.ContentDisposition!.FileNameStar ?? res.Content.Headers.ContentDisposition.FileName);
        using var book = new XLWorkbook(await res.Content.ReadAsStreamAsync());
        var sheet = book.Worksheet(1);
        Assert.Equal("Chuyên viên", sheet.Cell(5, 1).GetString());
        Assert.Equal(k.Rep.FullName, sheet.Cell(6, 1).GetString());
        Assert.Equal(65, sheet.Cell(6, 2).GetDouble());
        Assert.Equal(1_625_000, sheet.Cell(6, 3).GetDouble());
        Assert.Equal("Cộng", sheet.Cell(7, 1).GetString());
        Assert.StartsWith("SUM(", sheet.Cell(7, 2).FormulaA1);
        Assert.Equal("Times New Roman", sheet.Cell(6, 1).Style.Font.FontName);
    }

    [Fact]
    public async Task A9_page_accessible_to_admin_supervisor_analyst_not_rep()
    {
        foreach (var phone in new[] { M6Kit.Admin, "0912000002", M6Kit.Analyst })
        {
            var c = await app.ClientAsync(phone);
            var html = await c.GetStringAsync("/admin/bao-cao");
            Assert.Contains("Doanh số theo chuyên viên", html);
            Assert.Contains("Báo cáo tùy chọn", html);
            foreach (var slug in new[] { "theo-phan-hieu", "theo-san-pham", "theo-ky", "nhap-tai-cho", "thuc-hien-ke-hoach" })
                Assert.Equal(HttpStatusCode.OK, (await c.GetAsync($"/admin/bao-cao/{slug}?ky=quy&ngay=2026-11-01")).StatusCode);
        }
        Assert.Equal(HttpStatusCode.NotFound, (await (await app.ClientAsync(M6Kit.Admin)).GetAsync("/admin/bao-cao/khong-co")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await (await app.ClientAsync(M6Kit.Admin)).GetAsync("/admin/bao-cao/tuy-chon")).StatusCode);
        var rep = await (await app.ClientAsync("0912000004")).GetAsync("/admin/bao-cao");
        Assert.NotEqual(HttpStatusCode.OK, rep.StatusCode);
    }

    [Fact]
    public async Task A9_menu_points_to_summary_reports_and_keeps_custom_as_tab()
    {
        var html = await (await app.ClientAsync(M6Kit.Admin)).GetStringAsync("/admin/bao-cao/tuy-chon");
        Assert.Contains("href=\"/admin/bao-cao\"", html);
        Assert.Contains("Báo cáo tổng hợp", html);
    }

    [Fact]
    public async Task BR17_plan_execution_and_on_site_rate_rows()
    {
        var k = await TravelKit.CreateAsync(app, day: false);
        await k.PlanAsync(D(2), (D(2), PlanDayType.Field), (D(3), PlanDayType.Field), (D(4), PlanDayType.Restock));
        await k.VisitAsync(k.Outlets[0], Vn(D(2), 9), 10, lat: 21, lng: 105.8);
        await k.VisitAsync(k.Outlets[0], Vn(D(2), 10), 0, flags: VisitFlags.FarFromOutlet, lat: 21, lng: 105.8);
        await k.VisitAsync(k.Outlets[1], Vn(D(5), 10), 0, mode: EntryMode.Backfilled);
        var plan = Assert.Single(await app.AsAdminAsync<ReportService, IReadOnlyList<PlanExecRow>>((r, s) => r.PlanExecutionAsync(s, From, To, k.BranchId)));
        Assert.Equal((2, 1, 50m, 1), (plan.FieldDays, plan.FieldDaysDone, plan.ExecutionPct!.Value, plan.WeeksOnTime));
        var on = Assert.Single(await app.AsAdminAsync<ReportService, IReadOnlyList<OnSiteRow>>((r, s) => r.OnSiteRateAsync(s, From, To, k.BranchId)));
        Assert.Equal((3, 1, 1, 1, 33.3m), (on.Visits, on.OnSite, on.WrongPlace, on.Backfilled, on.OnSitePct!.Value));
    }
}
