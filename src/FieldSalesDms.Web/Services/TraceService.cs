using FieldSalesDms.Web.Data;
using FieldSalesDms.Web.Domain;
using Microsoft.EntityFrameworkCore;

namespace FieldSalesDms.Web.Services;

/// <summary>Bộ lọc Truy xuất hàng: khoảng ngày nghiệp vụ, tỉnh, nhà phân phối, chuyên viên, sản phẩm, tìm theo tên điểm bán.</summary>
public record TraceFilter(DateOnly From, DateOnly To, int? ProvinceId = null, int? DistributorId = null, Guid? RepId = null, int? ProductId = null, string? Outlet = null);

/// <summary>
/// Một lần nhập (BR-215): dòng phiếu nhận, hoặc điều chỉnh tăng. BeforePeriod: nhập trước kỳ mà còn hàng đầu kỳ, tức "tồn đầu kỳ" (lần nhập số 0).
/// UsedBefore: đã bán trước kỳ; UsedInPeriod: bán trong kỳ; Left: còn trên tay cuối kỳ. Quantity = UsedBefore + UsedInPeriod + Left (+ phần bán sau kỳ).
/// </summary>
public record TraceLot(string Key, bool IsAdjustment, int? ReceiptId, Guid RepId, string RepName, int ProductId, string ProductName, int? DistributorId, string? DistributorName,
    string? WarehouseName, DateTime AtUtc, DateOnly Date, int Quantity, int UsedBefore, int UsedInPeriod, int Left, string? NearestShipment, bool BeforePeriod);

/// <summary>Một phần của lần bán gắn vào một lần nhập; Lot null là phần chưa có lần nhập nào bù.</summary>
public record TraceSource(TraceLot? Lot, int Quantity);

/// <summary>Một lần lấy ra trong kỳ: dòng phiếu bán (có điểm bán), hoặc điều chỉnh giảm.</summary>
public record TraceSale(string Key, int? VisitId, Guid RepId, string RepName, int? OutletId, string OutletName, int ProductId, string ProductName,
    DateTime AtUtc, DateOnly Date, int Quantity, bool IsAdjustment, IReadOnlyList<TraceSource> Sources);

/// <summary>Đường đi của hàng (BR-222): dưới mũi tên là hàng đã đi, ở mỗi nơi là hàng còn lại. Cùng số với Chuỗi hàng khi không lọc nhà phân phối.</summary>
public record TraceWay(long CompanyShipped, int ShipmentCount, long DistributorStock, long? OtherChannel, long RepReceived, int ReceiptCount, long RepOnHand, long RepSold, int SaleCount, int Outlets);

public record TraceShipment(DateOnly Date, string DocNo, long Qty);
public record TraceIntake(Guid RepId, string RepName, IReadOnlyList<DateOnly> Dates, long Qty, long Left);

/// <summary>Hai sổ cạnh nhau của một nhà phân phối: công ty xuất cho, chuyên viên nhập từ. Số trùng với dòng nhà phân phối ở Chuỗi hàng.</summary>
public record TraceBook(DistributorChainRow Row, IReadOnlyList<TraceShipment> Shipments, IReadOnlyList<TraceIntake> Intakes)
{
    /// <summary>Cột nhỏ theo ngày (A40): công ty xuất vào kho và chuyên viên nhập ra, cùng nguồn với hai sổ bên dưới (BR-222).</summary>
    public IReadOnlyList<TraceDay> Days { get; init; } = [];
}

/// <summary>Một ngày của một nhà phân phối: số bao công ty xuất (kèm số phiếu) và số bao chuyên viên nhập (kèm từng người).</summary>
public record TraceDay(DateOnly Date, long Shipped, IReadOnlyList<string> DocNos, long Received, IReadOnlyList<(string Rep, long Qty)> ByRep);

/// <summary>"Bán N bao gồm những sản phẩm nào, ai bán, ở mấy điểm" (BR-215).</summary>
public record TraceSummary(long Packs, IReadOnlyList<(string Name, long Qty)> ByProduct, IReadOnlyList<(string Name, long Qty)> ByRep, int Outlets);

