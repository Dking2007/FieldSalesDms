using FieldSalesDms.Web.Data;
using FieldSalesDms.Web.Domain;
using Microsoft.EntityFrameworkCore;

namespace FieldSalesDms.Web.Services;

/// <summary>Độ cũ của vị trí lần cuối (BR-142): dưới 30 phút xanh, 30–120 phút vàng, trên 120 phút xám "Im lặng".</summary>
public enum Freshness { Fresh, Stale, Silent }

/// <summary>Trạng thái trong ngày của chuyên viên trên màn trực tiếp: Chưa bắt đầu, Đang hoạt động, Im lặng, Đã chốt.</summary>
public enum RepLiveState { NotStarted, Active, Silent, Closed }

/// <summary>Loại sự kiện trực tiếp (BR-143).</summary>
public enum LiveEventKind { VisitSold, VisitNotSold, Receipt, NewOutlet, DayClose, AnnouncementAck }

/// <summary>Vị trí lần cuối chuyên viên dùng phần mềm trong ngày (điểm vị trí hoặc phiếu đơn có tọa độ), không phải theo dõi liên tục (BR-120, 142).</summary>
public sealed record RepPosition(Guid RepId, string Name, int? BranchId, double? Lat, double? Lng, DateTime? LastAtUtc, Freshness Freshness, RepLiveState State,
    int Visits = 0, int SoldQuantity = 0);

/// <summary>
/// Một sự kiện trên bảng tin. CreatedAtUtc là giờ máy chủ nhận (con trỏ), AtUtc là giờ việc xảy ra trên máy chuyên viên.
/// Lat/Lng là chỗ hiện thẻ thông báo: tọa độ điểm bán nếu có, không thì tọa độ lúc lập phiếu.
/// </summary>
public sealed record LiveEvent(string Key, LiveEventKind Kind, DateTime CreatedAtUtc, DateTime AtUtc, Guid RepId, string RepName, int? OutletId, string? OutletName,
    double? Lat, double? Lng, string? PhotoUrl, int Quantity, double? DistanceMeters, bool OnSite, string? Place = null);

/// <summary>Chấm phân hiệu trên trình chiếu: trọng tâm các điểm bán có tọa độ của chuyên viên phân hiệu đó.</summary>
public sealed record BranchMarker(int BranchId, string Name, double Lat, double Lng, int Outlets);

public sealed record LiveBatch(IReadOnlyList<LiveEvent> Events, long NextTicks);

/// <summary>Mọi thứ màn trực tiếp cần cho một lần vẽ hoặc một lần hỏi lại máy chủ.</summary>
public sealed record LiveSnapshot(DateOnly Day, LiveScope Scope, IReadOnlyList<RepPosition> Positions, LiveTotals Totals, LiveBatch Batch, int RefreshSeconds);

/// <summary>Chữ tiếng Việt cho sự kiện và trạng thái (không hiện tên enum).</summary>
public static class LiveLabels
{
    public static string Text(LiveEvent e) => e.Kind switch
    {
        LiveEventKind.VisitSold => $"Bán {e.Quantity:N0} bao",
        LiveEventKind.VisitNotSold => "Không bán",
        LiveEventKind.Receipt => $"Nhận {e.Quantity:N0} bao" + (e.Place is { } p ? " tại " + p : ""),
        LiveEventKind.NewOutlet => "Điểm bán mới",
        LiveEventKind.DayClose => "Chốt ngày",
        _ => "Đã xác nhận thông báo" + (e.Place is { } t ? ": " + t : ""),
    };

    /// <summary>Tên ngắn dùng cho màu trong trình duyệt.</summary>
    public static string Css(LiveEventKind k) => k switch
    {
        LiveEventKind.VisitSold => "sold", LiveEventKind.VisitNotSold => "nosale", LiveEventKind.Receipt => "recv",
        LiveEventKind.NewOutlet => "new", LiveEventKind.DayClose => "close", _ => "ack",
    };

