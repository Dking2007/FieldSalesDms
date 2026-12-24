using FieldSalesDms.Tests.M4;
using FieldSalesDms.Web.Domain;
using FieldSalesDms.Web.Services;
using ClosedXML.Excel;
using Microsoft.EntityFrameworkCore;
using static FieldSalesDms.Tests.M7.M7Kit;

namespace FieldSalesDms.Tests.M7;

/// <summary>Báo cáo tổng hợp tháng (BR-74) và cờ dồn cuối tháng (BR-156, BR-183). Cờ: tháng 2/2025 (24 ngày làm việc Thứ Hai–Thứ Bảy).</summary>
[Collection(nameof(AppCollection))]
public class MonthSummaryTests(AppFixture app)
{
    private static List<DateOnly> WorkingDaysFeb2025()
    {
        var list = new List<DateOnly>();
        for (var d = new DateOnly(2025, 2, 1); d.Month == 2; d = d.AddDays(1)) if (d.DayOfWeek != DayOfWeek.Sunday) list.Add(d);
        return list;
    }

    private async Task<AppUser> RepWithDailyAsync(Func<int, int> qtyOfIndex)
    {
        var rep = await app.NewRepAsync();
        var o = await app.NewOutletAtAsync(rep.Id);
        var p = (await app.NewProductAsync()).Id;
        var days = WorkingDaysFeb2025();
        Assert.Equal(24, days.Count);
        for (var i = 0; i < days.Count; i++) await app.InsertVisitAsync(rep.Id, o, lines: [(p, qtyOfIndex(i))], visitedAtUtc: Vn(2025, 2, days[i].Day, 9));
        return rep;
    }

    private async Task<IReadOnlyList<MonthEndSpike>> SpikesAsync(DateTime now, int y, int m)
    {
        using var _ = app.Clock.Freeze(now);
        return await app.AsUser<MonthSummaryService, IReadOnlyList<MonthEndSpike>>(await app.UserIdAsync(Analyst), (svc, s) => svc.GetMonthEndSpikesAsync(s, y, m));
    }

    [Fact]
    public async Task BR156_spike_flagged_when_last5_avg_exceeds_ratio()
    {
        int[] last = [500, 520, 480, 560, 540];
        var rep = await RepWithDailyAsync(i => i < 19 ? 250 : last[i - 19]);
        var spike = Assert.Single(await SpikesAsync(Vn(2025, 3, 3, 9), 2025, 2), x => x.RepId == rep.Id);
        Assert.Equal(520, spike.Last5DailyAvg);
        Assert.Equal(306.25, spike.MonthDailyAvg);
        Assert.Equal(1.70, spike.Ratio);
    }

    [Fact]
    public async Task BR156_flat_month_not_flagged()
    {
        var rep = await RepWithDailyAsync(_ => 300);
        Assert.DoesNotContain(await SpikesAsync(Vn(2025, 3, 3, 9), 2025, 2), x => x.RepId == rep.Id);
    }

    [Fact]
    public async Task BR183_spike_not_computed_for_running_month()
    {
        await RepWithDailyAsync(i => i < 19 ? 250 : 900);
        Assert.Empty(await SpikesAsync(Vn(2025, 2, 28, 15), 2025, 2));
    }

    private async Task<MonthSummary> SummaryAsync(int y, int m, int? branchId)
    {
        using var _ = app.Clock.Freeze(Vn(y, m, 1).AddMonths(1).AddDays(3));
        return await app.AsUser<MonthSummaryService, MonthSummary>(await app.UserIdAsync(Analyst), (svc, s) => svc.GetMonthSummaryAsync(s, y, m, branchId));
    }

    [Fact]
    public async Task BR74_summary_totals_equal_sum_of_branches_and_settlements()
    {
        var demo = await app.SettlementDemoAsync();
        using (app.Clock.Freeze(Vn(2024, 4, 3, 9)))
            await app.AsUser<SettlementService, MonthlySettlement>(await app.UserIdAsync(Analyst), (svc, _) => svc.CreateOrRefreshDraftAsync(demo.Rep.Id, 2024, 3));
        var a = await SummaryAsync(2024, 3, null);
        Assert.Equal(a.Activity.Sum(x => x.Visits), a.Totals.Visits);
        Assert.Equal(a.Activity.Sum(x => x.Revenue), a.Totals.Revenue);
        Assert.Equal(a.Activity.Sum(x => x.Quantity), a.Totals.Quantity);
        Assert.Equal(a.Activity.Sum(x => x.Reps), a.Totals.Reps);
        Assert.Equal(a.RepStock.Sum(x => x.Sold), a.BranchStock.Sum(x => x.Sold));

        var row = Assert.Single(a.RepStock, r => r.Key == demo.Rep.Id.ToString());
        var lines = await app.Db(db => db.MonthlySettlementLines.Where(l => l.MonthlySettlement.RepId == demo.Rep.Id).ToListAsync());
        Assert.True(row.FromSettlement);
        Assert.Equal((lines.Sum(l => l.Opening), lines.Sum(l => l.Received), lines.Sum(l => l.Sold), lines.Sum(l => l.BookClosing), lines.Sum(l => l.Difference)),
            (row.Opening, row.Received, row.Sold, row.BookClosing, row.Difference));
        Assert.Equal(788 + 96, row.Sold);
    }

    [Fact]
    public async Task BR74_on_site_rate()
    {
        var branch = await app.NewBranchAsync();
        var rep = await app.NewRepAsync(branch);
        var o = await app.NewOutletAtAsync(rep.Id);
        var p = (await app.NewProductAsync()).Id;
        var ids = new List<int>();
        for (var i = 0; i < 10; i++) ids.Add(await app.InsertVisitAsync(rep.Id, o, lines: [(p, 10)], visitedAtUtc: Vn(2024, 9, 3 + i)));
        await app.Db(db => db.Visits.Where(v => ids.Take(2).Contains(v.Id)).ExecuteUpdateAsync(x => x.SetProperty(v => v.EntryMode, EntryMode.Backfilled)));

        var a = await SummaryAsync(2024, 9, branch);
        var row = Assert.Single(a.Activity);
        Assert.Equal(80.0m, row.OnSitePct);
        Assert.Equal((10, 100, 1, 10), (row.Visits, row.Quantity, row.OutletsWithOrders, row.SpreadPoints));
        Assert.Equal(80.0m, a.Totals.OnSitePct);
        var stock = Assert.Single(a.RepStock);
        Assert.False(stock.FromSettlement);
        Assert.Equal(100, stock.Sold);
    }

    [Fact]
    public async Task BR74_summary_excel_has_total_row()
    {
        var demo = await app.SettlementDemoAsync();
        var a = await SummaryAsync(2024, 3, demo.Rep.BranchId);
        using var book = new XLWorkbook(new MemoryStream(ExcelExportService.MonthSummary(a)));
        var sheet = book.Worksheet("Tổng hợp");
        var total = sheet.RowsUsed().First(r => r.Cell(1).GetString() == "Toàn phòng");
        Assert.Equal(a.Totals.Visits, total.Cell(3).GetValue<int>());
        var reps = book.Worksheet("Theo chuyên viên");
        var last = reps.RowsUsed().Last();
        Assert.Equal("Toàn phòng", last.Cell(1).GetString());
        Assert.True(last.Cell(5).HasFormula);
        Assert.Equal(a.RepStock.Sum(r => r.Received), last.Cell(4).GetValue<int>());
    }
}
