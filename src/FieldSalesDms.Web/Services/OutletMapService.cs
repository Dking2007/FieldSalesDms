using FieldSalesDms.Web.Data;
using FieldSalesDms.Web.Domain;
using FieldSalesDms.Web.Services.Lifecycle;
using Microsoft.EntityFrameworkCore;

namespace FieldSalesDms.Web.Services;

/// <summary>
/// Khung và bộ lọc của bản đồ điểm bán (A2). West/South/East/North null thì không giới hạn khung (dùng khi chọn một vùng trên cây khu vực để phóng tới).
/// </summary>
public sealed record MapQuery(double? West = null, double? South = null, double? East = null, double? North = null, int Zoom = 12, int? BranchId = null, Guid? RepId = null,
    OutletTier? Tier = null, OutletLabels? Label = null, OutletType? Type = null, LifecycleStage? Stage = null, int? AreaId = null);

public sealed record CountItem(string Key, int Count);

/// <summary>Số liệu nhanh trong khung (BR-104): theo hạng, nhãn, loại, giai đoạn; % lâu chưa ghé.</summary>
public sealed record MapSummary(int Total, IReadOnlyDictionary<OutletTier, int> ByTier, IReadOnlyDictionary<OutletLabels, int> ByLabel,
    IReadOnlyDictionary<OutletType, int> ByType, IReadOnlyDictionary<LifecycleStage, int> ByStage, decimal StalePercent);

public sealed record VisitThumb(int VisitId, DateTime VisitedAtUtc, bool Sold, decimal Amount, Guid? PhotoId, string RepName);

/// <summary>Thẻ điểm bán (BR-105).</summary>
public sealed record OutletCard(int Id, string Name, OutletType Type, OutletTier Tier, OutletLabels Labels, string? OwnerName, string? Phone,
    string? RepName, Guid? FrontPhotoId, string? FrontPhotoPath, decimal Revenue90d, IReadOnlyList<decimal> Revenue13Weeks, DateTime? LastVisitAtUtc, DateTime? LastSaleAtUtc,
    IReadOnlyList<string> TopProducts, IReadOnlyList<VisitThumb> Last5Visits, int? Health, LifecycleStage Stage, int? CycleDays, string Commune);

public enum FeedKind { NewOutlet, VisitSold, VisitNotSold, Receipt }

/// <summary>Một dòng bảng tin "Điểm mới" (BR-106). Key để trình duyệt bỏ trùng giữa hai lần hỏi chồng lấn.</summary>
public sealed record FeedItem(string Key, FeedKind Kind, DateTime CreatedAtUtc, int? OutletId, string Title, string Sub, double? Lat, double? Lng, OutletLabels Labels);
public sealed record FeedPage(IReadOnlyList<FeedItem> Items, long NextTicks);

/// <summary>Một điểm trong lộ trình ngày (BR-107): thứ tự các điểm đã đến theo giờ lập phiếu, không phải đường đi thật.</summary>
public sealed record RouteStop(int Seq, int OutletId, string OutletName, double Lat, double Lng, DateTime VisitedAtUtc, bool Sold);

/// <summary>Ô lưới của lớp nhiệt doanh số (BR-107, thay cho Leaflet.heat): tổng doanh thu 90 ngày các điểm trong ô.</summary>
public sealed record HeatCell(double South, double West, double North, double East, decimal Revenue, int Outlets);

/// <summary>Một mục của cây khu vực trên bản đồ: phân hiệu → khu vực, số điểm có vị trí.</summary>
public sealed record AreaNode(int Id, string Name, int Outlets, string? Rep);
public sealed record BranchNode(int Id, string Name, int Outlets, IReadOnlyList<AreaNode> Areas);

/// <summary>
/// Bản đồ điểm bán kiểu quản lý game (A2, BR-100..107). Chỉ số đọc từ cột job đêm ghi (BR-103); nhãn tính khi đọc nên "Mới", "Chưa xác minh" đúng ngay.
/// Dữ liệu bản đồ chỉ có số; tên điểm chỉ ra qua partial Razor (tự mã hóa HTML).
/// </summary>
public class OutletMapService(AppDbContext db, ScopeService scope, SettingService settings, IClock clock, OutletProfileService profiles)
{
    public const int FeedOverlapSeconds = 20;