    public static string State(RepLiveState s) => s switch
    {
        RepLiveState.Active => "Đang hoạt động", RepLiveState.Silent => "Im lặng", RepLiveState.Closed => "Đã chốt", _ => "Chưa bắt đầu",
    };

    public static string Css(Freshness f) => f switch { Freshness.Fresh => "fresh", Freshness.Stale => "stale", _ => "silent" };

    /// <summary>"vừa xong", "12 phút trước", "2 giờ 5 phút trước".</summary>
    public static string Ago(TimeSpan age) => age.TotalMinutes < 1 ? "vừa xong"
        : age.TotalMinutes < 60 ? $"{(int)age.TotalMinutes} phút trước"
        : $"{(int)age.TotalHours} giờ {age.Minutes} phút trước";
}

/// <summary>Dải số hôm nay (màn trực tiếp, trình chiếu): bán, phiếu đơn, điểm rải, nhập từ nhà phân phối, doanh thu, đang hoạt động.</summary>
public sealed record LiveTotals(int Sold, int Visits, int SoldVisits, int SpreadOutlets, int Received, int ReceiptCount, decimal Revenue, int Active, int Reps);

/// <summary>Nhập từ nhà phân phối hôm nay (bảng Chuỗi hàng của trình chiếu).</summary>
public sealed record DistributorToday(int DistributorId, string Name, int Quantity, int Receipts, double? Lat, double? Lng);

/// <summary>
/// Bản đồ trực tiếp (A26) và trình chiếu TV (BR-142..144, 198). Không có bảng sự kiện riêng: đọc thẳng phiếu đơn, phiếu nhận, điểm bán mới, chốt ngày,
/// xác nhận thông báo theo con trỏ giờ máy chủ nhận. Mọi truy vấn lọc theo phạm vi người xem (ScopeService); không có quyền map.live thì trả rỗng.
/// </summary>
public class LiveFeedService(AppDbContext db, ScopeService scope, KpiAccess access, IClock clock, SettingService settings, ReportService reports)
{
    /// <summary>Lấy chồng lấn 20 giây trước con trỏ để không sót phiếu commit trễ; trình duyệt bỏ trùng theo Key.</summary>
    public static readonly TimeSpan Overlap = TimeSpan.FromSeconds(20);

    public static Freshness FreshnessOf(TimeSpan age) => age < TimeSpan.FromMinutes(30) ? Freshness.Fresh : age <= TimeSpan.FromMinutes(120) ? Freshness.Stale : Freshness.Silent;

    public async Task<int> RefreshSecondsAsync() => Math.Clamp(await settings.GetIntAsync("LiveRefreshSeconds", 15), 5, 600);

    /// <summary>Một lần vẽ màn trực tiếp: vị trí, dải số, sự kiện sau con trỏ. Phân hiệu ngoài phạm vi thì bỏ qua (về toàn bộ phạm vi).</summary>
    public async Task<LiveSnapshot> SnapshotAsync(UserScope s, LiveScope f, long afterTicks)
    {
        if (f.BranchId is { } b && !scope.CanSeeBranch(s, b)) f = f with { BranchId = null };
        var day = clock.BusinessDate(clock.UtcNow);
        var positions = await GetPositionsAsync(s, day, f);
        var totals = await TotalsAsync(s, day, f, positions);
        var batch = await GetEventsAsync(s, afterTicks, f);
        return new(day, f, positions, totals, batch, await RefreshSecondsAsync());
    }

    /// <summary>Chuyên viên còn làm việc trong phạm vi người xem, lọc thêm theo cấp đang xem.</summary>
    private IQueryable<AppUser> RepsIn(UserScope s, LiveScope f)
    {
        var q = scope.Reps(s);
        if (f.BranchId is { } b) q = q.Where(u => u.BranchId == b);
        if (f.RepId is { } r) q = q.Where(u => u.Id == r);
        if (f.AreaId is { } a) q = q.Where(u => db.SalesAreaAssignments.Any(x => x.SalesAreaId == a && x.RepId == u.Id && x.ToDate == null));
        return q;
    }