public record TraceResult(TraceWay Way, IReadOnlyList<TraceBook> Books, IReadOnlyList<TraceLot> Lots, IReadOnlyList<TraceSale> Sales, TraceSummary Summary, int Debt);

/// <summary>
/// A40 Truy xuất hàng (BR-215, BR-222). Không có bảng phân bổ lưu sẵn: mỗi lần mở trang tính lại nhập trước bán trước (<see cref="Fifo"/>) từ dòng phiếu nhận,
/// phiếu điều chỉnh và dòng phiếu bán chưa xóa. Phần đã lấy ra trước kỳ chỉ cần một con số tổng mỗi chuyên viên × sản phẩm, nên chỉ đọc chứng từ của kỳ đang xem
/// cùng các lần nhập (ít dòng). Đường đi và sổ nhà phân phối lấy từ <see cref="SupplyChainService"/>, để số trùng với Chuỗi hàng.
/// </summary>
public class TraceService(AppDbContext db, ScopeService scope, StockService stock, SupplyChainService chain, ChainFacts facts, IClock clock, ReadCache cache)
{
    public const string Disclaimer = "Hàng bán ra được gắn với lần nhập theo cách nhập trước bán trước, riêng từng chuyên viên và sản phẩm. Đây là cách tính, không phải theo dõi từng bao: bao hàng không có mã riêng.";

    public Task<TraceResult> GetAsync(UserScope s, TraceFilter f) => cache.GetAsync(s, $"trace|{f}|{clock.BusinessDate(clock.UtcNow):yyyyMMdd}", () => LoadAsync(s, f));

