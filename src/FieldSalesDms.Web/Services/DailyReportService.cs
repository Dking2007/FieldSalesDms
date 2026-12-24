using System.Globalization;
using FieldSalesDms.Web.Data;
using FieldSalesDms.Web.Domain;
using Microsoft.EntityFrameworkCore;

namespace FieldSalesDms.Web.Services;

/// <summary>Khoảng ngày của Báo cáo theo ngày (BR-195): tuần này, tuần trước, từ đầu tháng. Slug: tuan-nay, tuan-truoc, dau-thang.</summary>
public enum DailyRange { ThisWeek, LastWeek, MonthToDate }

/// <summary>Số liệu của chuyên viên trong bảng chuyên viên × ngày: số bao, nhập hàng, phiếu đơn, điểm rải, doanh thu. Slug: so-bao, nhap, phieu, diem-rai, doanh-thu.</summary>
public enum DailyMetric { Quantity, Received, Visits, Spread, Revenue }

/// <summary>
/// Một ô số liệu: những người này, những ngày này. Spread ("điểm rải") đếm số điểm bán khác nhau có lấy hàng trong cả các ngày của ô, mỗi điểm một lần
/// (ô một ngày là điểm rải của ngày đó; dòng cộng của khoảng không cộng dồn, BR-195). Active: số chuyên viên có ghi phiếu đơn hoặc phiếu nhận.
/// </summary>
public sealed record DailyCell(int Quantity, int Received, int Visits, int SoldVisits, int Spread, int NewOutlets, decimal Revenue, int Active, IReadOnlyDictionary<int, int> ByProduct)
{
    public decimal? SoldPct => Visits == 0 ? null : Math.Round(100m * SoldVisits / Visits, 0);

    public decimal Value(DailyMetric m) => m switch
    {
        DailyMetric.Quantity => Quantity, DailyMetric.Received => Received, DailyMetric.Visits => Visits, DailyMetric.Spread => Spread, _ => Revenue,
    };
}

/// <summary>Một dòng của bảng từng ngày. Prev: số bao cùng thứ tuần trước (hôm nay thì chỉ tính tới cùng giờ); null khi tuần trước chưa có phiếu đơn nào.</summary>
public sealed record DailyDayRow(DateOnly Date, DailyCell Cell, int? Prev, bool IsToday)
{
    public decimal? PctVsPrev => Prev is > 0 ? Math.Round(100m * (Cell.Quantity - Prev.Value) / Prev.Value, 0) : null;
}

public sealed record DailyRepRow(Guid RepId, string Name, string? Area, IReadOnlyList<DailyCell> Days, DailyCell Total);

public sealed record DailyBranchGroup(int? BranchId, string Name, IReadOnlyList<DailyRepRow> Reps, IReadOnlyList<DailyCell> Days, DailyCell Total);

public sealed record DailyReport(DailyRange Range, DateOnly From, DateOnly To, DateOnly Today, IReadOnlyList<DateOnly> Days, int? BranchId, string ScopeName, int RepCount,
    IReadOnlyList<(int Id, string Name)> Products, IReadOnlyList<DailyDayRow> DayRows, DailyCell Total, IReadOnlyList<DailyBranchGroup> Groups,
    IReadOnlyList<(int Id, string Name)> Branches, DateTime NowUtc, bool CanTravel)
{
    /// <summary>Tên của cả phạm vi người xem: Toàn phòng, hoặc các phân hiệu được giao.</summary>
    public string AllName { get; init; } = "Toàn phòng";
}

/// <summary>
/// Báo cáo theo ngày (A43, BR-195): nhiều ngày đặt cạnh nhau cho Trưởng phòng, Tổng hợp (cả phòng) và Giám sát (phân hiệu được giao, BR-53).
/// Số bao, doanh thu cộng từ <see cref="ChainFacts.Sales"/>, nhập từ <see cref="ChainFacts.Receipts"/>, phiếu đơn từ <see cref="SalesQuery.ValidVisits"/>, đều theo
/// ngày nghiệp vụ giờ Việt Nam, nên cộng các ngày của một tuần bằng đúng số tuần ở màn Diễn biến và Báo cáo tổng hợp (BR-222). Chuyên viên thuộc phân hiệu
/// theo <c>AppUser.BranchId</c>, như Báo cáo tổng hợp. Không có vị trí, không có việc giao cho người nào (BR-126, BR-219).
/// </summary>
public class DailyReportService(AppDbContext db, ScopeService scope, ChainFacts chain, IClock clock)
{
    private static readonly CultureInfo Vi = CultureInfo.GetCultureInfo("vi-VN");

