using FieldSalesDms.Web.Domain;
using FieldSalesDms.Web.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using static FieldSalesDms.Tests.M6.KpiScenario;

namespace FieldSalesDms.Tests.M6;

/// <summary>Đo từng KPI trên KpiScenario (tháng 11/2037, asOf 30/11), số tính tay như bảng của bản kế hoạch.</summary>
[Collection(nameof(AppCollection))]
public class KpiMeasureTests(AppFixture app)
{
    private async Task<KpiMeasure> MeasureAsync(KpiScenario s, string code, DateOnly? asOf = null, IStockAccuracySource? source = null, Guid? rep = null, int year = Year, int month = Month)
    {
        using var scope = app.Factory.Services.CreateScope();
        var kpi = source is null ? scope.ServiceProvider.GetRequiredService<KpiService>() : ActivatorUtilities.CreateInstance<KpiService>(scope.ServiceProvider, source);
        return (await kpi.MeasureAsync(rep ?? s.Rep.Id, year, month, asOf ?? MonthEnd)).Single(m => m.Code == code);
    }

    private static decimal? Score(KpiMeasure m) => KpiFormulas.Score(m.Actual, m.Target);

    [Fact]
    public async Task BR111_K01_revenue_vs_same_month_last_year()
    {
        var m = await MeasureAsync(await CreateAsync(app), "K01");
        Assert.Equal((7_500_000m, 5_600_000m, KpiTargetSource.SameMonthLastYear), (m.Actual, m.Target, m.TargetSource));
        Assert.Equal(120.00m, Score(m));
    }

    [Fact]
    public async Task BR111_K02_quantity_vs_baseline()
    {
        var m = await MeasureAsync(await CreateAsync(app), "K02");
        Assert.Equal((300m, 280m, 107.14m), (m.Actual, m.Target, Score(m)));
    }

    [Fact]
    public async Task BR183_K01_K02_not_scored_without_one_full_month_of_data()
    {
        var s = await CreateAsync(app, baseline: false);
        var m = await MeasureAsync(s, "K01");
        Assert.Equal((7_500_000m, (decimal?)null, KpiMissing.NoBaseline), (m.Actual, m.Target, m.MissingReason));
        Assert.Null(Score(m));
    }

    [Fact]
    public async Task BR111_K03_new_product_coverage_vs_department_average()
    {
        // Tháng 6/2038: không sản phẩm MỚI nào của test khác; sản phẩm riêng ra mắt 01/05/2038.
        var s = await CreateAsync(app, baseline: false, full: false);
        var other = await CreateAsync(app, baseline: false, full: false);
        var p = await app.NewProductAsync("Mới KPI " + TestData.Unique(), price: 20_000, launchDate: new(2038, 5, 1));
        var asOf = new DateOnly(2038, 6, 30);
        await Db(app, async db =>
        {
            var reason = await db.NoSaleReasons.OrderBy(r => r.Id).Select(r => r.Id).FirstAsync();
            foreach (var (owner, outlet) in s.Outlets.Take(3).Select(o => (s.Rep.Id, o)).Concat(other.Outlets.Take(5).Select(o => (other.Rep.Id, o))))
            {
                var v = new Visit { ClientId = Guid.NewGuid(), RepId = owner, OutletId = outlet, StartedAtUtc = Vn(new(2038, 6, 10), 10), VisitedAtUtc = Vn(new(2038, 6, 10), 10),
                    ReceivedAtUtc = Vn(new(2038, 6, 10), 10), BusinessDate = new(2038, 6, 10), Result = VisitResult.Sold, Status = VisitStatus.Saved, EntryMode = EntryMode.OnSite };
                v.Lines.Add(new VisitLine { ProductId = p.Id, Quantity = 5, UnitPrice = 20_000, Amount = 100_000 });
                db.Visits.Add(v);
            }
            await db.SaveChangesAsync();
            return 0;
        });

        var m = await MeasureAsync(s, "K03", asOf, year: 2038, month: 6);
        var dept = await s.Use<CoverageService, CoverageResult?>(c => c.ForProductAsync(UserScope.System, p.Id, CoverageGroup.Total, asOf));
        Assert.Equal(30m, m.Actual); // 3/10 điểm của R
        Assert.Equal(dept!.Department.Percent, m.Target);
        Assert.True(m.Target > 0);
        Assert.Equal(KpiTargetSource.DepartmentAverage, m.TargetSource);
    }