    private sealed record Row(int Id, double Lat, double Lng, OutletType Type, OutletTier Tier, int? Health, LifecycleStage Stage, DateTime CreatedAtUtc,
        DateTime? LastVisitAtUtc, string? LicenseNo, DateOnly? LicenseExpiry, bool IsVerified, bool HasCurrentNewProduct, DateOnly? ComebackUntil, decimal Revenue90d);

    private sealed record LabelContext(DateOnly Today, int NewDays, int StaleDays, bool AnyNew);

    private async Task<LabelContext> LabelContextAsync()
    {
        var today = clock.BusinessDate(clock.UtcNow);
        var newProductDays = await settings.GetIntAsync("NewProductDays", LifecycleSettings.Default.NewProductDays);
        var anyNew = (await db.Products.AsNoTracking().ToListAsync()).Any(p => ProductRules.IsNew(p, today, newProductDays));
        return new(today, await settings.GetIntAsync("NewOutletDays", LifecycleSettings.Default.NewOutletDays),
            await settings.GetIntAsync("StaleOutletDays", LifecycleSettings.Default.StaleOutletDays), anyNew);
    }

    private OutletLabels LabelsOf(Row r, LabelContext c) => OutletLabelRules.Compute(new LabelInput(clock.BusinessDate(r.CreatedAtUtc),
        r.LastVisitAtUtc is { } v ? clock.BusinessDate(v) : null, r.Stage, r.LicenseNo, r.LicenseExpiry, r.IsVerified, r.HasCurrentNewProduct, c.AnyNew, r.ComebackUntil),
        c.Today, c.NewDays, c.StaleDays);

    /// <summary>Điểm có vị trí trong phạm vi, khung và bộ lọc theo vùng (phân hiệu, khu vực, chuyên viên). Bỏ điểm đã gộp (ScopeService) và Lưu trữ (trừ khi lọc Lưu trữ).</summary>
    private IQueryable<Outlet> Base(UserScope s, MapQuery q)
    {
        var o = scope.Outlets(s).AsNoTracking().Where(x => x.Latitude != null && x.Longitude != null);
        if (q is { West: { } w, South: { } so, East: { } e, North: { } n })
            o = o.Where(x => x.Latitude >= so && x.Latitude <= n && x.Longitude >= w && x.Longitude <= e);
        if (q.BranchId is { } b) o = o.Where(x => db.SalesAreaCommunes.Any(c => c.CommuneId == x.CommuneId && c.SalesArea.IsActive && c.SalesArea.BranchId == b));
        if (q.AreaId is { } a) o = o.Where(x => db.SalesAreaCommunes.Any(c => c.CommuneId == x.CommuneId && c.SalesAreaId == a));
        if (q.RepId is { } r) o = o.Where(x => x.AssignedRepId == r);
        return q.Stage == LifecycleStage.Archived ? o : o.Where(x => x.LifecycleStage != LifecycleStage.Archived);
    }

    private static Task<List<Row>> RowsAsync(IQueryable<Outlet> q) =>
        q.Select(x => new Row(x.Id, x.Latitude!.Value, x.Longitude!.Value, x.Type, x.Tier, x.HealthScore, x.LifecycleStage, x.CreatedAtUtc, x.LastVisitAtUtc,
            x.RetailLicenseNo, x.RetailLicenseExpiry, x.IsVerified, x.HasCurrentNewProduct, x.ComebackUntil, x.Revenue90d)).ToListAsync();

    private async Task<List<(Row Row, OutletLabels Labels)>> FilteredAsync(UserScope s, MapQuery q)
    {
        var o = Base(s, q);
        if (q.Tier is { } t) o = o.Where(x => x.Tier == t);
        if (q.Type is { } ty) o = o.Where(x => x.Type == ty);
        if (q.Stage is { } st) o = o.Where(x => x.LifecycleStage == st);
        var ctx = await LabelContextAsync();
        var rows = (await RowsAsync(o)).Select(r => (r, LabelsOf(r, ctx)));
        if (q.Label is { } l && l != OutletLabels.None) rows = rows.Where(x => (x.Item2 & l) != 0);
        return rows.ToList();
    }

