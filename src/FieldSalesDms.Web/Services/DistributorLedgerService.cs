using FieldSalesDms.Web.Data;
using FieldSalesDms.Web.Domain;
using Microsoft.EntityFrameworkCore;

namespace FieldSalesDms.Web.Services;

/// <summary>Số đưa vào phép tính. ReportedDays là tổng số ngày của các kỳ đã báo bán ra.</summary>
public record LedgerInput(int Opening, int Shipped, int SoldOut, int RepReceived, int ReportedDays, DateOnly? LastReportTo, DateOnly? ActivatedOn);
public record LedgerSettings(int OverStockDays, int ReportDueDays);
public record LedgerFigures(int Opening, int Shipped, int SoldOut, int RepReceived, int Stock, double? TeamShare, int OtherChannel, bool Gap, bool OverStock, bool ReportLate, double? DaysOfStock);
public record DistributorLedger(LedgerFigures Total, IReadOnlyDictionary<int, int> StockByProduct, DateOnly? OpeningAsOf, DateOnly? ReportedTo);

/// <summary>Bốn con số của chuỗi hàng (BR-186).</summary>
public record ChainFigures(int CompanyShipped, int DistributorSold, int RepReceived, int RepSold);

/// <summary>Tồn và đối chiếu tại nhà phân phối (BR-190). Tồn luôn tính từ chứng từ, không lưu.</summary>
public class DistributorLedgerService(AppDbContext db, ScopeService scope, DistributorEntryService entries, ChainFacts facts, SettingService settings, IClock clock)
{
    public static LedgerFigures Compute(LedgerInput i, LedgerSettings s, DateOnly today)
    {
        var stock = i.Opening + i.Shipped - i.SoldOut;
        double? days = i.SoldOut > 0 && i.ReportedDays > 0 ? stock / ((double)i.SoldOut / i.ReportedDays) : null;
        // Kỳ phải báo gần nhất kết thúc ở ngày cuối tháng trước
        var due = new DateOnly(today.Year, today.Month, 1).AddDays(-1);
        var covered = i.LastReportTo ?? i.ActivatedOn?.AddDays(-1);
        return new(i.Opening, i.Shipped, i.SoldOut, i.RepReceived, stock,
            i.SoldOut > 0 ? (double)i.RepReceived / i.SoldOut : null, Math.Max(0, i.SoldOut - i.RepReceived), i.RepReceived > i.SoldOut,
            days > s.OverStockDays, covered < due && today > due.AddDays(s.ReportDueDays), days);
    }

    public async Task<DistributorLedger?> FindAsync(UserScope s, int distributorId, DateOnly? asOf = null) => (await AllAsync(s, asOf, distributorId)).GetValueOrDefault(distributorId);

