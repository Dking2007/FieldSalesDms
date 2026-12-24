using FieldSalesDms.Web.Data;
using FieldSalesDms.Web.Domain;
using Microsoft.EntityFrameworkCore;

namespace FieldSalesDms.Web.Services;

public enum StopKind { AppOpen, Visit, Receipt, DayClose }

public enum PlaceKind { Commune, Outlet }

/// <summary>
/// Một điểm trên hành trình ngày (BR-121). Phiếu nhập bù có trong dòng thời gian nhưng không có tọa độ, không tính quãng đường (Backfilled).
/// DwellMinutes: thời gian tại điểm bán ước tính = lưu phiếu − mở phiếu (BR-122). FromPrevMeters: đường chim bay từ điểm có tọa độ trước đó.
/// </summary>
public sealed record JourneyStop(int Seq, DateTime AtUtc, StopKind Kind, double? Lat, double? Lng, int? OutletId, string? OutletName, VisitResult? Result,
    int Quantity, decimal Amount, int? DwellMinutes, double? FromPrevMeters, VisitFlags Flags, string? PhotoUrl, bool Backfilled, int? RefId = null);

/// <summary>Khoảng trống không có hoạt động giữa hai điểm liền nhau, dài hơn 2 giờ (BR-121).</summary>
public sealed record JourneyGap(DateTime FromUtc, DateTime ToUtc, int Minutes);

/// <summary>
/// Hành trình một ngày (BR-121): các điểm theo giờ, giờ đầu, giờ cuối, số điểm bán đã đến, quãng đường ước tính (đường chim bay),
/// khoảng trống > 2 giờ, xã theo kế hoạch và thực tế. Thứ tự các điểm đã đến, không phải đường đi thật.
/// </summary>
public sealed record DayJourney(Guid RepId, DateOnly Date, IReadOnlyList<JourneyStop> Stops, DateTime? FirstAtUtc, DateTime? LastAtUtc, int PlacesCount, double EstimatedMeters,
    IReadOnlyList<JourneyGap> Gaps, IReadOnlyList<string> PlannedCommunes, IReadOnlyList<string> ActualCommunes)
{
    public int Visits => Stops.Count(s => s.Kind == StopKind.Visit);
    public int SoldVisits => Stops.Count(s => s.Kind == StopKind.Visit && s.Result == VisitResult.Sold);
    public int SoldQuantity => Stops.Where(s => s.Kind == StopKind.Visit).Sum(s => s.Quantity);
    public int ReceivedQuantity => Stops.Where(s => s.Kind == StopKind.Receipt).Sum(s => s.Quantity);
    public decimal Revenue => Stops.Where(s => s.Kind == StopKind.Visit).Sum(s => s.Amount);

    /// <summary>% phiếu đơn ở xã có trong kế hoạch ngày (null khi không có kế hoạch xã hoặc không có phiếu).</summary>
    public decimal? OnPlanPct { get; init; }
}

/// <summary>Một ô của lịch tháng (BR-125). Intensity 0..4 = ceil(4 × số phiếu / số phiếu ngày nhiều nhất).</summary>
public sealed record CalendarDay(DateOnly Date, int VisitCount, int Intensity, bool IsOff, bool IsRestock, bool IsNotClosed, bool HasFlags, int SoldQuantity = 0, bool HasReceipt = false, int SoldVisits = 0, decimal Revenue = 0);

/// <summary>Một xã hoặc một điểm bán chuyên viên có mặt trong kỳ (BR-124).</summary>
public sealed record PlaceRow(PlaceKind Kind, int Id, string Name, int Visits, int Sold, decimal Revenue, DateTime LastAtUtc);

/// <summary>Một lần có mặt tại xã/điểm bán: giờ, kết quả, doanh thu, ảnh (BR-124).</summary>
public sealed record Presence(int VisitId, DateTime AtUtc, int OutletId, string OutletName, VisitResult Result, int Quantity, decimal Amount, string? PhotoUrl, VisitFlags Flags, bool Backfilled);

/// <summary>
/// Hành trình, lịch tháng, địa điểm của chuyên viên (BR-121..126). Mọi hàm trả null khi người xem không có quyền travel.view hoặc chuyên viên ngoài phạm vi
/// (KpiAccess.CanViewTravelAsync), nên trang và handler JSON không lộ dữ liệu vị trí. Chỉ dùng các lần chuyên viên dùng app (BR-120), không theo dõi nền.
/// </summary>
public class TravelService(AppDbContext db, KpiAccess access, IClock clock)
{
    public const int GapMinutes = 120;

    public async Task<DayJourney?> GetDayAsync(UserScope s, Guid repId, DateOnly date)
    {
        if (!await access.CanViewTravelAsync(s, repId)) return null;
        return await BuildDayAsync(repId, date);
    }