    public async Task<IReadOnlyList<RepPosition>> GetPositionsAsync(UserScope s, DateOnly day, LiveScope f)
    {
        if (!access.CanViewLiveMap(s)) return [];
        var reps = await RepsIn(s, f).AsNoTracking().OrderBy(u => u.FullName).Select(u => new { u.Id, u.FullName, u.BranchId }).ToListAsync();
        if (reps.Count == 0) return [];
        var ids = reps.Select(r => r.Id).ToList();
        var (from, to) = (clock.StartOfDayUtc(day), clock.StartOfDayUtc(day.AddDays(1)));

        var pings = await db.LocationPings.AsNoTracking().Where(p => ids.Contains(p.RepId) && p.AtUtc >= from && p.AtUtc < to)
            .GroupBy(p => p.RepId).Select(g => g.OrderByDescending(p => p.AtUtc).Select(p => new { p.RepId, p.AtUtc, p.Latitude, p.Longitude }).First()).ToListAsync();
        var visits = await SalesQuery.ValidVisits(db.Visits).AsNoTracking().Where(v => ids.Contains(v.RepId) && v.BusinessDate == day)
            .Select(v => new { v.RepId, v.VisitedAtUtc, v.Latitude, v.Longitude, Qty = v.Lines.Sum(l => (int?)l.Quantity) ?? 0 }).ToListAsync();
        var closed = await db.DayCloses.AsNoTracking().Where(c => ids.Contains(c.RepId) && c.BusinessDate == day).Select(c => c.RepId).ToListAsync();
        var now = clock.UtcNow;

        return reps.Select(r =>
        {
            var p = pings.FirstOrDefault(x => x.RepId == r.Id);
            var mine = visits.Where(v => v.RepId == r.Id).ToList();
            var v = mine.Where(x => x.Latitude != null && x.Longitude != null).MaxBy(x => x.VisitedAtUtc);
            (DateTime? at, double? lat, double? lng) last = (p, v) switch
            {
                (null, null) => (null, null, null),
                (not null, null) => (p.AtUtc, p.Latitude, p.Longitude),
                (null, not null) => (v.VisitedAtUtc, v.Latitude, v.Longitude),
                _ => v!.VisitedAtUtc > p!.AtUtc ? (v.VisitedAtUtc, v.Latitude, v.Longitude) : (p.AtUtc, p.Latitude, p.Longitude),
            };
            // Phiếu nhập bù không có tọa độ vẫn là đã bắt đầu ngày
            var lastAny = new[] { last.at, mine.Count > 0 ? mine.Max(x => x.VisitedAtUtc) : (DateTime?)null }.Max();
            var fresh = lastAny is { } t ? FreshnessOf(now - t) : Freshness.Silent;
            var state = closed.Contains(r.Id) ? RepLiveState.Closed : lastAny is null ? RepLiveState.NotStarted : fresh == Freshness.Silent ? RepLiveState.Silent : RepLiveState.Active;
            return new RepPosition(r.Id, r.FullName, r.BranchId, last.lat, last.lng, lastAny, fresh, state, mine.Count, mine.Sum(x => x.Qty));
        }).ToList();
    }