    public async Task<MapData> GetDataAsync(UserScope s, MapQuery q)
    {
        var pts = (await FilteredAsync(s, q)).Select(x => new MapPoint(x.Row.Id, x.Row.Lat, x.Row.Lng, x.Row.Type, x.Row.Tier, x.Row.Health, x.Labels, x.Row.Stage)).ToList();
        return GridCluster.Build(pts, q.Zoom);
    }

    /// <summary>Khung bao các điểm khớp bộ lọc (để phóng tới vùng chọn trên cây), null khi không có điểm.</summary>
    public async Task<(double South, double West, double North, double East)?> BoundsAsync(UserScope s, MapQuery q)
    {
        var pts = await FilteredAsync(s, q with { West = null, South = null, East = null, North = null });
        if (pts.Count == 0) return null;
        return (pts.Min(p => p.Row.Lat), pts.Min(p => p.Row.Lng), pts.Max(p => p.Row.Lat), pts.Max(p => p.Row.Lng));
    }

    /// <summary>Số đếm cho chip lọc: tính trên khung và vùng đang chọn, chưa áp chip (để thấy mỗi chip có bao nhiêu điểm).</summary>
    public async Task<MapSummary> GetSummaryAsync(UserScope s, MapQuery q)
    {
        var ctx = await LabelContextAsync();
        var rows = (await RowsAsync(Base(s, q with { Stage = q.Stage == LifecycleStage.Archived ? LifecycleStage.Archived : null }))).Select(r => (Row: r, Labels: LabelsOf(r, ctx))).ToList();
        var labels = Enum.GetValues<OutletLabels>().Where(l => l != OutletLabels.None).ToDictionary(l => l, l => rows.Count(r => r.Labels.HasFlag(l)));
        return new(rows.Count,
            Enum.GetValues<OutletTier>().ToDictionary(t => t, t => rows.Count(r => r.Row.Tier == t)),
            labels,
            Enum.GetValues<OutletType>().ToDictionary(t => t, t => rows.Count(r => r.Row.Type == t)),
            Enum.GetValues<LifecycleStage>().ToDictionary(t => t, t => rows.Count(r => r.Row.Stage == t)),
            rows.Count == 0 ? 0 : Math.Round(100m * labels[OutletLabels.Stale] / rows.Count, 0));
    }

    /// <summary>Điểm trong khung xếp theo việc cần ghé gấp: có nguy cơ, ngủ đông trước; rồi trễ hẹn mua; rồi doanh thu 90 ngày cao.</summary>
    public async Task<PagedList<OutletListRow>> InViewAsync(UserScope s, MapQuery q, int page, int pageSize = 10)
    {
        var ids = (await FilteredAsync(s, q)).Select(x => x.Row.Id).ToList();
        var today = clock.BusinessDate(clock.UtcNow);
        var query = db.Outlets.AsNoTracking().Where(o => ids.Contains(o.Id))
            .OrderBy(o => o.LifecycleStage == LifecycleStage.AtRisk ? 0 : o.LifecycleStage == LifecycleStage.Dormant ? 1 : o.LifecycleStage == LifecycleStage.Lost ? 3 : 2)
            .ThenBy(o => o.NextExpectedSaleAt == null || o.NextExpectedSaleAt >= today).ThenBy(o => o.NextExpectedSaleAt)
            .ThenByDescending(o => o.Revenue90d).ThenBy(o => o.Id)
            .Select(o => new OutletListRow(o.Id, o.Code, o.Name, o.Phone, o.Commune.Name, o.AssignedRep!.FullName, o.LifecycleStage, o.Tier,
                o.HealthScore, o.OrderCycleDays, o.NextExpectedSaleAt, o.LastSaleAtUtc, o.Revenue90d, o.IsVerified, o.Latitude, o.Longitude));
        return await query.ToPagedAsync(page, pageSize);
    }

