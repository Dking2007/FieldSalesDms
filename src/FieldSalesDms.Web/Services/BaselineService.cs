using FieldSalesDms.Web.Data;
using FieldSalesDms.Web.Domain;
using Microsoft.EntityFrameworkCore;

namespace FieldSalesDms.Web.Services;

/// <summary>
/// Ngày làm việc của chuyên viên trong một tháng (BR-115). Month: mọi ngày làm việc của tháng; Employed: trong thời gian làm việc
/// [StartDate, EndDate] và không quá asOf; WorkingDays: Employed trừ ngày Nghỉ trong kế hoạch tuần. Days: các ngày của WorkingDays.
/// </summary>
public sealed record RepWorkDays(int MonthWorkingDays, int EmployedWorkingDays, int WorkingDays, IReadOnlyList<DateOnly> Days);

public enum BaselineSource { SameMonthLastYear, Last3MonthAverage }

/// <summary>Mốc so sánh K01 (doanh thu, VND), K02 (sản lượng, bao) sau khi đã chia theo ngày làm việc và nhân hệ số chuyên viên mới.</summary>
public sealed record Baseline(decimal Revenue, decimal Quantity, BaselineSource Source, decimal ProrateFactor, decimal RampFactor);

/// <summary>
/// Mốc so sánh tự tính (BR-114, 115, 146, 183). Không ai nhập tay. Mốc theo khu vực = các điểm bán đang giao cho chuyên viên
/// (một người một khu vực, BR-179); bàn giao thì người nhận dùng lịch sử của các điểm đó. Độ dài dữ liệu tính từ phiếu đầu tiên tại các điểm đó.
/// Ngày Nghỉ chỉ bớt mẫu số K04, K09, không hạ mốc (câu hỏi mở 1, mặc định).
/// </summary>
public class BaselineService(AppDbContext db, SettingService settings)
{
    public async Task<RepWorkDays> GetWorkDaysAsync(Guid repId, int year, int month, DateOnly asOf)
    {
        var (monthStart, monthEnd) = MonthRange(year, month);
        var rep = await db.Users.AsNoTracking().Where(u => u.Id == repId).Select(u => new { u.StartDate, u.EndDate }).SingleAsync();
        var from = Max(monthStart, rep.StartDate ?? monthStart);
        var to = Min(Min(monthEnd, asOf), rep.EndDate ?? monthEnd);
        var employed = WorkCalendar.Days(from, to).ToList();
        var off = await db.PlanDays.AsNoTracking()
            .Where(d => d.WeeklyPlan.RepId == repId && d.DayType == PlanDayType.Off && d.Date >= from && d.Date <= to)
            .Select(d => d.Date).ToListAsync();
        var days = employed.Where(d => !off.Contains(d)).ToList();
        return new(WorkCalendar.Count(monthStart, monthEnd), employed.Count, days.Count, days);
    }

    /// <summary>null: khu vực chưa đủ một tháng trọn dữ liệu, K01, K02 chưa tính (BR-183).</summary>
    public async Task<Baseline?> ForRepAsync(Guid repId, int year, int month, DateOnly asOf)
    {
        var ids = await db.Outlets.AsNoTracking().Where(o => o.AssignedRepId == repId && o.MergedIntoId == null).Select(o => o.Id).ToListAsync();
        if (ids.Count == 0) return null;
        var first = await SalesQuery.ValidVisits(db.Visits).Where(v => ids.Contains(v.OutletId)).MinAsync(v => (DateOnly?)v.BusinessDate);
        if (first is not { } f) return null;

        var monthStart = new DateOnly(year, month, 1);
        var firstFull = f.Day == 1 ? f : new DateOnly(f.Year, f.Month, 1).AddMonths(1);
        var fullMonths = MonthIndex(monthStart) - MonthIndex(firstFull);
        if (fullMonths < 1) return null;

        decimal rev, qty;
        BaselineSource source;
        if (fullMonths >= 12)
        {
            var ly = monthStart.AddYears(-1);
            (rev, qty) = await SumAsync(ids, ly, ly.AddMonths(1).AddDays(-1));
            source = BaselineSource.SameMonthLastYear;
        }
        else
        {
            var n = Math.Min(3, fullMonths);
            (rev, qty) = (0, 0);
            for (var k = 1; k <= n; k++)
            {
                var m = monthStart.AddMonths(-k);
                var (r, q) = await SumAsync(ids, m, m.AddMonths(1).AddDays(-1));
                (rev, qty) = (rev + r, qty + q);
            }
            (rev, qty) = (rev / n, qty / n);
            source = BaselineSource.Last3MonthAverage;
        }

        var wd = await GetWorkDaysAsync(repId, year, month, asOf);
        var prorate = wd.MonthWorkingDays == 0 ? 0 : (decimal)wd.EmployedWorkingDays / wd.MonthWorkingDays;
        var ramp = await RampAsync(repId, year, month);
        return new(Math.Round(rev * prorate * ramp, 0, MidpointRounding.AwayFromZero), Math.Round(qty * prorate * ramp, 2, MidpointRounding.AwayFromZero), source, prorate, ramp);
    }

    /// <summary>Doanh thu và số bao của phiếu có bán tại các điểm này, theo ngày nghiệp vụ trong [from, to].</summary>
    public async Task<(decimal Revenue, decimal Quantity)> SumAsync(IReadOnlyCollection<int> outletIds, DateOnly from, DateOnly to)
    {
        var r = (await SalesQuery.ValidLines(db).Where(l => outletIds.Contains(l.Visit.OutletId) && l.Visit.BusinessDate >= from && l.Visit.BusinessDate <= to)
            .GroupBy(_ => 1).Select(g => new { Rev = g.Sum(l => l.Amount), Qty = g.Sum(l => l.Quantity) }).ToListAsync()).SingleOrDefault();
        return r is null ? (0, 0) : (r.Rev, r.Qty);
    }

    /// <summary>Hệ số chuyên viên mới theo tháng làm việc thứ mấy (BR-146, NewRepRampPercent "50,75,100"). Chưa ghi ngày vào làm thì 1.</summary>
    public async Task<decimal> RampAsync(Guid repId, int year, int month)
    {
        var start = await db.Users.AsNoTracking().Where(u => u.Id == repId).Select(u => u.StartDate).SingleAsync();
        if (start is not { } s) return 1m;
        var r = await settings.GetIntListAsync("NewRepRampPercent", [50, 75, 100]);
        var index = MonthIndex(new DateOnly(year, month, 1)) - MonthIndex(s) + 1;
        if (index < 1) return 0m;
        var pct = index <= r.Length ? r[index - 1] : r[^1];
        return pct / 100m;
    }

    public static (DateOnly Start, DateOnly End) MonthRange(int year, int month)
    {
        var s = new DateOnly(year, month, 1);
        return (s, s.AddMonths(1).AddDays(-1));
    }

    private static int MonthIndex(DateOnly d) => d.Year * 12 + d.Month;
    private static DateOnly Max(DateOnly a, DateOnly b) => a > b ? a : b;
    private static DateOnly Min(DateOnly a, DateOnly b) => a < b ? a : b;
}
