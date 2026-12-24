using FieldSalesDms.Web.Domain;
using Microsoft.EntityFrameworkCore;

namespace FieldSalesDms.Web.Services;

/// <summary>Bộ lọc Chuỗi hàng: khoảng ngày nghiệp vụ, tỉnh, sản phẩm; nhà phân phối dùng cho Truy xuất hàng.</summary>
public record ChainFilter(DateOnly From, DateOnly To, int? ProvinceId = null, int? ProductId = null, int? DistributorId = null);

/// <summary>
/// Bốn con số của chuỗi hàng (BR-186) và phần còn lại ở mỗi tầng (BR-190, BR-222). OtherChannel = bán ra − chuyên viên nhập, có thể âm
/// (chuyên viên nhập nhiều hơn số nhà phân phối báo bán ra): giao diện ghi "lệch … bao", không giấu bằng số 0.
/// DistributorStock là tồn sổ sách cuối ngày To; RepOnHand là hàng trên tay chuyên viên cuối ngày To.
/// </summary>
public record ChainSummary(long CompanyShipped, long DistributorSold, long RepReceived, long RepSold, long DistributorStock, long RepOnHand, long OtherChannel,
    int ExcludedPartialReports, int SoldOutlets, IReadOnlyList<DistributorChainRow> Rows, IReadOnlyList<ChainWeek> Weeks12)
{
    public bool HasReports => Rows.Any(r => r.HasReport);
}

/// <summary>Một nhà phân phối trong kỳ. Sold, OtherChannel, Share null khi không có báo cáo bán ra nằm trọn trong kỳ.</summary>
public record DistributorChainRow(int DistributorId, string Name, string Province, DistributorStatus Status, long Shipped, long? Sold, long RepReceived,
    long Stock, decimal? DaysOfSupply, decimal? DepartmentShare, IReadOnlyList<ChainFlag> Flags, DateOnly? ReportedTo)
{
    public bool HasReport => Sold is not null;
    public long? OtherChannel => Sold - RepReceived;
}

public enum ChainFlag { Mismatch, OverStock, ReportOverdue, Registering, LicenseExpiring }

public record ChainWeek(DateOnly WeekStart, long Shipped, long RepReceived, long RepSold);

/// <summary>
/// Chuỗi hàng A36 (BR-186, BR-190, BR-222). Mọi số cộng từ chứng từ qua <see cref="ChainFacts"/>, tồn nhà phân phối lấy đúng sổ nhà phân phối
/// (<see cref="DistributorLedgerService"/>), hàng trên tay lấy đúng chuyển động của <see cref="StockService"/>: một nguồn số cho mọi màn.
/// </summary>
public class SupplyChainService(ScopeService scope, ChainFacts facts, StockService stock, DistributorLedgerService ledger, SettingService settings, IClock clock, ReadCache cache)
{
    public Task<ChainSummary> GetAsync(UserScope s, ChainFilter f) => cache.GetAsync(s, $"chain|{f}|{clock.BusinessDate(clock.UtcNow):yyyyMMdd}", () => LoadAsync(s, f));

