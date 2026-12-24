using System.Net;
using FieldSalesDms.Web.Domain;
using FieldSalesDms.Web.Services;
using FieldSalesDms.Tests.M4;
using ClosedXML.Excel;
using static FieldSalesDms.Tests.M5.ChainKit;

namespace FieldSalesDms.Tests.M5;

/// <summary>Nhập trước bán trước (BR-215) và một nguồn số cho chuỗi hàng (BR-222).</summary>
public class FifoTests
{
    private static readonly DateTime T0 = new(2026, 12, 1, 3, 0, 0, DateTimeKind.Utc);
    private static DateTime At(int hours) => T0.AddHours(hours);

    [Fact]
    public void BR215_sale_takes_from_oldest_lot_first_and_can_span_lots()
    {
        var r = Fifo.Allocate([new("L1", At(0), 10), new("L2", At(2), 20)], [new("S1", At(1), 4), new("S2", At(3), 15)]);
        Assert.Equal([new FifoTake("S1", "L1", 4), new FifoTake("S2", "L1", 6), new FifoTake("S2", "L2", 9)], r.Takes);
        Assert.Equal((0, 11, 0), (r.Left["L1"], r.Left["L2"], r.Debt));
    }

    [Fact]
    public void BR215_allocated_never_exceeds_lot_and_unallocated_equals_on_hand()
    {
        FifoIn[] lots = [new("L1", At(0), 50), new("L2", At(5), 30), new("L3", At(9), 40)];
        FifoOut[] outs = [new("S1", At(1), 20), new("S2", At(6), 45), new("S3", At(10), 10), new("S4", At(11), 7)];
        var r = Fifo.Allocate(lots, outs);
        foreach (var l in lots) Assert.True(r.Takes.Where(t => t.LotKey == l.LotKey).Sum(t => t.Qty) <= l.Qty);
        var onHand = lots.Sum(l => l.Qty) - outs.Sum(o => o.Qty);
        Assert.Equal(onHand, r.Left.Values.Sum());
        Assert.Equal(38, onHand);
        Assert.All(outs, o => Assert.Equal(o.Qty, r.Takes.Where(t => t.UseKey == o.UseKey).Sum(t => t.Qty)));
    }

    [Fact]
    public void BR215_decrease_adjustment_takes_oldest_lot_and_increase_is_its_own_lot()
    {
        var r = Fifo.Allocate([new("R1", At(0), 10), new("R2", At(1), 10), new("A1", At(3), 5)], [new("D1", At(2), 12), new("S1", At(4), 6)]);
        Assert.Equal([new FifoTake("D1", "R1", 10), new FifoTake("D1", "R2", 2), new FifoTake("S1", "R2", 6)], r.Takes);
        Assert.Equal((2, 5), (r.Left["R2"], r.Left["A1"]));
    }

    [Fact]
    public void BR215_sales_before_period_consume_oldest_lots_like_a_full_recompute()
    {
        FifoIn[] lots = [new("L1", At(0), 10), new("L2", At(2), 10), new("L3", At(4), 10)];
        FifoOut[] early = [new("E1", At(1), 6), new("E2", At(3), 8)];
        FifoOut[] late = [new("S1", At(5), 9)];
        var full = Fifo.Allocate(lots, [.. early, .. late]);
        var window = Fifo.Allocate(lots, late, consumedBefore: 14);
        Assert.Equal(full.Takes.Where(t => t.UseKey == "S1"), window.Takes.Where(t => t.UseKey == "S1"));
        Assert.Equal(full.Left, window.Left);
        Assert.Equal([new FifoTake("S1", "L2", 6), new FifoTake("S1", "L3", 3)], window.Takes.Where(t => t.UseKey == "S1"));
    }

    [Fact]
    public void BR215_sale_before_its_receipt_is_covered_by_next_lot()
    {
        var r = Fifo.Allocate([new("L1", At(2), 10)], [new("S1", At(1), 4), new("S2", At(3), 10)]);
        Assert.Equal([new FifoTake("S1", "L1", 4), new FifoTake("S2", "L1", 6), new FifoTake("S2", null, 4)], r.Takes);
        Assert.Equal(4, r.Debt);
    }
}

[Collection(nameof(AppCollection))]
public class TraceTests(AppFixture app)
{
    private const string AdminPhone = "0912000001";
    private static readonly DateOnly Dec1 = new(2026, 12, 1), Dec15 = new(2026, 12, 15);

    private async Task<TraceResult> Trace(Guid user, TraceFilter f) => await app.AsUser<TraceService, TraceResult>(user, (svc, s) => svc.GetAsync(s, f));

