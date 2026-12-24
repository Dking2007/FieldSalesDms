using System.Globalization;
using FieldSalesDms.Web.Data;
using FieldSalesDms.Web.Domain;
using Microsoft.EntityFrameworkCore;

namespace FieldSalesDms.Web.Services;

public sealed record SessionTreeMonth(int Year, int Month, SessionStatus? Status, int? Quantity, bool IsCurrent)
{
    public string Href => $"/admin/phien-thang/{Year}/{Month}";
    public bool IsClosed => Status == SessionStatus.Closed;
}

public sealed record SessionTreeQuarter(int Year, int Quarter, IReadOnlyList<SessionTreeMonth> Months, bool IsExpanded)
{
    public string Href => $"/admin/phien-thang/{Year}/q{Quarter}";
}

public sealed record SessionTreeYear(int Year, IReadOnlyList<SessionTreeQuarter> Quarters, bool IsExpanded)
{
    public string Href => $"/admin/phien-thang/{Year}";
}

/// <summary>Một tháng trong màn năm hoặc quý: sản lượng, cùng kỳ, trạng thái phiên, hướng xử lý đạt / tổng (từ Tổng kết phiên).</summary>
public sealed record SessionPeriodRow(int Year, int Month, int Quantity, int? QuantityLastYear, SessionStatus? Status, int? DirectivesAchieved, int? DirectivesTotal)
{
    public string Href => $"/admin/phien-thang/{Year}/{Month}";
    public string Label => $"Tháng {Month}";
    public decimal? PctVsLastYear => QuantityLastYear is > 0 and var ly ? Math.Round(100m * (Quantity - ly) / ly, 1, MidpointRounding.AwayFromZero) : null;
}

public sealed record SessionPeriodView(string Title, IReadOnlyList<SessionPeriodRow> Rows)
{
    public int Quantity => Rows.Sum(r => r.Quantity);
    /// <summary>Số tháng có số liệu cùng kỳ; ít hơn số tháng đang xem thì màn hình phải nói rõ (BR-183).</summary>
    public int LastYearMonths => Rows.Count(r => r.QuantityLastYear is not null);
    public int? QuantityLastYear => Rows.Any(r => r.QuantityLastYear is not null) ? Rows.Sum(r => r.QuantityLastYear ?? 0) : null;
}

/// <summary>Một ngày của màn tuần: phiếu đơn, sản lượng, phiếu nhận, chuyên viên đã chốt ngày / có hoạt động.</summary>
public sealed record SessionDayRow(DateOnly Date, int Visits, int Quantity, int Receipts, int ReceivedQty, int RepsClosed, int RepsActive);

public sealed record SessionWeekView(int Year, int Week, DateOnly From, DateOnly To, IReadOnlyList<SessionDayRow> Days);

/// <summary>Bước 1 Nhìn lại: phiên đang chạy (tháng trước tháng chuẩn bị).</summary>
public sealed record PrepareLookBack(string Title, SessionSummary Summary, int? ProjectedQty, int DirectivesAchieved, int DirectivesTotal, int CarriedOverQty, bool CarriedOverProvisional);

/// <summary>Bước 3 Tham khảo: theo phân hiệu, cùng tháng năm trước và bình quân 3 tháng gần nhất. Chỉ để tham khảo, không giao xuống.</summary>
public sealed record PrepareReference(string Branch, int? SameMonthLastYear, int? Last3MonthAverage, int Reps);

/// <summary>
/// Dữ liệu cho màn Phiên tháng (screens.md mục E): cây Năm → Quý → Tháng → Tuần, màn năm, quý, tuần, trình chuẩn bị 4 bước.
/// Số bán cùng nguồn với báo cáo (ReportService), theo phạm vi người xem.
/// </summary>
public class SessionViewService(AppDbContext db, ReportService reports, SessionStockService stock, MonthSessionService sessions, ScopeService scope, IClock clock)
{
    public DateOnly Today => clock.BusinessDate(clock.UtcNow);

