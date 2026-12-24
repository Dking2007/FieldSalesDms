using System.Net;
using FieldSalesDms.Web.Data;
using FieldSalesDms.Web.Domain;
using FieldSalesDms.Web.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace FieldSalesDms.Tests;

[Collection(nameof(AppCollection))]
public class DistributorLedgerTests(AppFixture app)
{
    private const string Supervisor = "0912000002";
    private static readonly LedgerSettings Limits = new(OverStockDays: 30, ReportDueDays: 10);

    private static LedgerFigures Compute(int opening = 1000, int shipped = 3000, int sold = 2500, int received = 0, int days = 30, DateOnly? lastTo = null, DateOnly? activated = null, DateOnly? today = null) =>
        DistributorLedgerService.Compute(new(opening, shipped, sold, received, days, lastTo, activated), Limits, today ?? new(2026, 12, 15));

    [Fact]
    public void BR190_stock_equals_opening_plus_shipped_minus_sold() => Assert.Equal(1500, Compute().Stock);

    [Fact]
    public void BR190_team_share_and_other_channel()
    {
        Assert.Equal((0.8, 500), (Compute(received: 2000).TeamShare, Compute(received: 2000).OtherChannel));
        Assert.Null(Compute(sold: 0).TeamShare);
    }

    [Fact]
    public void BR190_gap_flag_when_reps_received_more_than_sold() => Assert.Equal((true, false), (Compute(received: 2600).Gap, Compute(received: 2500).Gap));

    [Fact]
    public void BR190_overstock_flag() => Assert.Equal((true, false, false), (Compute(opening: 2100).OverStock, Compute().OverStock, Compute(sold: 0).OverStock));

    [Fact]
    public void BR190_report_late_flag()
    {
        Assert.True(Compute(lastTo: new(2026, 10, 31), today: new(2026, 12, 11)).ReportLate);
        Assert.False(Compute(lastTo: new(2026, 10, 31), today: new(2026, 12, 10)).ReportLate);
        Assert.False(Compute(lastTo: new(2026, 11, 30), today: new(2026, 12, 20)).ReportLate);
        Assert.True(Compute(activated: new(2026, 10, 1), today: new(2026, 12, 11)).ReportLate);
        Assert.False(Compute(activated: new(2026, 12, 1), today: new(2026, 12, 11)).ReportLate);
    }

    private async Task<(int Distributor, Product Product)> SeedAsync()
    {
        var p = await app.NewProductAsync();
        var d = await app.NewDistributorAsync(activatedOn: new(2026, 10, 1));
        using var scope = app.Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var by = await app.UserIdAsync(Supervisor);
        db.DistributorOpeningStocks.AddRange(
            new DistributorOpeningStock { DistributorId = d, ProductId = p.Id, AsOf = new(2026, 10, 31), Quantity = 400 }, new DistributorOpeningStock { DistributorId = d, ProductId = p.Id, AsOf = new(2026, 11, 30), Quantity = 1000 });
        foreach (var (day, n, deleted) in new[] { (5, 3000, false), (6, 500, true) })
            db.DistributorShipments.Add(new DistributorShipment { DistributorId = d, ShippedOn = new(2026, 12, day), CompanyDocNo = $"PX-{day}", CreatedById = by, IsDeleted = deleted, Lines = { new() { ProductId = p.Id, Quantity = n } } });
        db.DistributorSalesReports.Add(new DistributorSalesReport { DistributorId = d, FromDate = new(2026, 12, 1), ToDate = new(2026, 12, 12), ReceivedOn = new(2026, 12, 13), CreatedById = by, Lines = { new() { ProductId = p.Id, Quantity = 2500 } } });
        await db.SaveChangesAsync();
        return (d, p);
    }

    private async Task Run(Func<DistributorLedgerService, UserScope, AppDbContext, Task> act)
    {
        await using var scope = app.ScopeAs(await app.UserIdAsync(Supervisor));
        var sp = scope.ServiceProvider;
        await act(sp.GetRequiredService<DistributorLedgerService>(), await sp.GetRequiredService<ScopeService>().CurrentAsync(), sp.GetRequiredService<AppDbContext>());
    }