    /// <summary>
    /// Phân hiệu riêng. Tồn đầu: nhập 30 ngày 20/11, bán 10 ngày 25/11. Tháng 12: công ty xuất 500 (05/12), báo bán ra 01–10/12 là 300,
    /// chuyên viên nhập 100 ngày 06/12 (kho chính), bán 25 (07/12, điểm X) và 40 (09/12, điểm Y), điều chỉnh giảm 5 ngày 10/12.
    /// </summary>
    private async Task<(int Branch, Guid Supervisor, AppUser Rep, int Distributor, Product Product, int OutletX, int OutletY, int LotNov, int LotDec)> SeedAsync()
    {
        var branch = await app.NewBranchAsync();
        var sup = (await app.NewSupervisorAsync(branch)).Id;
        var rep = await app.NewRepAsync(branch);
        var p = await app.NewProductAsync("Truy xuất " + TestData.Unique());
        var d = await app.NewDistributorAsync(branch);
        var (x, y) = (await app.NewOutletAtAsync(rep.Id, name: "Tạp hóa Xuân"), await app.NewOutletAtAsync(rep.Id, name: "Quán Yến"));
        var lotNov = await app.ReceiptAsync(rep.Id, d, Vn(2026, 11, 20), (p.Id, 30));
        await app.SellAsync(rep.Id, x, Vn(2026, 11, 25), (p.Id, 10));
        await app.ShipAsync(d, p.Id, new(2026, 12, 5), 500, "PX-0512");
        await app.ReportAsync(d, p.Id, Dec1, new(2026, 12, 10), 300);
        var lotDec = await app.ReceiptAsync(rep.Id, d, Vn(2026, 12, 6), (p.Id, 100));
        await app.SellAsync(rep.Id, x, Vn(2026, 12, 7), (p.Id, 25));
        await app.SellAsync(rep.Id, y, Vn(2026, 12, 9), (p.Id, 40));
        await app.AdjustAsync(rep.Id, p.Id, -5, Vn(2026, 12, 10));
        return (branch, sup, rep, d, p, x, y, lotNov, lotDec);
    }

    [Fact]
    public async Task BR215_sale_is_traced_to_lots_warehouse_and_nearest_shipment()
    {
        var k = await SeedAsync();
        var t = await Trace(k.Supervisor, new(Dec1, Dec15, ProductId: k.Product.Id));
        var opening = Assert.Single(t.Lots, l => l.Key == "R" + k.LotNov);
        Assert.True(opening.BeforePeriod); // tồn đầu kỳ là lần nhập số 0
        Assert.Equal((30, 10, 20, 0), (opening.Quantity, opening.UsedBefore, opening.UsedInPeriod, opening.Left));
        var dec = Assert.Single(t.Lots, l => l.Key == "R" + k.LotDec);
        Assert.Equal((100, 50, 50), (dec.Quantity, dec.UsedInPeriod, dec.Left));
        Assert.Equal(("Kho chính", "phiếu PX-0512 ngày 05/12/2026"), (dec.WarehouseName, dec.NearestShipment));

        var first = Assert.Single(t.Sales, s => s.OutletId == k.OutletX);
        Assert.Equal([("R" + k.LotNov, 20), ("R" + k.LotDec, 5)], first.Sources.Select(s => (s.Lot!.Key, s.Quantity)));
        var second = Assert.Single(t.Sales, s => s.OutletId == k.OutletY);
        Assert.Equal([("R" + k.LotDec, 40)], second.Sources.Select(s => (s.Lot!.Key, s.Quantity)));
        var adjust = Assert.Single(t.Sales, s => s.IsAdjustment);
        Assert.Equal([("R" + k.LotDec, 5)], adjust.Sources.Select(s => (s.Lot!.Key, s.Quantity)));

        Assert.Equal((65L, 2), (t.Summary.Packs, t.Summary.Outlets));
        Assert.Equal([(k.Rep.FullName, 65L)], t.Summary.ByRep);
        Assert.Equal(25, Assert.Single((await Trace(k.Supervisor, new(Dec1, Dec15, ProductId: k.Product.Id, Outlet: "tap hoa xuan"))).Sales).Quantity);
    }

    [Fact]
    public async Task BR215_cancelled_sale_and_deleted_receipt_are_recomputed()
    {
        var k = await SeedAsync();
        var visit = Assert.Single((await Trace(k.Supervisor, new(Dec1, Dec15, ProductId: k.Product.Id))).Sales, s => s.OutletId == k.OutletX).VisitId!.Value;
        await app.Db(async db => { var v = await db.Visits.FindAsync(visit); v!.IsCancelled = true; v.CancelReason = "Lập nhầm"; return await db.SaveChangesAsync(); });
        var t = await Trace(k.Supervisor, new(Dec1, Dec15, ProductId: k.Product.Id));
        Assert.Equal([("R" + k.LotNov, 20), ("R" + k.LotDec, 20)], Assert.Single(t.Sales, s => s.OutletId == k.OutletY).Sources.Select(s => (s.Lot!.Key, s.Quantity)));
        Assert.Equal(75, Assert.Single(t.Lots, l => l.Key == "R" + k.LotDec).Left);
    }