    [Fact]
    public async Task BR111_K03_dropped_when_no_new_product_or_department_zero()
    {
        var m = await MeasureAsync(await CreateAsync(app), "K03");
        Assert.Equal(KpiMissing.NoNewProduct, m.MissingReason);
        Assert.Null(Score(m));

        var s = await CreateAsync(app, baseline: false, full: false);
        await app.NewProductAsync("Chưa ai mua " + TestData.Unique(), launchDate: new(2039, 2, 1));
        var zero = await MeasureAsync(s, "K03", new(2039, 2, 28), year: 2039, month: 2);
        Assert.Equal(KpiMissing.NoDepartmentCoverage, zero.MissingReason);
    }

    [Fact]
    public async Task BR111_K04_visits_per_working_day()
    {
        var m = await MeasureAsync(await CreateAsync(app), "K04");
        Assert.Equal((2.00m, 15m, 13.33m), (m.Actual, m.Target, Score(m)));
    }

    [Fact]
    public async Task BR111_K05_assigned_outlet_coverage_excludes_closed()
    {
        var m = await MeasureAsync(await CreateAsync(app), "K05");
        Assert.Equal((90m, 90m, 100.00m), (m.Actual, m.Target, Score(m)));
    }

    [Fact]
    public async Task BR111_K06_success_rate()
    {
        var m = await MeasureAsync(await CreateAsync(app), "K06");
        Assert.Equal((62.50m, 60m, 104.17m), (m.Actual, m.Target, Score(m)));
    }

    [Fact]
    public async Task BR111_K07_new_outlets_with_order()
    {
        var m = await MeasureAsync(await CreateAsync(app), "K07");
        Assert.Equal((2m, 5m, 40.00m), (m.Actual, m.Target, Score(m)));
    }

    [Fact]
    public async Task BR111_K08_on_site_without_far_or_no_gps()
    {
        var m = await MeasureAsync(await CreateAsync(app), "K08");
        Assert.Equal((83.33m, 90m, 92.59m), (m.Actual, m.Target, Score(m)));
    }

    [Fact]
    public async Task BR111_K09_day_close_on_time()
    {
        var m = await MeasureAsync(await CreateAsync(app), "K09");
        Assert.Equal((83.33m, 100m, 83.33m), (m.Actual, m.Target, Score(m)));
    }

    [Fact]
    public async Task BR111_K09_close_at_235959_vn_on_time_000001_late()
    {
        var s = await CreateAsync(app, baseline: false, full: false);
        var (d1, d2) = (new DateOnly(Year, Month, 2), new DateOnly(Year, Month, 3));
        await Db(app, async db =>
        {
            db.DayCloses.Add(new DayClose { RepId = s.Rep.Id, BusinessDate = d1, ClosedAtUtc = new DateTime(Year, Month, 2, 16, 59, 59, DateTimeKind.Utc) }); // 23:59:59 giờ VN
            db.DayCloses.Add(new DayClose { RepId = s.Rep.Id, BusinessDate = d2, ClosedAtUtc = new DateTime(Year, Month, 3, 17, 0, 1, DateTimeKind.Utc) });   // 00:00:01 hôm sau
            await db.SaveChangesAsync();
            return 0;
        });
        var m = await MeasureAsync(s, "K09", d2);
        Assert.Equal(50m, m.Actual); // 2 ngày làm việc (2, 3/11), 1 ngày đúng hạn
    }

    [Fact]
    public async Task BR111_K10_plan_on_time_and_execution()
    {
        var m = await MeasureAsync(await CreateAsync(app), "K10");
        Assert.Equal((85.00m, 90m, 94.44m), (m.Actual, m.Target, Score(m))); // (4/5 + 18/20) / 2
    }

    [Fact]
    public async Task BR111_K11_no_requests_is_100()
    {
        var m = await MeasureAsync(await CreateAsync(app), "K11");
        Assert.Equal((100m, 100m, 100.00m), (m.Actual, m.Target, Score(m)));
    }