    /// <summary>
    /// Sự kiện mới hơn con trỏ (ticks của giờ máy chủ nhận). afterTicks ≤ 0: lần mở đầu, lấy max sự kiện gần nhất từ đầu ngày hôm nay.
    /// Ngược lại lấy theo thứ tự nhận từ (con trỏ − 20 giây), tối đa max; NextTicks = giờ nhận lớn nhất đã trả (không lùi).
    /// </summary>
    public async Task<LiveBatch> GetEventsAsync(UserScope s, long afterTicks, LiveScope f, LiveEventKind[]? kinds = null, int max = 50)
    {
        if (!access.CanViewLiveMap(s)) return new([], afterTicks);
        var initial = afterTicks <= 0;
        // Chỉ chứng từ của ngày nghiệp vụ hôm nay, khớp dải số; phiếu hôm qua gửi bù sáng nay không vào bảng tin hôm nay
        var today = clock.BusinessDate(clock.UtcNow);
        var since = initial ? clock.StartOfDayUtc(today) : new DateTime(afterTicks, DateTimeKind.Utc) - Overlap;
        bool want(LiveEventKind k) => kinds is null || kinds.Contains(k);
        var reps = RepsIn(s, f).Select(u => u.Id);
        var names = RepsIn(s, f).Select(u => new { u.Id, u.FullName });
        var radius = await settings.GetIntAsync("CheckInRadiusMeters", 200);
        var all = new List<LiveEvent>();

        if (want(LiveEventKind.VisitSold) || want(LiveEventKind.VisitNotSold))
        {
            var q = SalesQuery.ValidVisits(db.Visits).AsNoTracking().Where(v => v.ReceivedAtUtc > since && v.BusinessDate == today && reps.Contains(v.RepId));
            if (!want(LiveEventKind.VisitSold)) q = q.Where(v => v.Result == VisitResult.NotSold);
            if (!want(LiveEventKind.VisitNotSold)) q = q.Where(v => v.Result == VisitResult.Sold);
            q = initial ? q.OrderByDescending(v => v.ReceivedAtUtc) : q.OrderBy(v => v.ReceivedAtUtc);
            var rows = await q.Take(max).Select(v => new
            {
                v.Id, v.ReceivedAtUtc, v.VisitedAtUtc, v.RepId, Rep = v.Rep.FullName, v.OutletId, Outlet = v.Outlet.Name, OLat = v.Outlet.Latitude, OLng = v.Outlet.Longitude,
                v.Latitude, v.Longitude, v.PhotoId, v.Result, v.EntryMode, v.DistanceMeters, Qty = v.Lines.Sum(l => (int?)l.Quantity) ?? 0,
            }).ToListAsync();
            all.AddRange(rows.Select(v => new LiveEvent("visit-" + v.Id, v.Result == VisitResult.Sold ? LiveEventKind.VisitSold : LiveEventKind.VisitNotSold,
                v.ReceivedAtUtc, v.VisitedAtUtc, v.RepId, v.Rep, v.OutletId, v.Outlet, v.OLat ?? v.Latitude, v.OLng ?? v.Longitude,
                v.PhotoId is { } ph ? $"/photos/{ph}/thumb" : null, v.Qty, v.DistanceMeters,
                v.EntryMode == EntryMode.OnSite && v.DistanceMeters is { } d && d <= radius)));
        }
        if (want(LiveEventKind.Receipt))
        {
            var q = db.StockReceipts.AsNoTracking().Where(r => !r.IsDeleted && r.CreatedAtUtc > since && r.BusinessDate == today && reps.Contains(r.RepId));
            q = initial ? q.OrderByDescending(r => r.CreatedAtUtc) : q.OrderBy(r => r.CreatedAtUtc);
            var rows = await q.Take(max).Select(r => new
            {
                r.Id, r.CreatedAtUtc, r.ReceivedAtUtc, r.RepId, Rep = r.Rep.FullName, Distributor = r.Distributor.Name, r.DocumentPhotoId, Qty = r.Lines.Sum(l => (int?)l.Quantity) ?? 0,
                Ping = db.LocationPings.Where(p => p.Source == LocationSource.Receipt && p.RefId == r.Id && p.RepId == r.RepId).OrderBy(p => p.Id)
                    .Select(p => new { p.Latitude, p.Longitude }).FirstOrDefault(),
            }).ToListAsync();
            all.AddRange(rows.Select(r => new LiveEvent("receipt-" + r.Id, LiveEventKind.Receipt, r.CreatedAtUtc, r.ReceivedAtUtc, r.RepId, r.Rep, null, null,
                r.Ping?.Latitude, r.Ping?.Longitude, $"/photos/{r.DocumentPhotoId}/thumb", r.Qty, null, false, r.Distributor)));
        }
        if (want(LiveEventKind.NewOutlet))
        {
            var q = db.Outlets.AsNoTracking().Where(o => o.CreatedAtUtc > since && o.CreatedById != null && reps.Contains(o.CreatedById.Value) && o.MergedIntoId == null);
            q = initial ? q.OrderByDescending(o => o.CreatedAtUtc) : q.OrderBy(o => o.CreatedAtUtc);
            var rows = await q.Take(max).Select(o => new
            {
                o.Id, o.CreatedAtUtc, RepId = o.CreatedById!.Value, Rep = names.Where(n => n.Id == o.CreatedById).Select(n => n.FullName).FirstOrDefault(),
                o.Name, o.Latitude, o.Longitude, o.FrontPhotoId,
            }).ToListAsync();
            all.AddRange(rows.Select(o => new LiveEvent("outlet-" + o.Id, LiveEventKind.NewOutlet, o.CreatedAtUtc, o.CreatedAtUtc, o.RepId, o.Rep ?? "", o.Id, o.Name,
                o.Latitude, o.Longitude, o.FrontPhotoId is { } ph ? $"/photos/{ph}/thumb" : null, 0, null, false)));
        }
        if (want(LiveEventKind.DayClose))
        {
            var q = db.DayCloses.AsNoTracking().Where(c => c.ClosedAtUtc > since && c.BusinessDate == today && reps.Contains(c.RepId));
            q = initial ? q.OrderByDescending(c => c.ClosedAtUtc) : q.OrderBy(c => c.ClosedAtUtc);
            var rows = await q.Take(max).Select(c => new
            {
                c.Id, c.ClosedAtUtc, c.RepId, Rep = names.Where(n => n.Id == c.RepId).Select(n => n.FullName).FirstOrDefault(),
                Ping = db.LocationPings.Where(p => p.Source == LocationSource.DayClose && p.RepId == c.RepId && p.BusinessDate == c.BusinessDate).OrderByDescending(p => p.AtUtc)
                    .Select(p => new { p.Latitude, p.Longitude }).FirstOrDefault(),
            }).ToListAsync();
            all.AddRange(rows.Select(c => new LiveEvent("close-" + c.Id, LiveEventKind.DayClose, c.ClosedAtUtc, c.ClosedAtUtc, c.RepId, c.Rep ?? "", null, null,
                c.Ping?.Latitude, c.Ping?.Longitude, null, 0, null, false)));
        }
        if (want(LiveEventKind.AnnouncementAck))
        {
            var q = db.AnnouncementReads.AsNoTracking().Where(r => r.AcknowledgedAtUtc != null && r.AcknowledgedAtUtc > since && reps.Contains(r.UserId));
            q = initial ? q.OrderByDescending(r => r.AcknowledgedAtUtc) : q.OrderBy(r => r.AcknowledgedAtUtc);
            var rows = await q.Take(max).Select(r => new
            {
                r.Id, At = r.AcknowledgedAtUtc!.Value, r.UserId, Rep = names.Where(n => n.Id == r.UserId).Select(n => n.FullName).FirstOrDefault(),
                Title = db.Announcements.Where(a => a.Id == r.AnnouncementId).Select(a => a.Title).FirstOrDefault(),
            }).ToListAsync();
            all.AddRange(rows.Select(r => new LiveEvent("ack-" + r.Id, LiveEventKind.AnnouncementAck, r.At, r.At, r.UserId, r.Rep ?? "", null, null, null, null, null, 0, null, false, r.Title)));
        }

        var picked = (initial ? all.OrderByDescending(e => e.CreatedAtUtc).Take(max).OrderBy(e => e.CreatedAtUtc) : all.OrderBy(e => e.CreatedAtUtc).Take(max)).ToList();
        var next = picked.Count == 0 ? Math.Max(afterTicks, initial ? since.Ticks : 0) : Math.Max(afterTicks, picked.Max(e => e.CreatedAtUtc.Ticks));
        return new(picked, next);
    }