    [Fact]
    public async Task BR190_ledger_from_database_uses_latest_opening_and_ignores_deleted()
    {
        var (d, p) = await SeedAsync();
        await Run(async (svc, s, _) =>
        {
            var l = (await svc.FindAsync(s, d, new(2026, 12, 15)))!;
            Assert.Equal((1000, 3000, 2500, 1500), (l.Total.Opening, l.Total.Shipped, l.Total.SoldOut, l.Total.Stock));
            Assert.Equal((1500, new DateOnly(2026, 12, 12)), (l.StockByProduct[p.Id], l.ReportedTo));
            Assert.Equal(400, (await svc.FindAsync(s, d, new(2026, 11, 15)))!.Total.Stock);
        });
    }

    [Fact]
    public async Task BR186_chain_returns_four_numbers_for_province()
    {
        var (_, p) = await SeedAsync();
        await Run(async (svc, s, db) =>
        {
            var provinces = await db.Provinces.Where(x => x.Name == "Lạng Sơn" || x.Name == "Ninh Bình").ToDictionaryAsync(x => x.Name, x => x.Id);
            var (from, to) = (new DateOnly(2026, 12, 1), new DateOnly(2026, 12, 15));
            Assert.Equal(new ChainFigures(3000, 2500, 0, 0), await svc.ChainAsync(s, from, to, provinces["Lạng Sơn"], p.Id));
            Assert.Equal(new ChainFigures(0, 0, 0, 0), await svc.ChainAsync(s, from, to, provinces["Ninh Bình"], p.Id));
        });
    }

    [Fact]
    public async Task BR222_rep_received_is_summed_from_stock_receipts()
    {
        var (d, p) = await SeedAsync();
        var rep = await app.NewRepAsync();
        using (var scope = app.Factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var wh = await db.DistributorWarehouses.Where(w => w.DistributorId == d).Select(w => w.Id).FirstAsync();
            foreach (var (day, n, deleted) in new[] { (10, 2000, false), (11, 100, true), (14, 50, false) })
            {
                var photo = new Photo { Id = Guid.NewGuid(), RepId = rep.Id, Kind = PhotoKind.ReceiptDocument, RelativePath = $"photos/t/{Guid.NewGuid():N}.jpg", ContentType = "image/jpeg", BusinessDate = new(2026, 12, day), UploadedAtUtc = DateTime.UtcNow };
                db.Photos.Add(photo);
                var r = new StockReceipt { ClientId = Guid.NewGuid(), RepId = rep.Id, DistributorId = d, DistributorWarehouseId = wh, DocumentPhotoId = photo.Id, ReceivedAtUtc = new DateTime(2026, 12, day, 3, 0, 0, DateTimeKind.Utc), BusinessDate = new(2026, 12, day), IsDeleted = deleted };
                r.Lines.Add(new StockReceiptLine { ProductId = p.Id, Quantity = n });
                db.StockReceipts.Add(r);
            }
            await db.SaveChangesAsync();
        }
        await Run(async (svc, s, db) =>
        {
            // Sổ nhà phân phối chỉ so với kỳ đã báo bán ra (1/12 – 12/12)
            Assert.Equal(2000, (await svc.FindAsync(s, d, new(2026, 12, 15)))!.Total.RepReceived);
            var province = await db.Provinces.Where(x => x.Name == "Lạng Sơn").Select(x => x.Id).SingleAsync();
            Assert.Equal(2050, (await svc.ChainAsync(s, new(2026, 12, 1), new(2026, 12, 15), province, p.Id)).RepReceived);
        });
    }

    [Fact]
    public async Task BR190_flags_shown_in_vietnamese_on_list()
    {
        var name = "Báo trễ " + TestData.Unique();
        await app.NewDistributorAsync(name: name, activatedOn: new(2026, 1, 1));
        var c = await app.ClientAsync(Supervisor);
        using var frozen = app.Clock.Freeze(DateTime.UtcNow.Date.AddDays(1 - DateTime.UtcNow.Day).AddDays(19).AddHours(5)); // ngày 20 của tháng này, đã qua hạn báo
        var html = WebUtility.HtmlDecode(await c.GetStringAsync("/admin/distributors"));
        var row = html[html.IndexOf(name, StringComparison.Ordinal)..];
        Assert.Contains("Chưa báo bán ra", row[..row.IndexOf("</tr>", StringComparison.Ordinal)]);
        Assert.DoesNotContain("ReportLate", html);
    }
}