    private async Task<TraceResult> LoadAsync(UserScope s, TraceFilter f)
    {
        var reps = await scope.Users(s).AsNoTracking()
            .Where(u => (f.ProvinceId == null || (u.Branch != null && u.Branch.ProvinceId == f.ProvinceId)) && (f.RepId == null || u.Id == f.RepId))
            .Select(u => new { u.Id, u.FullName }).ToDictionaryAsync(u => u.Id, u => u.FullName);
        var repIds = reps.Keys.ToList();
        var (lots, sales, debt) = await AllocateAsync(repIds, reps, f);

        var summary = await chain.GetAsync(s, new ChainFilter(f.From, f.To, f.ProvinceId, f.ProductId, f.DistributorId));
        var shipments = await facts.Shipments(s).Where(x => x.Date >= f.From && x.Date <= f.To && (f.ProvinceId == null || x.ProvinceId == f.ProvinceId)
            && (f.ProductId == null || x.ProductId == f.ProductId) && (f.DistributorId == null || x.DistributorId == f.DistributorId)).ToListAsync();
        var receiptCount = await facts.Receipts(s).Where(x => x.Date >= f.From && x.Date <= f.To && (f.ProvinceId == null || x.ProvinceId == f.ProvinceId)
            && (f.ProductId == null || x.ProductId == f.ProductId) && (f.DistributorId == null || x.DistributorId == f.DistributorId)).Select(x => x.ReceiptId).Distinct().CountAsync();

        // Lọc nhà phân phối: bán và còn trên tay là phần gắn vào lần nhập ở nhà phân phối đó
        var saleView = f.DistributorId is { } dist
            ? sales.Select(x => x with { Sources = x.Sources.Where(src => src.Lot?.DistributorId == dist).ToList() }).Where(x => x.Sources.Count > 0)
                .Select(x => x with { Quantity = x.Sources.Sum(src => src.Quantity) }).ToList()
            : sales;
        var realSales = saleView.Where(x => !x.IsAdjustment).ToList();
        var way = f.DistributorId is null && f.RepId is null
            ? new TraceWay(summary.CompanyShipped, shipments.Select(x => x.ShipmentId).Distinct().Count(), summary.DistributorStock, summary.HasReports ? summary.OtherChannel : null,
                summary.RepReceived, receiptCount, summary.RepOnHand, summary.RepSold, realSales.Select(x => x.VisitId).Distinct().Count(), summary.SoldOutlets)
            : new TraceWay(summary.CompanyShipped, shipments.Select(x => x.ShipmentId).Distinct().Count(), summary.DistributorStock, summary.HasReports ? summary.OtherChannel : null,
                summary.RepReceived, receiptCount, lots.Where(l => f.DistributorId == null || l.DistributorId == f.DistributorId).Sum(l => (long)l.Left),
                realSales.Sum(x => (long)x.Quantity), realSales.Select(x => x.VisitId).Distinct().Count(), realSales.Select(x => x.OutletId).Distinct().Count());

        var books = summary.Rows.Where(r => r.Status != DistributorStatus.Registering).Select(r =>
        {
            var ships = shipments.Where(x => x.DistributorId == r.DistributorId).GroupBy(x => (x.Date, x.DocNo, x.ShipmentId)).OrderBy(g => g.Key.Date)
                .Select(g => new TraceShipment(g.Key.Date, g.Key.DocNo, g.Sum(x => (long)x.Qty))).ToList();
            var intakeLots = lots.Where(l => l.DistributorId == r.DistributorId && !l.BeforePeriod && !l.IsAdjustment).ToList();
            var days = ships.Select(x => x.Date).Concat(intakeLots.Select(l => l.Date)).Distinct().Order().Select(d =>
            {
                var sh = ships.Where(x => x.Date == d).ToList();
                var rc = intakeLots.Where(l => l.Date == d).GroupBy(l => l.RepName).Select(g => (g.Key, g.Sum(l => (long)l.Quantity))).OrderByDescending(x => x.Item2).ToList();
                return new TraceDay(d, sh.Sum(x => x.Qty), sh.Select(x => x.DocNo).ToList(), rc.Sum(x => x.Item2), rc);
            }).ToList();
            return new TraceBook(r, ships,
                intakeLots.GroupBy(l => l.RepId)
                    .Select(g => new TraceIntake(g.Key, g.First().RepName, g.Select(l => l.Date).Distinct().Order().ToList(), g.Sum(l => (long)l.Quantity), g.Sum(l => (long)l.Left)))
                    .OrderByDescending(x => x.Qty).ToList()) { Days = days };
        }).ToList();

        var shown = string.IsNullOrWhiteSpace(f.Outlet) ? saleView : saleView.Where(x => TextSearch.Fold(x.OutletName).Contains(TextSearch.Fold(f.Outlet))).ToList();
        var sold = shown.Where(x => !x.IsAdjustment).ToList();
        var result = new TraceSummary(sold.Sum(x => (long)x.Quantity),
            sold.GroupBy(x => x.ProductName).Select(g => (g.Key, g.Sum(x => (long)x.Quantity))).OrderByDescending(x => x.Item2).ToList(),
            sold.GroupBy(x => x.RepName).Select(g => (g.Key, g.Sum(x => (long)x.Quantity))).OrderByDescending(x => x.Item2).ToList(),
            sold.Select(x => x.OutletId).Distinct().Count());
        var lotView = lots.Where(l => (f.DistributorId == null || l.DistributorId == f.DistributorId) && (!l.BeforePeriod || l.Left + l.UsedInPeriod > 0)).ToList();
        return new(way, books, lotView, shown.OrderByDescending(x => x.AtUtc).ToList(), result, debt);
    }