    /// <summary>Dải số hôm nay. Số bán cộng từ cùng nguồn với báo cáo (ReportService), số nhập từ phiếu nhận trong phạm vi.</summary>
    public async Task<LiveTotals> TotalsAsync(UserScope s, DateOnly day, LiveScope f, IReadOnlyList<RepPosition> positions)
    {
        if (!access.CanViewLiveMap(s)) return new(0, 0, 0, 0, 0, 0, 0, 0, 0);
        var t = await reports.TotalsAsync(s, day, day, f.BranchId, f.RepId);
        var reps = RepsIn(s, f).Select(u => u.Id);
        var rc = await db.StockReceipts.AsNoTracking().Where(r => !r.IsDeleted && r.BusinessDate == day && reps.Contains(r.RepId))
            .Select(r => r.Lines.Sum(l => (int?)l.Quantity) ?? 0).ToListAsync();
        return new(t.Quantity, t.Visits, t.SoldVisits, t.OutletsWithOrder, rc.Sum(), rc.Count, t.Revenue, positions.Count(p => p.State == RepLiveState.Active), positions.Count);
    }

    /// <summary>Nhập từ nhà phân phối hôm nay theo nhà phân phối, kèm tọa độ lần nhận gần nhất (điểm vị trí của phiếu nhận).</summary>
    public async Task<IReadOnlyList<DistributorToday>> DistributorsTodayAsync(UserScope s, DateOnly day, LiveScope f)
    {
        if (!access.CanViewLiveMap(s)) return [];
        var reps = RepsIn(s, f).Select(u => u.Id);
        var rows = await db.StockReceipts.AsNoTracking().Where(r => !r.IsDeleted && r.BusinessDate == day && reps.Contains(r.RepId))
            .Select(r => new
            {
                r.DistributorId, r.Distributor.Name, Qty = r.Lines.Sum(l => (int?)l.Quantity) ?? 0,
                Ping = db.LocationPings.Where(p => p.Source == LocationSource.Receipt && p.RefId == r.Id && p.RepId == r.RepId).OrderBy(p => p.Id)
                    .Select(p => new { p.Latitude, p.Longitude }).FirstOrDefault(),
            }).ToListAsync();
        return rows.GroupBy(r => (r.DistributorId, r.Name)).Select(g =>
        {
            var p = g.Select(x => x.Ping).LastOrDefault(x => x is not null);
            return new DistributorToday(g.Key.DistributorId, g.Key.Name, g.Sum(x => x.Qty), g.Count(), p?.Latitude, p?.Longitude);
        }).OrderByDescending(d => d.Quantity).ToList();
    }

