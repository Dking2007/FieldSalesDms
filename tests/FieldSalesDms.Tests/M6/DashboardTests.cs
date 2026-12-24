using System.Net;
using FieldSalesDms.Tests.M5;
using FieldSalesDms.Web.Domain;
using FieldSalesDms.Web.Services;
using Microsoft.EntityFrameworkCore;
using static FieldSalesDms.Tests.M6.KpiScenario;

namespace FieldSalesDms.Tests.M6;

/// <summary>
/// A1 Tổng quan (/admin/tong-quan). Mỗi test dựng phân hiệu mới và xem bằng Giám sát của phân hiệu đó với bộ lọc chọn sẵn là phân hiệu được giao (BR-51),
/// nên số không lẫn dữ liệu test khác.
/// </summary>
[Collection(nameof(AppCollection))]
public class DashboardTests(AppFixture app)
{
    private static readonly DateOnly Today = new(2026, 11, 18); // thứ Tư
    private static readonly Period November = Period.Of(PeriodKind.Month, Today);

    private async Task<(TravelKit Kit, AppUser Sup)> KitAsync()
    {
        var k = await TravelKit.CreateAsync(app, day: false);
        return (k, await app.NewSupervisorAsync(k.BranchId));
    }

    private Task<DashboardView> ViewAsync(Guid userId, int hour = 15, Period? p = null)
    {
        var clock = app.Clock.Freeze(Vn(Today, hour));
        return Run();
        async Task<DashboardView> Run()
        {
            using (clock) return await app.AsAsync<DashboardService, DashboardView>(userId, (d, s) => d.GetAsync(s.OnlyBranch(s.DefaultBranchId), p ?? November, Today));
        }
    }

    [Fact]
    public async Task A1_tiles_compare_with_previous_period_to_same_day()
    {
        var (k, sup) = await KitAsync();
        await k.VisitAsync(k.Outlets[0], Vn(new(2026, 11, 3), 9), 150);
        await k.VisitAsync(k.Outlets[1], Vn(new(2026, 11, 18), 9), 250);
        await k.VisitAsync(k.Outlets[0], Vn(new(2026, 10, 10), 9), 320);
        await k.VisitAsync(k.Outlets[0], Vn(new(2026, 10, 25), 9), 999); // sau 18/10: không tính vào kỳ trước
        var v = await ViewAsync(sup.Id);
        var qty = v.Tiles.Single(t => t.Label == "Sản lượng");
        Assert.Equal((400m, 25.0m), (qty.Value, qty.PctVsPrevious!.Value));
        Assert.Equal(400m * 25_000, v.Tiles.Single(t => t.Label == "Doanh thu").Value);
        Assert.Equal(1, v.Tiles.Single(t => t.Label == "Đang hoạt động").Value);
        Assert.Equal(Today, v.To);
    }

    [Fact]
    public async Task BR183_pace_hidden_without_52_weeks_of_data()
    {
        var (k, sup) = await KitAsync();
        await k.VisitAsync(k.Outlets[0], Vn(new(2026, 1, 5), 9), 100);
        await k.VisitAsync(k.Outlets[0], Vn(new(2026, 11, 3), 9), 100);
        Assert.Null((await ViewAsync(sup.Id)).Pace);
        var html = await (await app.ClientAsync(sup.PhoneNumber!)).GetStringAsync("/admin/tong-quan");
        Assert.Contains("Chưa đủ 1 năm dữ liệu để so cùng kỳ", html);
    }

