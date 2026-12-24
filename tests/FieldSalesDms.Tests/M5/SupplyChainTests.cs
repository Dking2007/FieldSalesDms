using System.Net;
using FieldSalesDms.Web.Domain;
using FieldSalesDms.Web.Services;
using FieldSalesDms.Tests.M4;
using static FieldSalesDms.Tests.M5.ChainKit;

namespace FieldSalesDms.Tests.M5;

[Collection(nameof(AppCollection))]
public class SupplyChainTests(AppFixture app)
{
    private const string AdminPhone = "0912000001";
    private static readonly DateOnly Nov1 = new(2026, 11, 1), Nov30 = new(2026, 11, 30);

    private async Task<ChainSummary> Chain(ChainFilter f, string phone = AdminPhone) =>
        await app.AsUser<SupplyChainService, ChainSummary>(await app.UserIdAsync(phone), (svc, s) => svc.GetAsync(s, f));

    /// <summary>Nhà phân phối ở phân hiệu A: xuất 1.000, báo bán ra 800 (01–30/11), chuyên viên nhập 500, bán 450 trong tháng 11.</summary>
    private async Task<(int Distributor, Product Product, AppUser Rep)> NovemberAsync(int received = 500)
    {
        var p = await app.NewProductAsync("Chuỗi " + TestData.Unique());
        var d = await app.NewDistributorAsync(activatedOn: new(2026, 1, 1));
        var rep = await app.NewRepAsync();
        var outlet = await app.NewOutletAtAsync(rep.Id);
        await app.ShipAsync(d, p.Id, new(2026, 11, 3), 600);
        await app.ShipAsync(d, p.Id, new(2026, 11, 20), 400);
        await app.ReportAsync(d, p.Id, Nov1, Nov30, 800);
        await app.ReceiptAsync(rep.Id, d, Vn(2026, 11, 5), (p.Id, received));
        await app.SellAsync(rep.Id, outlet, Vn(2026, 11, 6), (p.Id, 200));
        await app.SellAsync(rep.Id, outlet, Vn(2026, 11, 25), (p.Id, 250));
        return (d, p, rep);
    }

    [Fact]
    public async Task BR186_chain_four_numbers_for_period()
    {
        var (_, p, _) = await NovemberAsync();
        var c = await Chain(new(Nov1, Nov30, ProductId: p.Id));
        Assert.Equal((1000L, 800L, 500L, 450L, 300L), (c.CompanyShipped, c.DistributorSold, c.RepReceived, c.RepSold, c.OtherChannel));
        Assert.Equal(50, c.RepOnHand);
        Assert.Equal(1, c.SoldOutlets);
        var dec = await Chain(new(new(2026, 12, 1), new(2026, 12, 15), ProductId: p.Id));
        Assert.Equal((0L, 0L, 0L, 0L), (dec.CompanyShipped, dec.DistributorSold, dec.RepReceived, dec.RepSold));
        Assert.Equal(50, dec.RepOnHand);
    }

    [Fact]
    public async Task BR186_partial_distributor_report_is_excluded_and_counted()
    {
        var p = await app.NewProductAsync("Chuỗi " + TestData.Unique());
        var d = await app.NewDistributorAsync();
        await app.ReportAsync(d, p.Id, new(2026, 11, 15), new(2026, 12, 15), 900);
        var c = await Chain(new(Nov1, Nov30, ProductId: p.Id));
        Assert.Equal((0L, 1), (c.DistributorSold, c.ExcludedPartialReports));
        var row = Assert.Single(c.Rows, r => r.DistributorId == d);
        Assert.Null(row.Sold);
        Assert.Null(row.OtherChannel);
    }

    [Fact]
    public async Task BR190_distributor_stock_and_department_share()
    {
        var (d, p, _) = await NovemberAsync();
        await app.OpeningAsync(d, p.Id, new(2026, 10, 31), 200);
        var c = await Chain(new(Nov1, Nov30, ProductId: p.Id));
        var row = Assert.Single(c.Rows, r => r.DistributorId == d);
        Assert.Equal((1000L, 800L, 500L, 400L), (row.Shipped, row.Sold!.Value, row.RepReceived, row.Stock));
        Assert.Equal(0.625m, row.DepartmentShare);
        Assert.Equal(15m, row.DaysOfSupply); // 400 / (800 / 30)
        Assert.Equal(300, row.OtherChannel);
        Assert.DoesNotContain(row.Flags, f => f is ChainFlag.Mismatch or ChainFlag.OverStock);
    }

    [Fact]
    public async Task BR190_rep_received_more_than_reported_sold_flags_mismatch()
    {
        var (d, p, _) = await NovemberAsync(received: 900);
        var c = await Chain(new(Nov1, Nov30, ProductId: p.Id));
        var row = Assert.Single(c.Rows, r => r.DistributorId == d);
        Assert.Contains(ChainFlag.Mismatch, row.Flags);
        Assert.Equal(-100, row.OtherChannel);
        Assert.Equal(-100, c.OtherChannel); // BR-222: hiện "lệch 100 bao", không giấu bằng số 0
    }