    /// <summary>Cây: các năm có phiên và năm nay, mới trước; chỉ mở năm và quý đang chọn (design-system §6c). Sản lượng chỉ tính cho năm đang chọn.</summary>
    public async Task<IReadOnlyList<SessionTreeYear>> TreeAsync(UserScope s, int selectedYear, int? selectedMonth)
    {
        var today = Today;
        var years = await db.MonthSessions.AsNoTracking().Select(x => x.Year).Distinct().ToListAsync();
        years = years.Append(today.Year).Append(selectedYear).Distinct().OrderDescending().ToList();
        var statuses = await db.MonthSessions.AsNoTracking().Select(x => new { x.Year, x.Month, x.Status }).ToListAsync();
        var qty = await MonthlyQuantityAsync(s, selectedYear);
        var selectedQuarter = selectedMonth is { } sm ? (sm - 1) / 3 + 1 : selectedYear == today.Year ? (today.Month - 1) / 3 + 1 : 0;
        return years.Select(y => new SessionTreeYear(y, Enumerable.Range(1, 4).Select(q => new SessionTreeQuarter(y, q,
            Enumerable.Range(q * 3 - 2, 3).Where(m => new DateOnly(y, m, 1) <= today.AddMonths(1) || statuses.Any(x => x.Year == y && x.Month == m))
                .Select(m => new SessionTreeMonth(y, m, statuses.FirstOrDefault(x => x.Year == y && x.Month == m)?.Status,
                    y == selectedYear ? qty.GetValueOrDefault(m) : null, y == today.Year && m == today.Month)).ToList(),
            y == selectedYear && q == selectedQuarter)).Where(q => q.Months.Count > 0).ToList(), y == selectedYear)).ToList();
    }

    /// <summary>Sản lượng từng tháng của năm trong phạm vi người xem.</summary>
    private async Task<Dictionary<int, int>> MonthlyQuantityAsync(UserScope s, int year) =>
        (await reports.SalesSummaryAsync(s, new DateOnly(year, 1, 1), new DateOnly(year, 12, 31), SalesGroupBy.Month))
            .ToDictionary(r => int.Parse(r.Key[5..], CultureInfo.InvariantCulture), r => r.Quantity);

    private async Task<IReadOnlyList<SessionPeriodRow>> RowsAsync(UserScope s, int year, IReadOnlyList<int> months)
    {
        var cur = await MonthlyQuantityAsync(s, year);
        var ly = await MonthlyQuantityAsync(s, year - 1);
        var list = await db.MonthSessions.AsNoTracking().Include(x => x.Directives).Where(x => x.Year == year && months.Contains(x.Month)).ToListAsync();
        var today = Today;
        return months.Where(m => new DateOnly(year, m, 1) <= today || list.Any(x => x.Month == m)).Select(m =>
        {
            var session = list.FirstOrDefault(x => x.Month == m);
            var review = session is null ? null : MonthSessionService.ReadReview(session);
            int? achieved = review?.AchievedCount ?? session?.Directives.Count(d => DirectiveMetrics.IsAchieved(d) == true);
            int? total = review?.Directives.Count ?? session?.Directives.Count;
            return new SessionPeriodRow(year, m, cur.GetValueOrDefault(m), ly.TryGetValue(m, out var l) && l > 0 ? l : null, session?.Status, achieved, total);
        }).ToList();
    }

    public async Task<SessionPeriodView> YearAsync(UserScope s, int year) =>
        new($"Năm {year}", await RowsAsync(s, year, Enumerable.Range(1, 12).ToList()));

    public async Task<SessionPeriodView> QuarterAsync(UserScope s, int year, int quarter) =>
        new($"Quý {quarter}/{year}", await RowsAsync(s, year, Enumerable.Range(quarter * 3 - 2, 3).ToList()));

    /// <summary>Tuần ISO trong tháng: các ngày làm việc của tuần (cắt theo tháng), mỗi ngày phiếu đơn, sản lượng, phiếu nhận, chuyên viên chốt ngày / có hoạt động.</summary>
    public async Task<SessionWeekView> WeekAsync(UserScope s, int year, int month, int isoWeek)
    {
        var monday = DateOnly.FromDateTime(ISOWeek.ToDateTime(year, isoWeek, DayOfWeek.Monday));
        var (first, last) = (new DateOnly(year, month, 1), MonthClose.LastDay(year, month));
        var from = monday < first ? first : monday;
        var to = monday.AddDays(6) > last ? last : monday.AddDays(6);
        var visits = await scope.ByRep(s, SalesQuery.ValidVisits(db.Visits)).Where(v => v.BusinessDate >= from && v.BusinessDate <= to)
            .GroupBy(v => v.BusinessDate).Select(g => new { Day = g.Key, N = g.Count(), Reps = g.Select(v => v.RepId).Distinct().Count() }).ToDictionaryAsync(x => x.Day);
        var qty = (await reports.SalesSummaryAsync(s, from, to, SalesGroupBy.Day)).ToDictionary(r => DateOnly.ParseExact(r.Key, "yyyy-MM-dd", CultureInfo.InvariantCulture), r => r.Quantity);
        var receipts = await scope.ByRep(s, db.StockReceipts).Where(r => !r.IsDeleted && r.BusinessDate >= from && r.BusinessDate <= to)
            .GroupBy(r => r.BusinessDate).Select(g => new { Day = g.Key, N = g.Count(), Qty = g.SelectMany(r => r.Lines).Sum(l => (int?)l.Quantity) ?? 0 }).ToDictionaryAsync(x => x.Day);
        var closes = await scope.ByRep(s, db.DayCloses).Where(c => c.BusinessDate >= from && c.BusinessDate <= to)
            .GroupBy(c => c.BusinessDate).Select(g => new { Day = g.Key, N = g.Select(c => c.RepId).Distinct().Count() }).ToDictionaryAsync(x => x.Day, x => x.N);
        var days = WorkCalendar.Days(from, to).Select(d => new SessionDayRow(d, visits.GetValueOrDefault(d)?.N ?? 0, qty.GetValueOrDefault(d),
            receipts.GetValueOrDefault(d)?.N ?? 0, receipts.GetValueOrDefault(d)?.Qty ?? 0, closes.GetValueOrDefault(d), visits.GetValueOrDefault(d)?.Reps ?? 0)).ToList();
        return new(year, isoWeek, from, to, days);
    }