    /// <summary>Phân hiệu người xem được chọn trong bộ chọn phạm vi.</summary>
    public async Task<IReadOnlyList<(int Id, string Name)>> BranchesAsync(UserScope s) =>
        (await scope.Branches(s).AsNoTracking().Where(b => b.IsActive).OrderBy(b => b.Name).Select(b => new { b.Id, b.Name }).ToListAsync()).Select(b => (b.Id, b.Name)).ToList();

    public async Task<IReadOnlyList<BranchMarker>> BranchMarkersAsync(UserScope s, LiveScope f)
    {
        if (!access.CanViewLiveMap(s)) return [];
        var rows = await scope.Outlets(s).AsNoTracking()
            .Where(o => o.Latitude != null && o.Longitude != null && o.AssignedRep != null && o.AssignedRep.BranchId != null
                && o.LifecycleStage != LifecycleStage.Closed && o.LifecycleStage != LifecycleStage.Archived && (f.BranchId == null || o.AssignedRep.BranchId == f.BranchId))
            .GroupBy(o => o.AssignedRep!.BranchId!.Value)
            .Select(g => new { Id = g.Key, Lat = g.Average(o => o.Latitude!.Value), Lng = g.Average(o => o.Longitude!.Value), N = g.Count() }).ToListAsync();
        var names = await scope.Branches(s).AsNoTracking().Select(b => new { b.Id, b.Name }).ToDictionaryAsync(b => b.Id, b => b.Name);
        return rows.Where(r => names.ContainsKey(r.Id)).Select(r => new BranchMarker(r.Id, names[r.Id], r.Lat, r.Lng, r.N)).OrderBy(b => b.Name).ToList();
    }
}