    /// <summary>Dựng hành trình không kiểm quyền (dùng sau khi đã kiểm, hoặc cho Điều hành cấp chuyên viên qua GetDayAsync).</summary>
    private async Task<DayJourney> BuildDayAsync(Guid repId, DateOnly date)
    {
        var (from, to) = (clock.StartOfDayUtc(date), clock.StartOfDayUtc(date.AddDays(1)));
        var pings = await db.LocationPings.AsNoTracking().Where(p => p.RepId == repId && p.AtUtc >= from && p.AtUtc < to).OrderBy(p => p.AtUtc).ToListAsync();
        var visits = await SalesQuery.ValidVisits(db.Visits).AsNoTracking().Where(v => v.RepId == repId && v.BusinessDate == date)
            .Select(v => new
            {
                v.Id, v.VisitedAtUtc, v.StartedAtUtc, v.OutletId, Outlet = v.Outlet.Name, Commune = v.Outlet.Commune.Name, v.Outlet.CommuneId, v.Result, v.EntryMode,
                v.Latitude, v.Longitude, v.Flags, v.PhotoId, Qty = v.Lines.Sum(l => (int?)l.Quantity) ?? 0, Amount = v.Lines.Sum(l => (decimal?)l.Amount) ?? 0,
            }).ToListAsync();
        var receipts = await db.StockReceipts.AsNoTracking().Where(r => r.RepId == repId && r.BusinessDate == date && !r.IsDeleted)
            .Select(r => new { r.Id, r.ReceivedAtUtc, Qty = r.Lines.Sum(l => (int?)l.Quantity) ?? 0 }).ToListAsync();
        var close = await db.DayCloses.AsNoTracking().Where(c => c.RepId == repId && c.BusinessDate == date).Select(c => new { c.Id, c.ClosedAtUtc }).FirstOrDefaultAsync();

        var raw = new List<JourneyStop>();
        var visitPing = pings.Where(p => p.Source == LocationSource.Visit && p.RefId != null).GroupBy(p => p.RefId!.Value).ToDictionary(g => g.Key, g => g.First());
        foreach (var v in visits)
        {
            var backfilled = v.EntryMode == EntryMode.Backfilled;
            double? lat = backfilled ? null : v.Latitude ?? visitPing.GetValueOrDefault(v.Id)?.Latitude;
            double? lng = backfilled ? null : v.Longitude ?? visitPing.GetValueOrDefault(v.Id)?.Longitude;
            int? dwell = backfilled ? null : Math.Max(0, (int)Math.Round((v.VisitedAtUtc - v.StartedAtUtc).TotalMinutes));
            raw.Add(new JourneyStop(0, v.VisitedAtUtc, StopKind.Visit, lat, lng, v.OutletId, v.Outlet, v.Result, v.Qty, v.Amount, dwell, null, v.Flags,
                v.PhotoId is { } ph ? $"/photos/{ph}/thumb" : null, backfilled, v.Id));
        }
        var receiptPing = pings.Where(p => p.Source == LocationSource.Receipt && p.RefId != null).GroupBy(p => p.RefId!.Value).ToDictionary(g => g.Key, g => g.First());
        foreach (var r in receipts)
        {
            var p = receiptPing.GetValueOrDefault(r.Id);
            raw.Add(new JourneyStop(0, r.ReceivedAtUtc, StopKind.Receipt, p?.Latitude, p?.Longitude, null, null, null, r.Qty, 0, null, null, VisitFlags.None, null, false, r.Id));
        }
        if (close is not null)
        {
            var p = pings.FirstOrDefault(x => x.Source == LocationSource.DayClose);
            raw.Add(new JourneyStop(0, close.ClosedAtUtc, StopKind.DayClose, p?.Latitude, p?.Longitude, null, null, null, 0, 0, null, null, VisitFlags.None, null, false, close.Id));
        }
        // Điểm vị trí sinh ra từ phiếu đơn, phiếu nhận, chốt ngày đã gộp vào điểm đó; còn lại là các lần mở app (hoặc điểm của chứng từ không còn tính).
        var receiptIds = receipts.Select(r => r.Id).ToHashSet();
        foreach (var p in pings)
        {
            var merged = p.Source switch
            {
                LocationSource.Visit => true, // phiếu còn tính đã có điểm riêng; phiếu đã hủy thì không hiện
                LocationSource.Receipt => p.RefId is { } id && receiptIds.Contains(id),
                LocationSource.DayClose => close is not null,
                _ => false,
            };
            if (merged) continue;
            var kind = p.Source == LocationSource.Receipt ? StopKind.Receipt : StopKind.AppOpen;
            raw.Add(new JourneyStop(0, p.AtUtc, kind, p.Latitude, p.Longitude, null, null, null, 0, 0, null, null, VisitFlags.None, null, false, p.RefId));
        }

        var stops = new List<JourneyStop>();
        (double Lat, double Lng)? prev = null;
        double meters = 0;
        foreach (var (st, i) in raw.OrderBy(x => x.AtUtc).ThenBy(x => x.Kind).Select((x, i) => (x, i)))
        {
            double? d = null;
            if (st.Lat is { } la && st.Lng is { } lo)
            {
                if (prev is { } pv) { d = Math.Round(Geo.DistanceMeters(pv.Lat, pv.Lng, la, lo), 1); meters += d.Value; }
                prev = (la, lo);
            }
            stops.Add(st with { Seq = i + 1, FromPrevMeters = d });
        }
        var gaps = stops.Zip(stops.Skip(1)).Select(x => new JourneyGap(x.First.AtUtc, x.Second.AtUtc, (int)Math.Round((x.Second.AtUtc - x.First.AtUtc).TotalMinutes)))
            .Where(g => g.Minutes > GapMinutes).ToList();

        var planned = await db.PlanDayCommunes.AsNoTracking().Where(c => c.PlanDay.Date == date && c.PlanDay.WeeklyPlan.RepId == repId)
            .Select(c => new { c.CommuneId, c.Commune.Name }).ToListAsync();
        var plannedIds = planned.Select(p => p.CommuneId).ToHashSet();
        decimal? onPlan = plannedIds.Count > 0 && visits.Count > 0 ? Math.Round(100m * visits.Count(v => plannedIds.Contains(v.CommuneId)) / visits.Count, 1) : null;

        DateTime? first = stops.Count > 0 ? stops[0].AtUtc : null, last = stops.Count > 0 ? stops[^1].AtUtc : null;
        if (stops.Count == 0 && await db.TravelDaySummaries.AsNoTracking().FirstOrDefaultAsync(t => t.RepId == repId && t.BusinessDate == date) is { } sum)
            (first, last, meters) = (sum.FirstAtUtc, sum.LastAtUtc, sum.EstimatedMeters); // điểm vị trí quá hạn lưu đã dồn thành số tổng hợp (BR-126)

        return new DayJourney(repId, date, stops, first, last, visits.Select(v => v.OutletId).Distinct().Count(), Math.Round(meters, 1), gaps,
            planned.Select(p => p.Name).Distinct().Order().ToList(), visits.Select(v => v.Commune).Distinct().Order().ToList()) { OnPlanPct = onPlan };
    }