    [Fact]
    public async Task A1_pace_projection()
    {
        var (k, sup) = await KitAsync();
        await k.VisitAsync(k.Outlets[0], Vn(new(2025, 11, 10), 9), 5_000);
        await k.VisitAsync(k.Outlets[0], Vn(new(2026, 11, 3), 9), 1_000);
        await k.VisitAsync(k.Outlets[1], Vn(new(2026, 11, 17), 9), 2_000);
        var pace = (await ViewAsync(sup.Id)).Pace;
        Assert.NotNull(pace);
        Assert.Equal((3_000m, 5_000m, 5_000m, 100m), (pace.SoldToDate, pace.LastYearToSameDay, pace.LastYearFullMonth, pace.ProjectedPct));
        Assert.Equal(15, WorkCalendar.Count(November.From, Today));
        Assert.Equal(25, WorkCalendar.Count(November.From, November.To));
        // Câu đầu trang: dự kiến cả tháng 3.000 / 15 × 25 = 5.000 bao; muốn bằng năm trước cần (5.000 − 3.000) / 10 = 200 bao mỗi ngày còn lại
        Assert.Equal((5_000m, 200m), (pace.ProjectedQuantity, pace.NeededPerDay));
        var c = await app.ClientAsync(sup.PhoneNumber!);
        string html;
        using (app.Clock.Freeze(Vn(Today, 15))) html = System.Net.WebUtility.HtmlDecode(await c.GetStringAsync("/admin/tong-quan"));
        Assert.Contains("dự kiến bằng", html);
        Assert.Contains("10 ngày làm việc còn lại", html);
    }

    [Fact]
    public async Task A1_branch_table_closed_days_pct()
    {
        var (k, sup) = await KitAsync();
        var rep2 = await app.NewRepAsync(k.BranchId);
        var days = WorkCalendar.Days(November.From, Today).ToList();
        Assert.Equal(15, days.Count);
        foreach (var d in days) await k.CloseAsync(d);
        await Db(app, async db =>
        {
            db.DayCloses.AddRange(days.Take(12).Select(d => new DayClose { RepId = rep2.Id, BusinessDate = d, ClosedAtUtc = Vn(d, 18) }));
            return await db.SaveChangesAsync();
        });
        var row = Assert.Single((await ViewAsync(sup.Id)).Branches);
        Assert.Equal((k.BranchId, 90.0m), (row.BranchId, row.ClosedDaysPct));
        Assert.StartsWith($"/admin/dieu-hanh/phan-hieu/{k.BranchId}?ky=thang", row.Href);
    }

    [Fact]
    public async Task A1_product_trend_has_12_weeks_ending_last_week()
    {
        var (k, sup) = await KitAsync();
        await k.VisitAsync(k.Outlets[0], Vn(new(2026, 8, 25), 9), 10);
        await k.VisitAsync(k.Outlets[0], Vn(new(2026, 11, 14), 9), 30);
        await k.VisitAsync(k.Outlets[0], Vn(new(2026, 11, 16), 9), 70); // tuần này: chưa hết, không vào biểu đồ
        var t = (await ViewAsync(sup.Id)).Trend;
        Assert.Equal(12, t.Weeks.Count);
        Assert.Equal((new DateOnly(2026, 8, 24), new DateOnly(2026, 11, 9)), (t.Weeks[0], t.Weeks[^1]));
        var series = Assert.Single(t.Series, x => x.ProductId == k.ProductId);
        Assert.Equal(10, series.Quantities[0]);
        Assert.Equal(30, series.Quantities[^1]);
        Assert.Equal(40, series.Quantities.Sum());
    }

    [Fact]
    public async Task BR27_dashboard_low_stock_alert_uses_stock_service()
    {
        var (k, sup) = await KitAsync();
        var dist = await app.NewDistributorAsync(k.BranchId);
        await app.ReceiptAsync(k.Rep.Id, dist, Vn(new(2026, 10, 26), 8), (k.ProductId, 130));
        foreach (var d in new[] { 2, 5, 9, 12, 16 }) await k.VisitAsync(k.Outlets[d % 3], Vn(new(2026, 11, d), 9), 24);
        var v = await ViewAsync(sup.Id);
        IReadOnlyList<FlowRow> flow;
        using (app.Clock.Freeze(Vn(Today, 15))) flow = await app.AsAsync<StockService, IReadOnlyList<FlowRow>>(sup.Id, (st, s) => st.GetFlowAsync(s, Today, Today, k.BranchId));
        Assert.Equal(StockLevel.Low, Assert.Single(flow).Level);
        var alert = Assert.Single(v.Alerts, a => a.Kind == AlertKind.LowStock);
        Assert.Contains(k.Rep.FullName, alert.Text);
        Assert.Contains("còn 10 bao", alert.Text);
        Assert.Equal(10, v.Tiles.Single(t => t.Label == "Hàng trên tay").Value);
    }

