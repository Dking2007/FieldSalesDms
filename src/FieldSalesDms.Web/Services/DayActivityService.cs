using FieldSalesDms.Web.Data;
using FieldSalesDms.Web.Domain;
using Microsoft.EntityFrameworkCore;

namespace FieldSalesDms.Web.Services;

public enum DayEventKind { Sale, NoSale, Receipt, NewOutlet }

/// <summary>Một việc chuyên viên ghi trên phần mềm. Distance (mét tới điểm bán) chỉ có khi người xem được xem vị trí (BR-126).</summary>
public sealed record DayEvent(DayEventKind Kind, Guid RepId, DateTime AtLocal, string Place, int Qty, decimal Amount, string Detail, int? Distance = null)
{
    public int Minute => AtLocal.Hour * 60 + AtLocal.Minute;

    public static string Title(DayEventKind k) => k switch { DayEventKind.Sale => "Bán", DayEventKind.NoSale => "Không bán", DayEventKind.Receipt => "Nhập ở nhà phân phối", _ => "Điểm mới" };
}

/// <summary>Idle: chữ hiện khi chưa có việc nào trong ngày (Nghỉ, Đi nhận hàng, Chưa có hoạt động).</summary>
public sealed record DayRepRow(Guid RepId, string Name, string Branch, string? Area, IReadOnlyList<DayEvent> Events, string Idle)
{
    public int Sold => Events.Where(e => e.Kind == DayEventKind.Sale).Sum(e => e.Qty);
    public int Received => Events.Where(e => e.Kind == DayEventKind.Receipt).Sum(e => e.Qty);
    public int Places => Events.Where(e => e.Kind == DayEventKind.Receipt).Select(e => e.Place).Distinct().Count();
}

/// <summary>Spread: số điểm bán khác nhau có lấy hàng. PrevQty: số bao ngày làm việc trước tính đến cùng giờ, null khi ngày đó không có phiếu.</summary>
public sealed record DayView(DateOnly Day, DateOnly Today, DateTime NowLocal, int? BranchId, IReadOnlyList<DayRepRow> Reps, int Spread, int? PrevQty, bool CanTravel,
    IReadOnlyList<(int Id, string Name)> Branches)
{
    public bool IsToday => Day == Today;
    public IEnumerable<DayEvent> Events => Reps.SelectMany(r => r.Events);
    public int Sold => Reps.Sum(r => r.Sold);
    public int Received => Reps.Sum(r => r.Received);
    public int Visits => Events.Count(e => e.Kind is DayEventKind.Sale or DayEventKind.NoSale);
    public int SoldVisits => Events.Count(e => e.Kind == DayEventKind.Sale);
    public decimal Revenue => Events.Sum(e => e.Amount);
    public int ActiveReps => Reps.Count(r => r.Events.Count > 0);
    public int? PctVsPrev => PrevQty is > 0 ? (int)Math.Round(100m * (Sold - PrevQty.Value) / PrevQty.Value, 0, MidpointRounding.AwayFromZero) : null;
}