    [Fact]
    public async Task BR111_K11_supplements_on_time()
    {
        var s = await CreateAsync(app, baseline: false, full: false);
        var admin = await app.UserIdAsync("0912000001");
        await Db(app, async db =>
        {
            // 4 yêu cầu đến hạn trong tháng: 3 bổ sung đúng hạn (kể cả 23:00 đúng ngày hạn, giờ Việt Nam), 1 trễ; 1 yêu cầu hạn tháng sau không tính
            (int Due, DateTime? At)[] rows = [(5, Vn(new(Year, Month, 4), 9)), (10, Vn(new(Year, Month, 10), 23)), (15, Vn(new(Year, Month, 12), 9)), (20, Vn(new(Year, Month, 22), 9))];
            foreach (var (due, at) in rows)
                db.SupplementRequests.Add(new SupplementRequest
                {
                    RepId = s.Rep.Id, CheckCode = ComplianceIssue.MissingPhoto, EntityType = "Visit", EntityId = $"{due}{TestData.Unique()}", Subject = "Phiếu đơn", Message = "Chụp ảnh",
                    DueDate = new(Year, Month, due), Status = SupplementStatus.Responded, RespondedAtUtc = at, CreatedById = admin, CreatedAtUtc = Vn(new(Year, Month, 1), 9),
                });
            db.SupplementRequests.Add(new SupplementRequest
            {
                RepId = s.Rep.Id, CheckCode = ComplianceIssue.DayNotClosed, EntityType = "DayClose", EntityId = $"{Year}-12-02", Subject = "Ngày", Message = "Ký",
                DueDate = new(Year, 12, 2), Status = SupplementStatus.Open, CreatedById = admin, CreatedAtUtc = Vn(new(Year, Month, 28), 9),
            });
            await db.SaveChangesAsync();
            return 0;
        });
        var m = await MeasureAsync(s, "K11");
        Assert.Equal((75m, 100m, 75.00m), (m.Actual, m.Target, Score(m)));
    }

    [Fact]
    public async Task BR111_K12_awaiting_settlement_is_not_scored()
    {
        var m = await MeasureAsync(await CreateAsync(app, baseline: false, full: false), "K12");
        Assert.Equal(((decimal?)null, KpiMissing.AwaitingSettlement), (m.Actual, m.MissingReason));
        Assert.Null(Score(m));
    }

    [Fact]
    public async Task BR111_K12_with_approved_settlement_source()
    {
        var m = await MeasureAsync(await CreateAsync(app, baseline: false, full: false), "K12", source: new FixedCounts([(500, 495), (300, 300)]));
        Assert.Equal((99.38m, 99m), (m.Actual, m.Target)); // 99,375 lưu 2 số lẻ
        Assert.Equal(100.38m, KpiFormulas.Score(99.375m, 99));
    }

    [Fact]
    public async Task BR111_target_override_applies_to_K04_only_for_that_rep()
    {
        var s = await CreateAsync(app);
        var other = await CreateAsync(app);
        await Db(app, async db =>
        {
            db.KpiTargets.Add(new KpiTarget { RepId = s.Rep.Id, Year = Year, Month = Month, KpiCode = "K04", Target = 10 });
            await db.SaveChangesAsync();
            return 0;
        });
        var m = await MeasureAsync(s, "K04");
        Assert.Equal((10m, 20.00m, KpiTargetSource.RepOverride), (m.Target, Score(m), m.TargetSource));
        Assert.Equal(15m, (await MeasureAsync(other, "K04")).Target);
    }

    [Fact]
    public async Task BR02_visit_at_0630_vn_counts_in_vn_business_date()
    {
        var s = await CreateAsync(app, baseline: false, full: false);
        // 06:30 sáng 01/11 giờ VN = 23:30Z ngày 31/10
        await s.AddVisitsAsync([new(s.Outlets[0], MonthStart, 4, 25_000, AtUtc: new DateTime(Year, 10, 31, 23, 30, 0, DateTimeKind.Utc))]);
        Assert.Equal(100_000m, (await MeasureAsync(s, "K01")).Actual);
    }

    [Fact]
    public async Task BR111_cancelled_and_needs_fix_visits_not_counted()
    {
        var s = await CreateAsync(app, baseline: false, full: false);
        await s.AddVisitsAsync([new(s.Outlets[0], new(Year, Month, 2), 4, 25_000), new(s.Outlets[1], new(Year, Month, 2), 4, 25_000, Cancelled: true)]);
        await Db(app, db => db.Visits.Where(v => v.OutletId == s.Outlets[0]).ExecuteUpdateAsync(x => x.SetProperty(v => v.Status, VisitStatus.NeedsFix)));
        Assert.Equal(0m, (await MeasureAsync(s, "K01")).Actual);
        Assert.Equal(0m, (await MeasureAsync(s, "K06")).Actual);
    }

    private sealed class FixedCounts(IReadOnlyList<(int Book, int Counted)> lines) : IStockAccuracySource
    {
        public Task<IReadOnlyList<(int Book, int Counted)>?> GetApprovedLinesAsync(Guid repId, int year, int month, CancellationToken ct) =>
            Task.FromResult<IReadOnlyList<(int Book, int Counted)>?>(lines);
    }
}