    public static string Slug(DailyRange r) => r switch { DailyRange.LastWeek => "tuan-truoc", DailyRange.MonthToDate => "dau-thang", _ => "tuan-nay" };

    public static DailyRange ParseRange(string? slug) => Enum.GetValues<DailyRange>().FirstOrDefault(r => Slug(r) == slug);

    public static string Title(DailyRange r) => r switch { DailyRange.LastWeek => "Tuần trước", DailyRange.MonthToDate => "Từ đầu tháng", _ => "Tuần này" };

    public static string Slug(DailyMetric m) => m switch
    {
        DailyMetric.Received => "nhap", DailyMetric.Visits => "phieu", DailyMetric.Spread => "diem-rai", DailyMetric.Revenue => "doanh-thu", _ => "so-bao",
    };

    public static DailyMetric ParseMetric(string? slug) => Enum.GetValues<DailyMetric>().FirstOrDefault(m => Slug(m) == slug);

    public static string Title(DailyMetric m) => m switch
    {
        DailyMetric.Received => "Nhập hàng", DailyMetric.Visits => "Phiếu đơn", DailyMetric.Spread => "Điểm rải", DailyMetric.Revenue => "Doanh thu", _ => "Số bao",
    };

    /// <summary>[from, to] của khoảng; ngày cuối không quá hôm nay. Tuần tính từ thứ Hai.</summary>
    public static (DateOnly From, DateOnly To) RangeOf(DailyRange r, DateOnly today)
    {
        var monday = WeekMath.WeekStartOf(today);
        return r switch
        {
            DailyRange.LastWeek => (monday.AddDays(-7), monday.AddDays(-1)),
            DailyRange.MonthToDate => (new DateOnly(today.Year, today.Month, 1), today),
            _ => (monday, today),
        };
    }

    private sealed record SaleRow(Guid RepId, int ProductId, int OutletId, DateOnly Date, int Qty, decimal Amount);
    private sealed record Rep(Guid Id, string Name, int? BranchId, string Branch);