    /// <summary>Phân hiệu → khu vực trong phạm vi, kèm số điểm có vị trí và người phụ trách chính hôm nay (cây khu vực, design-system 6d).</summary>
    public async Task<IReadOnlyList<BranchNode>> AreaTreeAsync(UserScope s)
    {
        var today = clock.BusinessDate(clock.UtcNow);
        var areas = await scope.SalesAreas(s).AsNoTracking().Where(a => a.IsActive).OrderBy(a => a.Name)
            .Select(a => new
            {
                a.Id, a.Name, a.BranchId,
                Outlets = scope.Outlets(s).Count(o => o.Latitude != null && o.LifecycleStage != LifecycleStage.Archived && db.SalesAreaCommunes.Any(c => c.CommuneId == o.CommuneId && c.SalesAreaId == a.Id)),
                Rep = a.Assignments.Where(x => x.Role == AreaRole.Primary && x.FromDate <= today && (x.ToDate == null || x.ToDate >= today)).Select(x => x.Rep.FullName).FirstOrDefault(),
            }).ToListAsync();
        var branches = await scope.Branches(s).AsNoTracking().Where(b => b.IsActive).OrderBy(b => b.Name).Select(b => new { b.Id, b.Name }).ToListAsync();
        return branches.Select(b =>
        {
            var list = areas.Where(a => a.BranchId == b.Id).Select(a => new AreaNode(a.Id, a.Name, a.Outlets, a.Rep)).ToList();
            return new BranchNode(b.Id, b.Name, list.Sum(a => a.Outlets), list);
        }).ToList();
    }

    /// <summary>Thẻ điểm bán (BR-105); null khi ngoài phạm vi.</summary>
    public async Task<OutletCard?> GetCardAsync(UserScope s, int outletId)
    {
        var o = await scope.Outlets(s).AsNoTracking().Where(x => x.Id == outletId).Select(x => new
        {
            Row = new Row(x.Id, x.Latitude ?? 0, x.Longitude ?? 0, x.Type, x.Tier, x.HealthScore, x.LifecycleStage, x.CreatedAtUtc, x.LastVisitAtUtc,
                x.RetailLicenseNo, x.RetailLicenseExpiry, x.IsVerified, x.HasCurrentNewProduct, x.ComebackUntil, x.Revenue90d),
            x.Name, x.OwnerName, x.Phone, Rep = x.AssignedRep!.FullName, x.FrontPhotoId, x.FrontPhotoPath, x.LastSaleAtUtc, x.OrderCycleDays, Commune = x.Commune.Name,
        }).FirstOrDefaultAsync();
        if (o is null) return null;
        var ctx = await LabelContextAsync();
        var visits = await db.Visits.AsNoTracking().Where(v => v.OutletId == outletId && !v.IsCancelled).OrderByDescending(v => v.VisitedAtUtc).ThenByDescending(v => v.Id).Take(5)
            .Select(v => new VisitThumb(v.Id, v.VisitedAtUtc, v.Result == VisitResult.Sold, v.TotalAmount, v.PhotoId, v.Rep.FullName)).ToListAsync();
        var from = ctx.Today.AddDays(-89);
        var top = await db.VisitLines.AsNoTracking()
            .Where(l => l.Visit.OutletId == outletId && !l.Visit.IsCancelled && l.Visit.Status == VisitStatus.Saved && l.Visit.BusinessDate >= from)
            .GroupBy(l => l.Product.Name).Select(g => new { g.Key, Qty = g.Sum(l => l.Quantity) }).OrderByDescending(x => x.Qty).Take(3).Select(x => x.Key).ToListAsync();
        return new OutletCard(o.Row.Id, o.Name, o.Row.Type, o.Row.Tier, LabelsOf(o.Row, ctx), o.OwnerName, o.Phone, o.Rep, o.FrontPhotoId, o.FrontPhotoPath, o.Row.Revenue90d,
            await profiles.WeeklyRevenueAsync(outletId, ctx.Today, 13), o.Row.LastVisitAtUtc, o.LastSaleAtUtc, top, visits, o.Row.Health, o.Row.Stage, o.OrderCycleDays, o.Commune);
    }