    [Fact]
    public async Task A1_no_visit_today_alert_after_10am_vn_only_for_field_plan_days()
    {
        var (k, sup) = await KitAsync();
        var idle = await app.NewRepAsync(k.BranchId);
        var busy = k.Rep;
        await k.PlanAsync(new(2026, 11, 16), (Today, PlanDayType.Field));
        await Db(app, async db =>
        {
            foreach (var (rep, type) in new[] { (idle.Id, PlanDayType.Field), ((await app.NewRepAsync(k.BranchId)).Id, PlanDayType.Restock) })
            {
                var plan = new WeeklyPlan { RepId = rep, WeekStart = new(2026, 11, 16), Status = PlanStatus.Submitted, SubmittedAtUtc = Vn(new(2026, 11, 15), 8) };
                plan.Days.Add(new PlanDay { Date = Today, DayType = type });
                db.WeeklyPlans.Add(plan);
            }
            return await db.SaveChangesAsync();
        });
        await k.VisitAsync(k.Outlets[0], Vn(Today, 8), 5);

        Assert.DoesNotContain((await ViewAsync(sup.Id, hour: 9)).Alerts, a => a.Kind == AlertKind.NoVisitToday);
        var after = (await ViewAsync(sup.Id, hour: 11)).Alerts.Where(a => a.Kind == AlertKind.NoVisitToday).ToList();
        var only = Assert.Single(after);
        Assert.Contains(idle.FullName, only.Text);
        Assert.DoesNotContain(busy.FullName, only.Text);
    }

    [Fact]
    public async Task A1_branch_decline_alert_when_last_4_weeks_drop_more_than_10_pct()
    {
        var (k, sup) = await KitAsync();
        await k.VisitAsync(k.Outlets[0], Vn(new(2026, 9, 21), 9), 100); // 4 tuần trước đó: 21/09–18/10
        await k.VisitAsync(k.Outlets[0], Vn(new(2026, 10, 20), 9), 80);  // 4 tuần gần nhất: 19/10–15/11
        var alert = Assert.Single((await ViewAsync(sup.Id)).Alerts, a => a.Kind == AlertKind.BranchDecline);
        Assert.Contains("giảm 20%", alert.Text);
    }

    [Fact]
    public async Task BR118_analyst_dashboard_has_no_kpi_block()
    {
        var analyst = await app.UserIdAsync(M6Kit.Analyst);
        Assert.Null((await ViewAsync(analyst)).Kpi);
        var html = await (await app.ClientAsync(M6Kit.Analyst)).GetStringAsync("/admin/tong-quan");
        Assert.DoesNotContain("Điểm KPI tháng", html);
        Assert.NotNull((await ViewAsync(await app.UserIdAsync(M6Kit.Admin))).Kpi);
        Assert.Contains("Điểm KPI tháng", await (await app.ClientAsync(M6Kit.Admin)).GetStringAsync("/admin/tong-quan"));
        var rep = await (await app.ClientAsync("0912000004")).GetAsync("/admin/tong-quan");
        Assert.NotEqual(HttpStatusCode.OK, rep.StatusCode);
    }

    [Fact]
    public async Task BR51_supervisor_dashboard_opens_on_assigned_branch_and_all_branches_shows_others()
    {
        var (k1, sup) = await KitAsync();
        var (k2, _) = await KitAsync();
        await k1.VisitAsync(k1.Outlets[0], Vn(new(2026, 11, 3), 9), 7);
        await k2.VisitAsync(k2.Outlets[0], Vn(new(2026, 11, 3), 9), 500);
        var v = await ViewAsync(sup.Id);
        Assert.Equal([k1.BranchId], v.Branches.Select(b => b.BranchId));
        Assert.Equal(7, v.Tiles.Single(t => t.Label == "Sản lượng").Value);
        Assert.Null(v.Kpi);
        using var _ = app.Clock.Freeze(Vn(Today, 15));
        var all = await app.AsAsync<DashboardService, DashboardView>(sup.Id, (d, s) => d.GetAsync(s, November, Today));
        Assert.Contains(all.Branches, b => b.BranchId == k2.BranchId);
        var c = await app.ClientAsync(sup.PhoneNumber!);
        Assert.Contains("Tất cả phân hiệu", await c.GetStringAsync("/admin/tong-quan"));
    }
}