    public async Task<DailyReport> GetAsync(UserScope s, DailyRange range, int? branchId, DateOnly today)
    {
        var nowUtc = clock.UtcNow;
        if (branchId is { } b && !scope.CanSeeBranch(s, b)) branchId = null; // phân hiệu ngoài phạm vi: bỏ qua, về cả phạm vi
        var (from, to) = RangeOf(range, today);
        var repIds = scope.Users(s).Where(u => branchId == null || u.BranchId == branchId).Select(u => u.Id);

        var sales = (await chain.Sales(s).Where(f => f.Date >= from.AddDays(-7) && f.Date <= to && repIds.Contains(f.RepId))
            .GroupBy(f => new { f.RepId, f.ProductId, f.OutletId, f.Date })
            .Select(g => new { g.Key.RepId, g.Key.ProductId, g.Key.OutletId, g.Key.Date, Qty = g.Sum(x => x.Qty), Amount = g.Sum(x => x.Amount) }).ToListAsync())
            .Select(x => new SaleRow(x.RepId, x.ProductId, x.OutletId, x.Date, x.Qty, x.Amount)).ToList();
        // Hôm nay so với cùng thứ tuần trước chỉ tính tới cùng giờ (theo giờ lập phiếu)
        var prevCut = nowUtc.AddDays(-7);
        var todayPrev = to == today
            ? await chain.Sales(s).Where(f => f.Date == today.AddDays(-7) && f.AtUtc <= prevCut && repIds.Contains(f.RepId)).SumAsync(f => (int?)f.Qty)
            : null;
        var visits = await scope.ByRep(s, SalesQuery.ValidVisits(db.Visits)).Where(v => v.BusinessDate >= from && v.BusinessDate <= to && repIds.Contains(v.RepId))
            .GroupBy(v => new { v.RepId, v.BusinessDate }).Select(g => new { g.Key.RepId, Date = g.Key.BusinessDate, N = g.Count(), Sold = g.Count(v => v.Result == VisitResult.Sold) })
            .ToListAsync();
        var receipts = await chain.Receipts(s).Where(f => f.Date >= from && f.Date <= to && repIds.Contains(f.RepId))
            .GroupBy(f => new { f.RepId, f.Date }).Select(g => new { g.Key.RepId, g.Key.Date, Qty = g.Sum(x => x.Qty) }).ToListAsync();
        var (fromUtc, toUtc) = (clock.StartOfDayUtc(from), clock.StartOfDayUtc(to.AddDays(1)));
        var newOutlets = (await scope.Outlets(s).Where(o => o.CreatedById != null && repIds.Contains(o.CreatedById.Value) && o.CreatedAtUtc >= fromUtc && o.CreatedAtUtc < toUtc)
            .Select(o => new { RepId = o.CreatedById!.Value, o.CreatedAtUtc }).ToListAsync())
            .Select(o => (o.RepId, Date: clock.BusinessDate(o.CreatedAtUtc))).ToList();

        // Chuyên viên: người còn làm trong phạm vi, cộng người đã nghỉ nhưng có số trong khoảng
        var active = await scope.Reps(s).Where(u => branchId == null || u.BranchId == branchId).Select(u => u.Id).ToListAsync();
        var withData = sales.Where(x => x.Date >= from).Select(x => x.RepId).Concat(visits.Select(v => v.RepId)).Concat(receipts.Select(r => r.RepId)).Concat(newOutlets.Select(o => o.RepId));
        var ids = active.Concat(withData).Distinct().ToList();
        var reps = (await db.Users.AsNoTracking().Where(u => ids.Contains(u.Id))
            .Select(u => new { u.Id, u.FullName, u.BranchId, Branch = u.Branch != null ? u.Branch.Name : null }).ToListAsync())
            .Select(u => new Rep(u.Id, u.FullName, u.BranchId, u.Branch ?? "Chưa có phân hiệu")).OrderBy(r => r.Branch).ThenBy(r => r.Name, StringComparer.Create(Vi, false)).ToList();
        var areas = (await db.SalesAreaAssignments.AsNoTracking().Where(a => ids.Contains(a.RepId) && a.ToDate == null)
            .Select(a => new { a.RepId, a.SalesArea.Name }).ToListAsync())
            .GroupBy(a => a.RepId).ToDictionary(g => g.Key, g => string.Join(", ", g.Select(x => x.Name).Distinct()));

        var days = Enumerable.Range(0, to.DayNumber - from.DayNumber + 1).Select(from.AddDays)
            .Where(d => WorkCalendar.IsWorkingDay(d) || sales.Any(x => x.Date == d) || visits.Any(v => v.Date == d) || receipts.Any(r => r.Date == d)).ToList();
        var productIds = sales.Where(x => x.Date >= from).Select(x => x.ProductId).Distinct().ToList();
        var products = (await db.Products.AsNoTracking().Where(p => productIds.Contains(p.Id)).OrderBy(p => p.SortOrder).ThenBy(p => p.Name).Select(p => new { p.Id, p.Name }).ToListAsync())
            .Select(p => (p.Id, p.Name)).ToList();

        DailyCell Cell(Func<Guid, bool> who, Func<DateOnly, bool> when)
        {
            var ls = sales.Where(x => who(x.RepId) && when(x.Date)).ToList();
            var vs = visits.Where(v => who(v.RepId) && when(v.Date)).ToList();
            var rs = receipts.Where(r => who(r.RepId) && when(r.Date)).ToList();
            var activeReps = vs.Select(v => v.RepId).Concat(rs.Select(r => r.RepId)).Distinct().Count();
            return new(ls.Sum(x => x.Qty), rs.Sum(r => r.Qty), vs.Sum(v => v.N), vs.Sum(v => v.Sold), ls.Select(x => x.OutletId).Distinct().Count(),
                newOutlets.Count(o => who(o.RepId) && when(o.Date)), ls.Sum(x => x.Amount), activeReps,
                ls.GroupBy(x => x.ProductId).ToDictionary(g => g.Key, g => g.Sum(x => x.Qty)));
        }

        var inRange = days.ToHashSet();
        bool InRange(DateOnly d) => inRange.Contains(d);
        var repSet = reps.Select(r => r.Id).ToHashSet();
        bool Anyone(Guid id) => repSet.Contains(id);
        var dayRows = days.Select(d =>
        {
            var c = Cell(Anyone, x => x == d);
            var prevDay = d.AddDays(-7);
            int? prev = d == today ? todayPrev : sales.Any(x => x.Date == prevDay) ? sales.Where(x => x.Date == prevDay).Sum(x => x.Qty) : null;
            return new DailyDayRow(d, c, prev, d == today);
        }).ToList();
        var groups = reps.GroupBy(r => (r.BranchId, r.Branch)).Select(g =>
        {
            var mine = g.Select(r => r.Id).ToHashSet();
            var rows = g.Select(r => new DailyRepRow(r.Id, r.Name, areas.GetValueOrDefault(r.Id), days.Select(d => Cell(x => x == r.Id, x => x == d)).ToList(), Cell(x => x == r.Id, InRange))).ToList();
            return new DailyBranchGroup(g.Key.BranchId, g.Key.Branch, rows, days.Select(d => Cell(mine.Contains, x => x == d)).ToList(), Cell(mine.Contains, InRange));
        }).ToList();
        var branches = (await scope.Branches(s).OrderBy(x => x.Name).Select(x => new { x.Id, x.Name }).ToListAsync()).Select(x => (x.Id, x.Name)).ToList();
        var allName = s.AllBranches ? "Toàn phòng" : branches.Count == 1 ? branches[0].Name : "Các phân hiệu được giao";
        var scopeName = branchId is { } id ? branches.FirstOrDefault(x => x.Id == id).Name ?? "" : allName;
        return new(range, from, to, today, days, branchId, scopeName, reps.Count, products, dayRows, Cell(Anyone, InRange), groups, branches, nowUtc,
            !s.IsRep && s.Can(Perm.TravelView)) { AllName = allName };
    }