    /// <summary>
    /// Bảng tin "Điểm mới" (BR-106): điểm mới, phiếu đơn, phiếu nhận có giờ máy chủ nhận &gt; con trỏ − 20 giây, trong phạm vi, mới nhất trước.
    /// Con trỏ là giờ máy chủ nhận nên phiếu gửi bù (BR-185) vẫn hiện. afterTicks = 0: lần đầu, lấy take dòng mới nhất.
    /// </summary>
    public async Task<FeedPage> GetFeedAsync(UserScope s, long afterTicks, int take = 30)
    {
        var now = clock.UtcNow;
        DateTime? since = afterTicks > 0 ? new DateTime(afterTicks, DateTimeKind.Utc).AddSeconds(-FeedOverlapSeconds) : null;
        var ctx = await LabelContextAsync();
        var outlets = scope.Outlets(s).AsNoTracking();

        var newOutlets = await outlets.Where(o => since == null || o.CreatedAtUtc > since).OrderByDescending(o => o.CreatedAtUtc).Take(take)
            .Select(o => new
            {
                Row = new Row(o.Id, o.Latitude ?? 0, o.Longitude ?? 0, o.Type, o.Tier, o.HealthScore, o.LifecycleStage, o.CreatedAtUtc, o.LastVisitAtUtc,
                    o.RetailLicenseNo, o.RetailLicenseExpiry, o.IsVerified, o.HasCurrentNewProduct, o.ComebackUntil, o.Revenue90d),
                o.Name, o.Latitude, o.Longitude, Creator = db.Users.Where(u => u.Id == o.CreatedById).Select(u => u.FullName).FirstOrDefault(),
            }).ToListAsync();
        var visits = await db.Visits.AsNoTracking().Where(v => outlets.Any(o => o.Id == v.OutletId) && (since == null || v.ReceivedAtUtc > since))
            .OrderByDescending(v => v.ReceivedAtUtc).Take(take)
            .Select(v => new { v.Id, v.ReceivedAtUtc, v.VisitedAtUtc, v.OutletId, Outlet = v.Outlet.Name, v.Outlet.Latitude, v.Outlet.Longitude, Sold = v.Result == VisitResult.Sold,
                v.TotalAmount, Rep = v.Rep.FullName, Reason = v.NoSaleReason != null ? v.NoSaleReason.Name : null, v.IsCancelled }).ToListAsync();
        var receipts = await scope.ByRep(s, db.StockReceipts).AsNoTracking().Where(r => !r.IsDeleted && (since == null || r.CreatedAtUtc > since))
            .OrderByDescending(r => r.CreatedAtUtc).Take(take)
            .Select(r => new { r.Id, r.CreatedAtUtc, Rep = r.Rep.FullName, Distributor = r.Distributor.Name, Qty = r.Lines.Sum(l => l.Quantity), r.DistributorWarehouse.Lat, r.DistributorWarehouse.Lng })
            .ToListAsync();

        string Time(DateTime utc) => clock.ToLocal(utc).ToString("HH:mm dd/MM");
        var items = newOutlets.Select(o => new FeedItem($"outlet-{o.Row.Id}", FeedKind.NewOutlet, o.Row.CreatedAtUtc, o.Row.Id, o.Name,
                $"{o.Creator ?? "Văn phòng"} thêm · {Time(o.Row.CreatedAtUtc)}", o.Latitude, o.Longitude, LabelsOf(o.Row, ctx)))
            .Concat(visits.Where(v => !v.IsCancelled).Select(v => new FeedItem($"visit-{v.Id}", v.Sold ? FeedKind.VisitSold : FeedKind.VisitNotSold, v.ReceivedAtUtc, v.OutletId,
                "Phiếu đơn · " + v.Outlet,
                (v.Sold ? $"{v.TotalAmount:N0}đ" : "Không bán" + (v.Reason is null ? "" : $" ({v.Reason})")) + $" · {v.Rep} · {Time(v.VisitedAtUtc)}"
                    + (v.ReceivedAtUtc - v.VisitedAtUtc > TimeSpan.FromMinutes(30) ? " · gửi bù" : ""),
                v.Latitude, v.Longitude, OutletLabels.None)))
            .Concat(receipts.Select(r => new FeedItem($"receipt-{r.Id}", FeedKind.Receipt, r.CreatedAtUtc, null, $"Nhận hàng · {r.Qty:N0} bao",
                $"{r.Rep} · {r.Distributor} · {Time(r.CreatedAtUtc)}", r.Lat, r.Lng, OutletLabels.None)))
            .OrderByDescending(i => i.CreatedAtUtc).ThenBy(i => i.Key).Take(take).ToList();
        var next = Math.Max(now.Ticks, items.Count > 0 ? items.Max(i => i.CreatedAtUtc.Ticks) : 0);
        return new FeedPage(items, next);
    }