/// <summary>
/// Số liệu trong một ngày (A38, BR-195): từng chuyên viên một dòng thời gian. Chỉ dùng các lần chuyên viên ghi trên phần mềm, không theo dõi nền (BR-120).
/// Cùng nguồn với Báo cáo theo ngày: phiếu đơn từ <see cref="SalesQuery.ValidVisits"/>, nhập từ phiếu nhận chưa hủy, theo ngày nghiệp vụ.
/// </summary>
public class DayActivityService(AppDbContext db, ScopeService scope, IClock clock)
{
    public async Task<DayView> GetAsync(UserScope s, DateOnly day, int? branchId)
    {
        var now = clock.UtcNow;
        var today = clock.BusinessDate(now);
        if (day > today) day = today;
        if (branchId is { } b && !scope.CanSeeBranch(s, b)) branchId = null; // phân hiệu ngoài phạm vi: bỏ qua, về cả phạm vi
        var canTravel = !s.IsRep && s.Can(Perm.TravelView);
        var repIds = scope.Users(s).Where(u => branchId == null || u.BranchId == branchId).Select(u => u.Id);
        IQueryable<Visit> Visits() => scope.ByRep(s, SalesQuery.ValidVisits(db.Visits)).Where(v => repIds.Contains(v.RepId));

        var visits = await Visits().AsNoTracking().Where(v => v.BusinessDate == day).Select(v => new
        {
            v.RepId, v.VisitedAtUtc, v.OutletId, Outlet = v.Outlet.Name, v.Result, v.TotalAmount, v.DistanceMeters, Reason = v.NoSaleReason != null ? v.NoSaleReason.Name : null,
            Lines = v.Lines.OrderBy(l => l.Product.SortOrder).Select(l => new { l.Product.Name, l.Quantity }).ToList(),
        }).ToListAsync();
        var receipts = await scope.ByRep(s, db.StockReceipts).AsNoTracking().Where(r => !r.IsDeleted && r.BusinessDate == day && repIds.Contains(r.RepId)).Select(r => new
        {
            r.RepId, r.ReceivedAtUtc, Distributor = r.Distributor.Name, Lines = r.Lines.OrderBy(l => l.Product.SortOrder).Select(l => new { l.Product.Name, l.Quantity }).ToList(),
        }).ToListAsync();
        var (fromUtc, toUtc) = (clock.StartOfDayUtc(day), clock.StartOfDayUtc(day.AddDays(1)));
        var added = await scope.Outlets(s).AsNoTracking().Where(o => o.CreatedById != null && repIds.Contains(o.CreatedById.Value) && o.CreatedAtUtc >= fromUtc && o.CreatedAtUtc < toUtc)
            .Select(o => new { RepId = o.CreatedById!.Value, o.CreatedAtUtc, o.Name, Commune = o.Commune.Name }).ToListAsync();

        // Ngày làm việc trước, chỉ tính các phiếu lập trước đúng giờ này khi đang xem hôm nay
        var prevDay = day.AddDays(-1);
        while (!WorkCalendar.IsWorkingDay(prevDay)) prevDay = prevDay.AddDays(-1);
        var prevCut = day == today ? now.AddDays(prevDay.DayNumber - day.DayNumber) : DateTime.MaxValue;
        var prev = Visits().Where(v => v.BusinessDate == prevDay);
        var prevQty = await prev.AnyAsync() ? await prev.Where(v => v.VisitedAtUtc <= prevCut).SelectMany(v => v.Lines).SumAsync(l => (int?)l.Quantity) ?? 0 : (int?)null;

        var events = visits.Select(v => new DayEvent(v.Result == VisitResult.Sold ? DayEventKind.Sale : DayEventKind.NoSale, v.RepId, clock.ToLocal(v.VisitedAtUtc), v.Outlet,
                v.Lines.Sum(l => l.Quantity), v.TotalAmount, v.Lines.Count > 0 ? string.Join(", ", v.Lines.Select(l => $"{l.Name} {l.Quantity:N0}")) : v.Reason ?? "", canTravel ? v.DistanceMeters : null))
            .Concat(receipts.Select(r => new DayEvent(DayEventKind.Receipt, r.RepId, clock.ToLocal(r.ReceivedAtUtc), r.Distributor, r.Lines.Sum(l => l.Quantity), 0,
                string.Join(", ", r.Lines.Select(l => $"{l.Name} {l.Quantity:N0}")))))
            .Concat(added.Select(o => new DayEvent(DayEventKind.NewOutlet, o.RepId, clock.ToLocal(o.CreatedAtUtc), o.Name, 0, 0, o.Commune)))
            .OrderBy(e => e.AtLocal).ToLookup(e => e.RepId);

        // Người còn làm trong phạm vi, cộng người đã nghỉ nhưng có việc trong ngày
        var ids = (await scope.Reps(s).Where(u => branchId == null || u.BranchId == branchId).Select(u => u.Id).ToListAsync()).Concat(events.Select(g => g.Key)).Distinct().ToList();
        var areas = (await db.SalesAreaAssignments.AsNoTracking().Where(SalesAreaService.ActiveOn(day)).Where(a => ids.Contains(a.RepId)).Select(a => new { a.RepId, a.SalesArea.Name }).ToListAsync())
            .GroupBy(a => a.RepId).ToDictionary(g => g.Key, g => string.Join(", ", g.Select(x => x.Name).Distinct()));
        var planned = (await scope.ByRep(s, db.WeeklyPlans).AsNoTracking().Where(p => ids.Contains(p.RepId)).SelectMany(p => p.Days.Where(d => d.Date == day), (p, d) => new { p.RepId, d.DayType }).ToListAsync())
            .ToLookup(p => p.RepId, p => p.DayType);
        var reps = (await db.Users.AsNoTracking().Where(u => ids.Contains(u.Id)).Select(u => new { u.Id, u.FullName, Branch = u.Branch != null ? u.Branch.Name : "Chưa có phân hiệu" }).ToListAsync())
            .Select(u => new DayRepRow(u.Id, u.FullName, u.Branch, areas.GetValueOrDefault(u.Id), [.. events[u.Id]],
                planned[u.Id].Contains(PlanDayType.Off) ? "Nghỉ" : planned[u.Id].Contains(PlanDayType.Restock) ? "Đi nhận hàng" : "Chưa có hoạt động"))
            .OrderByDescending(r => r.Sold).ThenByDescending(r => r.Events.Count).ThenBy(r => r.Name).ToList();
        var branches = (await scope.Branches(s).OrderBy(x => x.Name).Select(x => new { x.Id, x.Name }).ToListAsync()).Select(x => (x.Id, x.Name)).ToList();
        return new(day, today, clock.ToLocal(now), branchId, reps, visits.Where(v => v.Result == VisitResult.Sold).Select(v => v.OutletId).Distinct().Count(), prevQty, canTravel, branches);
    }

    /// <summary>Bảng xuất Excel: mỗi dòng là một việc trong ngày. Không có cột khoảng cách vì Tổng hợp cũng xuất được (BR-126).</summary>
    public static ReportTable ExcelTable(DayView v) => new(
        [
            new("Giờ", ColumnKind.Text), new("Phân hiệu", ColumnKind.Text), new("Chuyên viên", ColumnKind.Text), new("Khu vực", ColumnKind.Text), new("Việc", ColumnKind.Text), new("Nơi", ColumnKind.Text),
            new("Nội dung", ColumnKind.Text), new("Bán (bao)", ColumnKind.Integer, true), new("Nhập (bao)", ColumnKind.Integer, true), new("Doanh thu (đồng)", ColumnKind.Money, true),
        ],
        [.. v.Reps.SelectMany(r => r.Events.Select(e => new object?[]
        {
            e.AtLocal.ToString("HH:mm"), r.Branch, r.Name, r.Area ?? "", DayEvent.Title(e.Kind), e.Place, e.Detail,
            e.Kind == DayEventKind.Sale ? e.Qty : 0, e.Kind == DayEventKind.Receipt ? e.Qty : 0, e.Amount,
        }))]);
}