    /// <summary>Các tuần ISO có ngày trong tháng (Thứ Hai đầu tuần).</summary>
    public static IReadOnlyList<(int Week, DateOnly From, DateOnly To)> WeeksOf(int year, int month)
    {
        var (first, last) = (new DateOnly(year, month, 1), MonthClose.LastDay(year, month));
        var list = new List<(int, DateOnly, DateOnly)>();
        for (var d = WeekMath.WeekStartOf(first); d <= last; d = d.AddDays(7))
        {
            var from = d < first ? first : d;
            var to = d.AddDays(6) > last ? last : d.AddDays(6);
            list.Add((ISOWeek.GetWeekOfYear(d.ToDateTime(TimeOnly.MinValue)), from, to));
        }
        return list;
    }

    /// <summary>Bước 1 Nhìn lại cho phiên (year, month): số của tháng trước đó (phiên đang chạy hoặc vừa xong), dự kiến hết tháng, tồn sẽ chuyển sang.</summary>
    public async Task<PrepareLookBack> LookBackAsync(UserScope s, int year, int month)
    {
        var (py, pm) = MonthSessionService.Prev(year, month);
        var today = Today;
        var sum = await stock.SummaryAsync(s, py, pm, today);
        int? projected = sum.WorkingDayIndex == 0 ? null : (int)Math.Round((decimal)sum.SoldQty * sum.WorkingDayTotal / sum.WorkingDayIndex);
        var prev = await sessions.GetAsync(py, pm);
        var review = prev is null ? null : MonthSessionService.ReadReview(prev);
        var achieved = review?.AchievedCount ?? prev?.Directives.Count(d => DirectiveMetrics.IsAchieved(d) == true) ?? 0;
        var total = review?.Directives.Count ?? prev?.Directives.Count ?? 0;
        var first = new DateOnly(year, month, 1);
        var carried = await stock.CarriedOverAsync(first);
        var provisional = await stock.OpeningIsProvisionalAsync(year, month);
        return new(SessionLabels.Title(py, pm), sum, projected, achieved, total, carried, provisional);
    }

    /// <summary>Bước 3 Tham khảo theo phân hiệu: cùng tháng năm trước, bình quân 3 tháng trước tháng chuẩn bị, số chuyên viên. Toàn phòng (người chuẩn bị là Trưởng phòng).</summary>
    public async Task<IReadOnlyList<PrepareReference>> ReferenceAsync(UserScope s, int year, int month)
    {
        var first = new DateOnly(year, month, 1);
        var ly = (await reports.SalesSummaryAsync(s, first.AddYears(-1), first.AddMonths(1).AddDays(-1).AddYears(-1), SalesGroupBy.Branch)).ToDictionary(r => r.Key, r => r.Quantity);
        var last3 = (await reports.SalesSummaryAsync(s, first.AddMonths(-3), first.AddDays(-1), SalesGroupBy.Branch)).ToDictionary(r => r.Key, r => r.Quantity);
        var reps = await scope.Reps(s).Where(u => u.BranchId != null).GroupBy(u => u.BranchId!.Value).Select(g => new { g.Key, N = g.Count() }).ToDictionaryAsync(x => x.Key, x => x.N);
        var branches = await scope.Branches(s).AsNoTracking().OrderBy(b => b.Name).Select(b => new { b.Id, b.Name }).ToListAsync();
        return branches.Select(b =>
        {
            var key = b.Id.ToString(CultureInfo.InvariantCulture);
            return new PrepareReference(b.Name, ly.TryGetValue(key, out var l) && l > 0 ? l : null, last3.TryGetValue(key, out var t) && t > 0 ? (int)Math.Round(t / 3m) : null,
                reps.GetValueOrDefault(b.Id));
        }).Where(r => r.Reps > 0 || r.SameMonthLastYear is not null || r.Last3MonthAverage is not null).ToList();
    }
}