    /// <summary>Lịch tháng (BR-125): số phiếu từng ngày, ngày Nghỉ, ngày Nhận hàng, ngày làm việc đã qua chưa chốt, ngày có phiếu gắn cờ.</summary>
    public async Task<IReadOnlyList<CalendarDay>?> GetMonthCalendarAsync(UserScope s, Guid repId, int year, int month)
    {
        if (!await access.CanViewTravelAsync(s, repId)) return null;
        var (start, end) = BaselineService.MonthRange(year, month);
        var today = clock.BusinessDate(clock.UtcNow);
        var rep = await db.Users.AsNoTracking().Where(u => u.Id == repId).Select(u => new { u.StartDate, u.EndDate }).SingleAsync();
        var visits = await SalesQuery.ValidVisits(db.Visits).AsNoTracking().Where(v => v.RepId == repId && v.BusinessDate >= start && v.BusinessDate <= end)
            .GroupBy(v => v.BusinessDate)
            .Select(g => new { Date = g.Key, Count = g.Count(), Flags = g.Count(v => v.Flags != VisitFlags.None), Sold = g.Count(v => v.Result == VisitResult.Sold),
                Qty = g.SelectMany(v => v.Lines).Sum(l => (int?)l.Quantity) ?? 0, Amount = g.SelectMany(v => v.Lines).Sum(l => (decimal?)l.Amount) ?? 0 })
            .ToDictionaryAsync(x => x.Date);
        var plan = await db.PlanDays.AsNoTracking().Where(d => d.WeeklyPlan.RepId == repId && d.Date >= start && d.Date <= end)
            .Select(d => new { d.Date, d.DayType }).ToListAsync();
        var off = plan.Where(d => d.DayType == PlanDayType.Off).Select(d => d.Date).ToHashSet();
        var restock = plan.Where(d => d.DayType == PlanDayType.Restock).Select(d => d.Date).ToHashSet();
        var closed = (await db.DayCloses.AsNoTracking().Where(c => c.RepId == repId && c.BusinessDate >= start && c.BusinessDate <= end).Select(c => c.BusinessDate).ToListAsync()).ToHashSet();
        var received = (await db.StockReceipts.AsNoTracking().Where(r => r.RepId == repId && !r.IsDeleted && r.BusinessDate >= start && r.BusinessDate <= end)
            .Select(r => r.BusinessDate).Distinct().ToListAsync()).ToHashSet();
        var max = visits.Count > 0 ? visits.Values.Max(v => v.Count) : 0;

        var days = new List<CalendarDay>();
        for (var d = start; d <= end; d = d.AddDays(1))
        {
            var v = visits.GetValueOrDefault(d);
            var count = v?.Count ?? 0;
            var employed = (rep.StartDate is null || d >= rep.StartDate) && (rep.EndDate is null || d <= rep.EndDate);
            var notClosed = d < today && employed && !closed.Contains(d) && !off.Contains(d) && (count > 0 || WorkCalendar.IsWorkingDay(d));
            days.Add(new CalendarDay(d, count, max == 0 ? 0 : (int)Math.Ceiling(4m * count / max), off.Contains(d), restock.Contains(d) || received.Contains(d), notClosed,
                (v?.Flags ?? 0) > 0, v?.Qty ?? 0, received.Contains(d), v?.Sold ?? 0, v?.Amount ?? 0));
        }
        return days;
    }