    /// <summary>Nhập trước bán trước cho các chuyên viên × sản phẩm, đến hết ngày To. Trả các lần nhập (đủ số đã dùng, còn lại) và các lần lấy ra trong kỳ kèm nguồn.</summary>
    private async Task<(List<TraceLot> Lots, List<TraceSale> Sales, int Debt)> AllocateAsync(List<Guid> repIds, Dictionary<Guid, string> repNames, TraceFilter f)
    {
        var (from, to) = (f.From, f.To);
        var receipts = await db.StockReceiptLines.AsNoTracking()
            .Where(l => !l.StockReceipt.IsDeleted && repIds.Contains(l.StockReceipt.RepId) && l.StockReceipt.BusinessDate <= to && (f.ProductId == null || l.ProductId == f.ProductId))
            .Select(l => new { l.Id, l.StockReceiptId, l.StockReceipt.RepId, l.ProductId, l.StockReceipt.DistributorId, Distributor = l.StockReceipt.Distributor.Name,
                Warehouse = l.StockReceipt.DistributorWarehouse.Name, At = l.StockReceipt.ReceivedAtUtc, Date = l.StockReceipt.BusinessDate, l.Quantity }).ToListAsync();
        var adjustments = await db.StockAdjustmentLines.AsNoTracking()
            .Where(l => !l.StockAdjustment.IsDeleted && repIds.Contains(l.StockAdjustment.RepId) && l.StockAdjustment.BusinessDate <= to && l.Quantity != 0
                && (f.ProductId == null || l.ProductId == f.ProductId) && (l.Quantity > 0 || l.StockAdjustment.BusinessDate >= from))
            .Select(l => new { l.Id, l.StockAdjustment.RepId, l.ProductId, At = l.StockAdjustment.AdjustedAtUtc, Date = l.StockAdjustment.BusinessDate, l.Quantity }).ToListAsync();
        var saleLines = await db.VisitLines.AsNoTracking()
            .Where(l => !l.Visit.IsCancelled && l.Visit.Status == VisitStatus.Saved && repIds.Contains(l.Visit.RepId) && l.Visit.BusinessDate >= from && l.Visit.BusinessDate <= to
                && (f.ProductId == null || l.ProductId == f.ProductId))
            .Select(l => new { l.Id, l.VisitId, l.Visit.RepId, l.Visit.OutletId, Outlet = l.Visit.Outlet.Name, l.ProductId, At = l.Visit.VisitedAtUtc, Date = l.Visit.BusinessDate, l.Quantity }).ToListAsync();
        // Đã lấy ra trước kỳ (bán và điều chỉnh giảm), mỗi chuyên viên × sản phẩm một con số
        var before = (await stock.Movements().Where(m => repIds.Contains(m.RepId) && m.BusinessDate < from && m.Quantity < 0 && (f.ProductId == null || m.ProductId == f.ProductId))
            .GroupBy(m => new { m.RepId, m.ProductId }).Select(g => new { g.Key.RepId, g.Key.ProductId, Qty = -g.Sum(m => m.Quantity) }).ToListAsync())
            .ToDictionary(x => (x.RepId, x.ProductId), x => x.Qty);

        var productIds = receipts.Select(x => x.ProductId).Concat(adjustments.Select(x => x.ProductId)).Concat(saleLines.Select(x => x.ProductId)).Distinct().ToList();
        var products = await db.Products.AsNoTracking().Where(p => productIds.Contains(p.Id)).ToDictionaryAsync(p => p.Id, p => p.Name);
        var distributorIds = receipts.Select(x => x.DistributorId).Distinct().ToList();
        var ships = (await db.Set<DistributorShipmentLine>().AsNoTracking()
            .Where(l => !l.DistributorShipment.IsDeleted && distributorIds.Contains(l.DistributorShipment.DistributorId) && l.DistributorShipment.ShippedOn <= to)
            .Select(l => new { l.DistributorShipment.DistributorId, l.ProductId, On = l.DistributorShipment.ShippedOn, No = l.DistributorShipment.CompanyDocNo }).ToListAsync())
            .GroupBy(x => x.DistributorId).ToDictionary(g => g.Key, g => g.OrderByDescending(x => x.On).ToList());
        string? Nearest(int distributorId, int productId, DateOnly date) =>
            ships.GetValueOrDefault(distributorId)?.Where(x => x.On <= date).OrderByDescending(x => x.ProductId == productId).ThenByDescending(x => x.On).Select(x => $"phiếu {x.No} ngày {x.On:dd/MM/yyyy}").FirstOrDefault();

        var lots = new List<TraceLot>();
        var sales = new List<TraceSale>();
        var debt = 0;
        var keys = receipts.Select(x => (x.RepId, x.ProductId)).Concat(adjustments.Select(x => (x.RepId, x.ProductId))).Concat(saleLines.Select(x => (x.RepId, x.ProductId))).Distinct();
        foreach (var (rep, product) in keys)
        {
            var ins = receipts.Where(x => x.RepId == rep && x.ProductId == product).Select(x => new FifoIn("R" + x.Id, x.At, x.Quantity))
                .Concat(adjustments.Where(x => x.RepId == rep && x.ProductId == product && x.Quantity > 0).Select(x => new FifoIn("A" + x.Id, x.At, x.Quantity)));
            var outs = saleLines.Where(x => x.RepId == rep && x.ProductId == product).Select(x => new FifoOut("S" + x.Id, x.At, x.Quantity))
                .Concat(adjustments.Where(x => x.RepId == rep && x.ProductId == product && x.Quantity < 0).Select(x => new FifoOut("D" + x.Id, x.At, -x.Quantity)));
            var r = Fifo.Allocate(ins, outs, before.GetValueOrDefault((rep, product)));
            debt += r.Debt;

            var repName = repNames.GetValueOrDefault(rep, "");
            var productName = products.GetValueOrDefault(product, "");
            var byLot = new Dictionary<string, TraceLot>();
            foreach (var x in receipts.Where(x => x.RepId == rep && x.ProductId == product))
                byLot["R" + x.Id] = Lot("R" + x.Id, false, x.StockReceiptId, x.DistributorId, x.Distributor, x.Warehouse, x.At, x.Date, x.Quantity, Nearest(x.DistributorId, product, x.Date));
            foreach (var x in adjustments.Where(x => x.RepId == rep && x.ProductId == product && x.Quantity > 0))
                byLot["A" + x.Id] = Lot("A" + x.Id, true, null, null, null, null, x.At, x.Date, x.Quantity, null);
            lots.AddRange(byLot.Values);

            var takes = r.Takes.Where(t => t.UseKey is not null).GroupBy(t => t.UseKey!).ToDictionary(g => g.Key, g => g.ToList());
            List<TraceSource> Sources(string key) => takes.GetValueOrDefault(key)?.Select(t => new TraceSource(t.LotKey is { } k ? byLot[k] : null, t.Qty)).ToList() ?? [];
            foreach (var x in saleLines.Where(x => x.RepId == rep && x.ProductId == product))
                sales.Add(new("S" + x.Id, x.VisitId, rep, repName, x.OutletId, x.Outlet, product, productName, x.At, x.Date, x.Quantity, false, Sources("S" + x.Id)));
            foreach (var x in adjustments.Where(x => x.RepId == rep && x.ProductId == product && x.Quantity < 0))
                sales.Add(new("D" + x.Id, null, rep, repName, null, "Điều chỉnh giảm", product, productName, x.At, x.Date, -x.Quantity, true, Sources("D" + x.Id)));

            TraceLot Lot(string key, bool adj, int? receiptId, int? distributorId, string? distributor, string? warehouse, DateTime at, DateOnly date, int qty, string? nearest)
            {
                var used = r.Takes.Where(t => t.LotKey == key).ToList();
                var usedBefore = used.Where(t => t.UseKey is null).Sum(t => t.Qty);
                return new(key, adj, receiptId, rep, repName, product, productName, distributorId, distributor, warehouse, at, date, qty, usedBefore,
                    used.Where(t => t.UseKey is not null).Sum(t => t.Qty), r.Left.GetValueOrDefault(key), nearest, date < from);
            }
        }
        return (lots.OrderBy(l => l.AtUtc).ToList(), sales, debt);
    }

    /// <summary>Mốc thời gian trên trang (BR-222): số chuỗi hàng tính đến lúc này.</summary>
    public string AsOf(DateOnly to)
    {
        var today = clock.BusinessDate(clock.UtcNow);
        return to >= today ? $"tính đến {clock.ToLocal(clock.UtcNow):HH:mm} hôm nay" : $"tính đến hết ngày {to:dd/MM/yyyy}";
    }
}