    private async Task<ChainSummary> LoadAsync(UserScope s, ChainFilter f)
    {
        var (from, to) = (f.From, f.To);
        var today = clock.BusinessDate(clock.UtcNow);

        var ships = await facts.Shipments(s).Where(x => x.Date >= from && x.Date <= to && (f.ProvinceId == null || x.ProvinceId == f.ProvinceId)
            && (f.ProductId == null || x.ProductId == f.ProductId) && (f.DistributorId == null || x.DistributorId == f.DistributorId)).ToListAsync();
        var reports = await facts.ReportsTouchingAsync(s, from, to, f.ProvinceId, f.ProductId, f.DistributorId);
        var counted = reports.Where(r => ChainFacts.Inside(r, from, to)).ToList();
        var receipts = await facts.Receipts(s).Where(x => x.Date >= from && x.Date <= to && (f.ProvinceId == null || x.ProvinceId == f.ProvinceId)
            && (f.ProductId == null || x.ProductId == f.ProductId) && (f.DistributorId == null || x.DistributorId == f.DistributorId)).ToListAsync();
        var sales = SalesQuery(s, f).Where(x => x.Date >= from && x.Date <= to);
        var repSold = await sales.SumAsync(x => (long?)x.Qty) ?? 0;
        var soldOutlets = await sales.Select(x => x.OutletId).Distinct().CountAsync();

        var distributors = await scope.Distributors(s).AsNoTracking()
            .Where(d => (f.ProvinceId == null || d.ProvinceId == f.ProvinceId) && (f.DistributorId == null || d.Id == f.DistributorId))
            .Select(d => new { d.Id, d.Name, Province = d.Province.Name, d.Status, d.LicenseExpiresOn }).OrderBy(d => d.Name).ToListAsync();
        var books = await ledger.AllAsync(s, to);
        var overStockDays = await settings.GetIntAsync("DistributorOverStockDays", 30);

        var rows = new List<DistributorChainRow>();
        foreach (var d in distributors)
        {
            var shipped = ships.Where(x => x.DistributorId == d.Id).Sum(x => (long)x.Qty);
            var own = counted.Where(r => r.DistributorId == d.Id).ToList();
            long? sold = own.Count == 0 ? null : own.Sum(r => (long)r.Qty);
            var received = receipts.Where(x => x.DistributorId == d.Id).Sum(x => (long)x.Qty);
            var book = books.GetValueOrDefault(d.Id);
            long stockLeft = book is null ? 0 : f.ProductId is { } p ? book.StockByProduct.GetValueOrDefault(p) : book.Total.Stock;
            var reportedDays = own.Select(r => (r.ReportId, Days: r.To.DayNumber - r.From.DayNumber + 1)).Distinct().Sum(x => x.Days);
            decimal? days = sold > 0 && reportedDays > 0 ? Math.Round(stockLeft / ((decimal)sold.Value / reportedDays), 1) : null;
            decimal? share = sold > 0 ? (decimal)received / sold.Value : null;

            var flags = new List<ChainFlag>();
            if (d.Status == DistributorStatus.Registering) flags.Add(ChainFlag.Registering);
            if (sold is not null && received > sold) flags.Add(ChainFlag.Mismatch);
            if (days > overStockDays) flags.Add(ChainFlag.OverStock);
            if (d.Status == DistributorStatus.Active && book?.Total.ReportLate == true) flags.Add(ChainFlag.ReportOverdue);
            if (d.Status == DistributorStatus.Active && DistributorService.LicenseExpiringSoon(d.LicenseExpiresOn, today)) flags.Add(ChainFlag.LicenseExpiring);

            var quiet = shipped == 0 && sold is null && received == 0 && stockLeft == 0;
            if (quiet && d.Status is DistributorStatus.Stopped or DistributorStatus.Suspended) continue;
            rows.Add(new(d.Id, d.Name, d.Province, d.Status, shipped, sold, received, stockLeft, days, share, flags, book?.ReportedTo));
        }

        var repOnHand = await RepOnHandAsync(s, f);
        var weeks = await WeeksAsync(s, f);
        long totalShipped = ships.Sum(x => (long)x.Qty), totalSold = counted.Sum(x => (long)x.Qty), totalReceived = receipts.Sum(x => (long)x.Qty);
        return new(totalShipped, totalSold, totalReceived, repSold, rows.Sum(r => r.Stock), repOnHand, totalSold - totalReceived,
            reports.Where(r => ChainFacts.Partial(r, from, to)).Select(r => r.ReportId).Distinct().Count(), soldOutlets, rows, weeks);
    }

    /// <summary>Phiếu bán trong phạm vi, lọc tỉnh theo tỉnh của điểm bán. Lọc theo nhà phân phối thì không áp dụng ở đây (Truy xuất hàng tự gắn theo lần nhập).</summary>
    private IQueryable<SaleFact> SalesQuery(UserScope s, ChainFilter f) =>
        facts.Sales(s).Where(x => (f.ProvinceId == null || x.ProvinceId == f.ProvinceId) && (f.ProductId == null || x.ProductId == f.ProductId));