    /// <summary>Bảng xuất Excel: mỗi dòng là một chuyên viên trong một ngày (BR-195).</summary>
    public static ReportTable ExcelTable(DailyReport r)
    {
        List<ReportColumn> cols =
        [
            new("Ngày", ColumnKind.Text), new("Thứ", ColumnKind.Text), new("Phân hiệu", ColumnKind.Text), new("Chuyên viên", ColumnKind.Text), new("Khu vực", ColumnKind.Text),
            .. r.Products.Select(p => new ReportColumn(p.Name, ColumnKind.Integer, true)),
            new("Tổng bán (bao)", ColumnKind.Integer, true), new("Phiếu đơn", ColumnKind.Integer, true), new("Phiếu có bán", ColumnKind.Integer, true),
            new("Điểm rải", ColumnKind.Integer), new("Điểm mới", ColumnKind.Integer, true), new("Nhập (bao)", ColumnKind.Integer, true), new("Doanh thu (đồng)", ColumnKind.Money, true),
        ];
        var rows = new List<object?[]>();
        for (var i = 0; i < r.Days.Count; i++)
            foreach (var g in r.Groups)
                foreach (var rep in g.Reps)
                {
                    var c = rep.Days[i];
                    rows.Add([
                        r.Days[i].ToString("dd/MM/yyyy"), WeekMath.DayName(r.Days[i].DayOfWeek), g.Name, rep.Name, rep.Area ?? "",
                        .. r.Products.Select(p => (object?)c.ByProduct.GetValueOrDefault(p.Id)),
                        c.Quantity, c.Visits, c.SoldVisits, c.Spread, c.NewOutlets, c.Received, c.Revenue,
                    ]);
                }
        return new(cols, rows);
    }
}