    /// <summary>Xã và điểm bán chuyên viên có mặt trong kỳ (BR-124): số lần đến, số lần bán, doanh thu, lần cuối.</summary>
    public async Task<IReadOnlyList<PlaceRow>?> GetPlacesAsync(UserScope s, Guid repId, DateOnly from, DateOnly to)
    {
        if (!await access.CanViewTravelAsync(s, repId)) return null;
        var rows = await SalesQuery.ValidVisits(db.Visits).AsNoTracking().Where(v => v.RepId == repId && v.BusinessDate >= from && v.BusinessDate <= to)
            .Select(v => new { v.OutletId, Outlet = v.Outlet.Name, v.Outlet.CommuneId, Commune = v.Outlet.Commune.Name, Sold = v.Result == VisitResult.Sold, Amount = v.Lines.Sum(l => (decimal?)l.Amount) ?? 0, v.VisitedAtUtc })
            .ToListAsync();
        var communes = rows.GroupBy(r => (r.CommuneId, r.Commune)).Select(g => new PlaceRow(PlaceKind.Commune, g.Key.CommuneId, g.Key.Commune, g.Count(), g.Count(x => x.Sold), g.Sum(x => x.Amount), g.Max(x => x.VisitedAtUtc)));
        var outlets = rows.GroupBy(r => (r.OutletId, r.Outlet)).Select(g => new PlaceRow(PlaceKind.Outlet, g.Key.OutletId, g.Key.Outlet, g.Count(), g.Count(x => x.Sold), g.Sum(x => x.Amount), g.Max(x => x.VisitedAtUtc)));
        return communes.OrderByDescending(p => p.Visits).ThenBy(p => p.Name).Concat(outlets.OrderByDescending(p => p.Visits).ThenBy(p => p.Name)).ToList();
    }

    /// <summary>Mọi lần chuyên viên có mặt ở một xã hoặc một điểm bán trong kỳ, theo giờ (BR-124).</summary>
    public async Task<IReadOnlyList<Presence>?> GetPresencesAsync(UserScope s, Guid repId, PlaceKind kind, int id, DateOnly from, DateOnly to)
    {
        if (!await access.CanViewTravelAsync(s, repId)) return null;
        var q = SalesQuery.ValidVisits(db.Visits).AsNoTracking().Where(v => v.RepId == repId && v.BusinessDate >= from && v.BusinessDate <= to);
        q = kind == PlaceKind.Outlet ? q.Where(v => v.OutletId == id) : q.Where(v => v.Outlet.CommuneId == id);
        var rows = await q.OrderBy(v => v.VisitedAtUtc).ThenBy(v => v.Id)
            .Select(v => new { v.Id, v.VisitedAtUtc, v.OutletId, v.Outlet.Name, v.Result, Qty = v.Lines.Sum(l => (int?)l.Quantity) ?? 0, Amount = v.Lines.Sum(l => (decimal?)l.Amount) ?? 0, v.PhotoId, v.Flags, v.EntryMode })
            .ToListAsync();
        return rows.Select(v => new Presence(v.Id, v.VisitedAtUtc, v.OutletId, v.Name, v.Result, v.Qty, v.Amount, v.PhotoId is { } p ? $"/photos/{p}/thumb" : null, v.Flags,
            v.EntryMode == EntryMode.Backfilled)).ToList();
    }
}