    /// <summary>Hàng trên tay cuối ngày To của các chuyên viên trong phạm vi (tỉnh theo phân hiệu của chuyên viên), đúng công thức BR-21.</summary>
    private async Task<long> RepOnHandAsync(UserScope s, ChainFilter f)
    {
        var reps = scope.Users(s).Where(u => f.ProvinceId == null || (u.Branch != null && u.Branch.ProvinceId == f.ProvinceId)).Select(u => u.Id);
        return await stock.Movements().Where(m => reps.Contains(m.RepId) && m.BusinessDate <= f.To && (f.ProductId == null || m.ProductId == f.ProductId))
            .SumAsync(m => (long?)m.Quantity) ?? 0;
    }

    /// <summary>12 tuần (Thứ Hai đầu tuần) kết thúc ở tuần có ngày To. Nhà phân phối báo theo kỳ nên không có đường bán ra theo tuần (câu hỏi mở 22).</summary>
    private async Task<IReadOnlyList<ChainWeek>> WeeksAsync(UserScope s, ChainFilter f)
    {
        var last = WeekMath.WeekStartOf(f.To);
        var first = last.AddDays(-77);
        var ships = await facts.Shipments(s).Where(x => x.Date >= first && x.Date <= f.To && (f.ProvinceId == null || x.ProvinceId == f.ProvinceId)
            && (f.ProductId == null || x.ProductId == f.ProductId) && (f.DistributorId == null || x.DistributorId == f.DistributorId))
            .GroupBy(x => x.Date).Select(g => new { g.Key, Qty = g.Sum(x => x.Qty) }).ToListAsync();
        var receipts = await facts.Receipts(s).Where(x => x.Date >= first && x.Date <= f.To && (f.ProvinceId == null || x.ProvinceId == f.ProvinceId)
            && (f.ProductId == null || x.ProductId == f.ProductId) && (f.DistributorId == null || x.DistributorId == f.DistributorId))
            .GroupBy(x => x.Date).Select(g => new { g.Key, Qty = g.Sum(x => x.Qty) }).ToListAsync();
        var sales = await SalesQuery(s, f).Where(x => x.Date >= first && x.Date <= f.To).GroupBy(x => x.Date).Select(g => new { g.Key, Qty = g.Sum(x => x.Qty) }).ToListAsync();
        return Enumerable.Range(0, 12).Select(i => first.AddDays(7 * i)).Select(w => new ChainWeek(w,
            ships.Where(x => WeekMath.WeekStartOf(x.Key) == w).Sum(x => (long)x.Qty),
            receipts.Where(x => WeekMath.WeekStartOf(x.Key) == w).Sum(x => (long)x.Qty),
            sales.Where(x => WeekMath.WeekStartOf(x.Key) == w).Sum(x => (long)x.Qty))).ToList();
    }

    /// <summary>Nút nhanh Tháng này · Quý · Năm, đến hôm nay.</summary>
    public static (DateOnly From, DateOnly To) Range(string? key, DateOnly today) => key switch
    {
        "quy" => (new DateOnly(today.Year, (today.Month - 1) / 3 * 3 + 1, 1), today),
        "nam" => (new DateOnly(today.Year, 1, 1), today),
        _ => (new DateOnly(today.Year, today.Month, 1), today),
    };

    public static string FlagText(ChainFlag flag) => flag switch
    {
        ChainFlag.Mismatch => "Số lệch",
        ChainFlag.OverStock => "Hàng đọng ở nhà phân phối",
        ChainFlag.ReportOverdue => "Chưa báo bán ra",
        ChainFlag.Registering => "Đang đăng ký, chưa có số",
        ChainFlag.LicenseExpiring => "Giấy phép sắp hết hạn",
        _ => "",
    };

    public static string FlagClass(ChainFlag flag) => flag switch { ChainFlag.Mismatch => "bad", ChainFlag.Registering => "info", _ => "warn" };
}