    [Fact]
    public async Task BR222_rep_opening_plus_received_minus_sold_equals_on_hand_everywhere()
    {
        var k = await SeedAsync();
        var t = await Trace(k.Supervisor, new(Dec1, Dec15, ProductId: k.Product.Id));
        var flow = Assert.Single(await app.AsUser<StockService, IReadOnlyList<FlowRow>>(k.Supervisor, (svc, s) => svc.GetFlowAsync(s, Dec1, Dec15, k.Branch)), r => r.ProductId == k.Product.Id);
        Assert.Equal((20, 100, 65, -5), (flow.Opening, flow.Received, flow.Sold, flow.Adjusted));
        Assert.Equal(flow.Opening + flow.Received - flow.Sold + flow.Adjusted, flow.Current);
        Assert.Equal(50, flow.Current);
        Assert.Equal(flow.Current, t.Lots.Sum(l => l.Left));                 // phần chưa gắn = hàng còn trên tay (BR-215)
        Assert.Equal(flow.Current, t.Way.RepOnHand);
        Assert.Equal(flow.Current, (await app.OnHandAsync(k.Rep.Id))[k.Product.Id]);
        Assert.Equal(0, t.Debt);
    }

    [Fact]
    public async Task BR222_distributor_opening_plus_shipped_minus_received_minus_other_equals_stock()
    {
        var k = await SeedAsync();
        await app.OpeningAsync(k.Distributor, k.Product.Id, new(2026, 11, 30), 80);
        var row = Assert.Single((await Trace(k.Supervisor, new(Dec1, Dec15, ProductId: k.Product.Id))).Books, b => b.Row.DistributorId == k.Distributor).Row;
        Assert.Equal((500L, 100L, 200L), (row.Shipped, row.RepReceived, row.OtherChannel!.Value));
        Assert.Equal(80 + row.Shipped - row.RepReceived - row.OtherChannel.Value, row.Stock);
        Assert.Equal(280, row.Stock);
    }

    [Fact]
    public async Task BR222_daily_in_out_bars_add_up_to_the_distributor_book()
    {
        var k = await SeedAsync();
        var b = Assert.Single((await Trace(k.Supervisor, new(Dec1, Dec15, ProductId: k.Product.Id))).Books, b => b.Row.DistributorId == k.Distributor);
        Assert.Equal(b.Row.Shipped, b.Days.Sum(d => d.Shipped));
        Assert.Equal(b.Row.RepReceived, b.Days.Sum(d => d.Received));
        Assert.Equal(b.Intakes.Sum(x => x.Qty), b.Days.Sum(d => d.ByRep.Sum(r => r.Qty)));
        var intake = Assert.Single(b.Days, d => d.Received > 0);
        Assert.Equal((new DateOnly(2026, 12, 6), 100L), (intake.Date, intake.Received));
        Assert.Equal([(k.Rep.FullName, 100L)], intake.ByRep);
        Assert.Contains(b.Days, d => d.DocNos.Contains("PX-0512"));
        Assert.Equal(b.Days.OrderBy(d => d.Date).Select(d => d.Date), b.Days.Select(d => d.Date));
    }

    [Fact]
    public async Task BR222_chain_trace_and_custom_report_show_the_same_numbers()
    {
        var k = await SeedAsync();
        var chain = await app.AsUser<SupplyChainService, ChainSummary>(k.Supervisor, (svc, s) => svc.GetAsync(s, new(Dec1, Dec15, ProductId: k.Product.Id)));
        var way = (await Trace(k.Supervisor, new(Dec1, Dec15, ProductId: k.Product.Id))).Way;
        var (report, _) = await app.AsUser<CustomReportService, (CustomReportResult?, string?)>(k.Supervisor, (svc, s) => svc.RunAsync(s,
            new(Dec1, Dec15, ReportGroupBy.Product, ReportColumns.CompanyShipped | ReportColumns.DistributorSold | ReportColumns.RepReceived | ReportColumns.RepSold | ReportColumns.Stock)));
        var row = Assert.Single(report!.Rows, r => r.Key == k.Product.Id.ToString());

        Assert.Equal((500L, 300L, 100L, 65L, 50L), (chain.CompanyShipped, chain.DistributorSold, chain.RepReceived, chain.RepSold, chain.RepOnHand));
        Assert.Equal((chain.CompanyShipped, chain.RepReceived, chain.RepSold, chain.RepOnHand, chain.DistributorStock), (way.CompanyShipped, way.RepReceived, way.RepSold, way.RepOnHand, way.DistributorStock));
        Assert.Equal(new decimal?[] { chain.CompanyShipped, chain.DistributorSold, chain.RepReceived, chain.RepSold, chain.RepOnHand },
            [row.Values[ReportColumns.CompanyShipped], row.Values[ReportColumns.DistributorSold], row.Values[ReportColumns.RepReceived], row.Values[ReportColumns.RepSold], row.Values[ReportColumns.Stock]]);
    }