    /// <summary>Sổ của mọi nhà phân phối trong phạm vi, tính đến cuối ngày asOf (mặc định hôm nay).</summary>
    // shortcut: đọc mọi dòng phiếu rồi cộng trong bộ nhớ, đủ cho vài chục nhà phân phối trong vài năm; chậm thì cộng bằng SQL
    public async Task<IReadOnlyDictionary<int, DistributorLedger>> AllAsync(UserScope s, DateOnly? asOf = null, int? distributorId = null)
    {
        var today = clock.BusinessDate(clock.UtcNow);
        var until = asOf ?? today;
        var limits = new LedgerSettings(await settings.GetIntAsync("DistributorOverStockDays", 30), await settings.GetIntAsync("DistributorReportDueDays", 10));
        var distributors = await scope.Distributors(s).Where(d => distributorId == null || d.Id == distributorId).Select(d => new { d.Id, d.ActivatedAtUtc }).ToListAsync();
        var ids = distributors.Select(d => d.Id).ToList();
        var openings = (await db.DistributorOpeningStocks.AsNoTracking().Where(x => ids.Contains(x.DistributorId) && x.AsOf <= until).ToListAsync())
            .GroupBy(x => (x.DistributorId, x.ProductId)).ToDictionary(g => g.Key, g => g.MaxBy(x => x.AsOf)!);
        var shipped = await entries.Shipments(s).Where(x => ids.Contains(x.DistributorId) && x.ShippedOn <= until)
            .SelectMany(x => x.Lines, (x, l) => new { x.DistributorId, On = x.ShippedOn, l.ProductId, l.Quantity }).ToListAsync();
        var reports = await entries.Reports(s).AsNoTracking().Include(x => x.Lines).Where(x => ids.Contains(x.DistributorId) && x.ToDate <= until).ToListAsync();

        // Chứng từ trước ngày kiểm tồn đầu đã nằm trong số tồn đầu
        DateOnly Start(int d, int p) => openings.TryGetValue((d, p), out var o) ? o.AsOf : DateOnly.MinValue;
        var result = new Dictionary<int, DistributorLedger>();
        foreach (var d in distributors)
        {
            var open = openings.Values.Where(o => o.DistributorId == d.Id).ToList();
            var inbound = shipped.Where(x => x.DistributorId == d.Id && x.On > Start(d.Id, x.ProductId)).ToList();
            var asOfMax = open.Count == 0 ? (DateOnly?)null : open.Max(o => o.AsOf);
            var own = reports.Where(r => r.DistributorId == d.Id).ToList();
            var counted = own.Where(r => asOfMax is null || r.FromDate > asOfMax).ToList();
            var sold = own.SelectMany(r => r.Lines, (r, l) => (r.FromDate, l.ProductId, l.Quantity)).Where(x => x.FromDate > Start(d.Id, x.ProductId)).ToList();
            var received = counted.Count == 0 ? 0 : await RepReceivedAsync(d.Id, counted.Min(r => r.FromDate), counted.Max(r => r.ToDate));
            var lastTo = own.Count == 0 ? (DateOnly?)null : own.Max(r => r.ToDate);
            var total = Compute(new(open.Sum(o => o.Quantity), inbound.Sum(x => x.Quantity), sold.Sum(x => x.Quantity), received, counted.Sum(r => r.ToDate.DayNumber - r.FromDate.DayNumber + 1),
                lastTo, d.ActivatedAtUtc is { } at ? clock.BusinessDate(at) : null), limits, today);
            var byProduct = open.Select(o => (o.ProductId, o.Quantity)).Concat(inbound.Select(x => (x.ProductId, x.Quantity))).Concat(sold.Select(x => (x.ProductId, Quantity: -x.Quantity)))
                .GroupBy(x => x.ProductId).ToDictionary(g => g.Key, g => g.Sum(x => x.Quantity));
            result[d.Id] = new(total, byProduct, asOfMax, lastTo);
        }
        return result;
    }

    /// <summary>Bốn con số theo kỳ, cộng từ <see cref="ChainFacts"/> (BR-222); chỉ tính báo cáo bán ra nằm trọn trong kỳ.</summary>
    public async Task<ChainFigures> ChainAsync(UserScope s, DateOnly from, DateOnly to, int? provinceId = null, int? productId = null)
    {
        var shipped = await facts.Shipments(s).Where(x => x.Date >= from && x.Date <= to && (provinceId == null || x.ProvinceId == provinceId) && (productId == null || x.ProductId == productId))
            .SumAsync(x => x.Qty);
        var sold = (await facts.ReportsTouchingAsync(s, from, to, provinceId, productId)).Where(r => ChainFacts.Inside(r, from, to)).Sum(r => r.Qty);
        var received = await facts.Receipts(s).Where(x => x.Date >= from && x.Date <= to && (provinceId == null || x.ProvinceId == provinceId) && (productId == null || x.ProductId == productId))
            .SumAsync(x => x.Qty);
        var repSold = await facts.Sales(s).Where(x => x.Date >= from && x.Date <= to && (provinceId == null || x.ProvinceId == provinceId) && (productId == null || x.ProductId == productId))
            .SumAsync(x => x.Qty);
        return new(shipped, sold, received, repSold);
    }

    /// <summary>Chuyên viên đã nhập từ nhà phân phối này, cộng từ phiếu nhận hàng chưa xóa theo ngày nghiệp vụ (BR-222).</summary>
    private Task<int> RepReceivedAsync(int distributorId, DateOnly from, DateOnly to) =>
        db.StockReceiptLines.Where(l => l.StockReceipt.DistributorId == distributorId && !l.StockReceipt.IsDeleted
            && l.StockReceipt.BusinessDate >= from && l.StockReceipt.BusinessDate <= to).SumAsync(l => l.Quantity);
}