    /// <summary>Lộ trình một ngày của chuyên viên (BR-107): các phiếu đơn chưa hủy trong ngày theo giờ lập, ở điểm có vị trí.</summary>
    public async Task<IReadOnlyList<RouteStop>> GetRepDayAsync(UserScope s, Guid repId, DateOnly date)
    {
        if (!await scope.CanSeeRepAsync(s, repId)) return [];
        var rows = await scope.ByRep(s, db.Visits).AsNoTracking()
            .Where(v => v.RepId == repId && v.BusinessDate == date && !v.IsCancelled && v.Outlet.Latitude != null && v.Outlet.Longitude != null)
            .OrderBy(v => v.VisitedAtUtc).ThenBy(v => v.Id)
            .Select(v => new { v.OutletId, v.Outlet.Name, Lat = v.Outlet.Latitude!.Value, Lng = v.Outlet.Longitude!.Value, v.VisitedAtUtc, Sold = v.Result == VisitResult.Sold })
            .ToListAsync();
        return rows.Select((r, i) => new RouteStop(i + 1, r.OutletId, r.Name, r.Lat, r.Lng, r.VisitedAtUtc, r.Sold)).ToList();
    }

    /// <summary>Lớp nhiệt doanh số (BR-107): ô lưới 48 điểm ảnh ở mức zoom, Σ doanh thu 90 ngày các điểm trong ô (chỉ ô có doanh thu).</summary>
    public async Task<IReadOnlyList<HeatCell>> GetHeatAsync(UserScope s, MapQuery q, int cellPx = 48)
    {
        var rows = (await FilteredAsync(s, q)).Select(x => x.Row).Where(r => r.Revenue90d > 0).ToList();
        var scale = 256d * Math.Pow(2, q.Zoom);
        double Lng(double x) => x / scale * 360 - 180;
        double Lat(double y) => Math.Atan(Math.Sinh(Math.PI * (1 - 2 * y / scale))) * 180 / Math.PI;
        return rows.GroupBy(r =>
            {
                var (x, y) = GridCluster.Pixel(r.Lat, r.Lng, q.Zoom);
                return ((long)Math.Floor(x / cellPx), (long)Math.Floor(y / cellPx));
            })
            .Select(g => new HeatCell(Lat((g.Key.Item2 + 1) * cellPx), Lng(g.Key.Item1 * cellPx), Lat(g.Key.Item2 * cellPx), Lng((g.Key.Item1 + 1) * cellPx),
                g.Sum(r => r.Revenue90d), g.Count()))
            .OrderByDescending(c => c.Revenue).ToList();
    }

    /// <summary>Thẻ ETag của dữ liệu bản đồ: đổi khi điểm bán, phiếu đơn hay job đêm đổi, hoặc sang ngày mới (ops-security 2.4).</summary>
    public async Task<string> VersionAsync(UserScope s)
    {
        var outlets = await scope.Outlets(s).MaxAsync(o => (DateTime?)o.UpdatedAtUtc);
        var visits = await db.Visits.MaxAsync(v => (DateTime?)v.UpdatedAtUtc);
        var job = await db.JobRuns.Where(j => j.Name == "OutletStatsJob").MaxAsync(j => j.FinishedAtUtc);
        return $"\"{outlets?.Ticks ?? 0:x}-{visits?.Ticks ?? 0:x}-{job?.Ticks ?? 0:x}-{clock.BusinessDate(clock.UtcNow):yyyyMMdd}-{s.UserId.ToString("N")[..8]}\"";
    }
}