    [Fact]
    public async Task BR190_overstock_flag_when_stock_exceeds_30_days_of_sales()
    {
        var (d, p, _) = await NovemberAsync();
        await app.OpeningAsync(d, p.Id, new(2026, 10, 31), 1000); // còn 1.200 bao, bán 800 / 30 ngày → đủ bán 45 ngày
        var row = Assert.Single((await Chain(new(Nov1, Nov30, ProductId: p.Id))).Rows, r => r.DistributorId == d);
        Assert.Equal(45m, row.DaysOfSupply);
        Assert.Contains(ChainFlag.OverStock, row.Flags);
    }

    [Fact]
    public async Task BR190_report_overdue_flag_after_10_days()
    {
        var p = await app.NewProductAsync("Chuỗi " + TestData.Unique());
        var d = await app.NewDistributorAsync(activatedOn: new(2026, 1, 1));
        await app.ReportAsync(d, p.Id, new(2026, 10, 1), new(2026, 10, 31), 100);
        var f = new ChainFilter(new(2026, 12, 1), new(2026, 12, 10), ProductId: p.Id);
        using (app.Clock.Freeze(Vn(2026, 12, 10)))
            Assert.DoesNotContain(ChainFlag.ReportOverdue, Assert.Single((await Chain(f)).Rows, r => r.DistributorId == d).Flags);
        using (app.Clock.Freeze(Vn(2026, 12, 11)))
            Assert.Contains(ChainFlag.ReportOverdue, Assert.Single((await Chain(f with { To = new(2026, 12, 11) })).Rows, r => r.DistributorId == d).Flags);
    }

    [Fact]
    public async Task BR186_province_filter()
    {
        var (d, p, _) = await NovemberAsync();
        var other = await app.NewDistributorAsync(app.BranchBId);
        await app.ShipAsync(other, p.Id, new(2026, 11, 10), 70);
        var (ls, nb) = (await app.ProvinceIdAsync("Lạng Sơn"), await app.ProvinceIdAsync("Ninh Bình"));
        var lang = await Chain(new(Nov1, Nov30, ls, p.Id));
        Assert.Equal((1000L, 450L), (lang.CompanyShipped, lang.RepSold));
        Assert.DoesNotContain(lang.Rows, r => r.DistributorId == other);
        var ninh = await Chain(new(Nov1, Nov30, nb, p.Id));
        Assert.Equal((70L, 0L, 0L), (ninh.CompanyShipped, ninh.RepSold, ninh.RepReceived));
        Assert.Equal([other], ninh.Rows.Where(r => r.Shipped > 0).Select(r => r.DistributorId));
        Assert.Equal(1070, (await Chain(new(Nov1, Nov30, ProductId: p.Id))).CompanyShipped);
    }

    [Fact]
    public async Task BR186_twelve_weeks_end_with_week_of_end_date()
    {
        var (_, p, _) = await NovemberAsync();
        var c = await Chain(new(Nov1, Nov30, ProductId: p.Id));
        Assert.Equal(12, c.Weeks12.Count);
        Assert.Equal(new DateOnly(2026, 11, 30), c.Weeks12[^1].WeekStart); // 30/11/2026 là Thứ Hai
        Assert.Equal(1000, c.Weeks12.Sum(w => w.Shipped));
        Assert.Equal((500L, 450L), (c.Weeks12.Sum(w => w.RepReceived), c.Weeks12.Sum(w => w.RepSold)));
    }

    [Fact]
    public async Task A36_chain_page_shows_four_tiers_and_needs_reports_view()
    {
        var (_, p, _) = await NovemberAsync();
        var html = WebUtility.HtmlDecode(await (await app.ClientAsync(AdminPhone)).GetStringAsync($"/admin/hang-hoa/chuoi-hang?tu=2026-11-01&den=2026-11-30&sp={p.Id}"));
        foreach (var text in new[] { "Công ty xuất", "Nhà phân phối bán ra", "Chuyên viên nhập", "Chuyên viên bán", "1.000", "Kênh khác", "Tỷ trọng phòng", "Báo cáo tùy chọn" })
            Assert.Contains(text, html);
        Assert.DoesNotMatch(@"\bBR-\d", html);

        var rep = await (await app.ClientAsync("0912000004")).GetAsync("/admin/hang-hoa/chuoi-hang");
        Assert.NotEqual(HttpStatusCode.OK, rep.StatusCode);
        var sup = await app.NewUserAsync(AppRoles.Supervisor);
        await app.AsUser<PermissionService, string?>(await app.UserIdAsync(AdminPhone), (perms, _) => perms.SetUserPermissionAsync(sup.Id, Perm.ReportsView, false, null, "Thử"));
        var denied = await (await app.ClientAsync(sup.UserName!)).GetAsync("/admin/hang-hoa/chuoi-hang");
        Assert.StartsWith("/account/access-denied", denied.Headers.Location!.PathAndQuery);
    }
}