    [Fact]
    public async Task BR215_distributor_filter_counts_only_packs_from_that_distributors_lots()
    {
        var k = await SeedAsync();
        var other = await app.NewDistributorAsync(k.Branch);
        await app.ReceiptAsync(k.Rep.Id, other, Vn(2026, 12, 11), (k.Product.Id, 10));
        await app.SellAsync(k.Rep.Id, k.OutletY, Vn(2026, 12, 12), (k.Product.Id, 55)); // 50 bao từ lần nhập 06/12, 5 bao từ nhà phân phối kia
        var mine = await Trace(k.Supervisor, new(Dec1, Dec15, DistributorId: k.Distributor, ProductId: k.Product.Id));
        Assert.Equal((115L, 0L), (mine.Way.RepSold, mine.Way.RepOnHand)); // 25 + 40 + 50; tồn đầu 20 bao cũng nhập ở nhà phân phối này
        var theirs = await Trace(k.Supervisor, new(Dec1, Dec15, DistributorId: other, ProductId: k.Product.Id));
        Assert.Equal((5L, 5L), (theirs.Way.RepSold, theirs.Way.RepOnHand));
    }

    [Fact]
    public async Task A40_trace_page_needs_trace_view_and_supervisor_has_no_province_switch()
    {
        var k = await SeedAsync();
        var sup = await app.Db(db => Task.FromResult(db.Users.Single(u => u.Id == k.Supervisor).UserName!));
        var c = await app.ClientAsync(sup);
        var html = WebUtility.HtmlDecode(await c.GetStringAsync($"/admin/hang-hoa/truy-xuat?tu=2026-12-01&den=2026-12-15&sp={k.Product.Id}"));
        foreach (var text in new[] { "Đường đi của hàng", "Công ty", "Nhà phân phối", "Chuyên viên", "Điểm bán", "Vào và ra ở nhà phân phối", "nhập trước bán trước", "không phải theo dõi từng bao" })
            Assert.Contains(text, html);
        Assert.DoesNotContain("aria-label=\"Chọn tỉnh\"", html);
        Assert.DoesNotMatch(@"\bBR-\d", html);
        Assert.Contains("href=\"/admin/hang-hoa/truy-xuat\"", await c.GetStringAsync("/admin/distributors")); // lối vào từ trang Nhà phân phối

        var reps = WebUtility.HtmlDecode(await c.GetStringAsync($"/admin/hang-hoa/truy-xuat?tu=2026-12-01&den=2026-12-15&sp={k.Product.Id}&xem=chuyen-vien&cv={k.Rep.Id}"));
        Assert.Contains("Tạp hóa Xuân", reps);
        Assert.Contains("PX-0512", reps);

        var export = await c.GetAsync($"/admin/hang-hoa/truy-xuat?handler=Export&tu=2026-12-01&den=2026-12-15&sp={k.Product.Id}");
        Assert.Equal(ExcelStyle.ContentType, export.Content.Headers.ContentType?.MediaType);
        using var book = new XLWorkbook(await export.Content.ReadAsStreamAsync());
        var rows = book.Worksheet(1).RowsUsed().Skip(1).ToList();
        Assert.Contains(rows, r => r.Cell(3).GetString() == "Tạp hóa Xuân" && r.Cell(5).GetValue<int>() == 20 && r.Cell(6).GetString() == "20/11/2026");

        var u = await app.NewUserAsync(AppRoles.Analyst);
        Assert.Equal(HttpStatusCode.OK, (await (await app.ClientAsync(u.UserName!)).GetAsync("/admin/hang-hoa/truy-xuat")).StatusCode);
        await app.AsUser<PermissionService, string?>(await app.UserIdAsync(AdminPhone), (perms, _) => perms.SetUserPermissionAsync(u.Id, Perm.TraceView, false, null, "Thử"));
        var denied = await (await app.ClientAsync(u.UserName!)).GetAsync("/admin/hang-hoa/truy-xuat");
        Assert.StartsWith("/account/access-denied", denied.Headers.Location!.PathAndQuery);
        Assert.NotEqual(HttpStatusCode.OK, (await (await app.ClientAsync("0912000004")).GetAsync("/admin/hang-hoa/truy-xuat")).StatusCode);
    }
}
