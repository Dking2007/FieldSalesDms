using FieldSalesDms.Web.Data;
using FieldSalesDms.Web.Domain;
using Microsoft.EntityFrameworkCore;

namespace FieldSalesDms.Web.Services;

/// <summary>Điểm trong danh sách Hôm nay đến từ đâu: điểm đã chọn trong kế hoạch, điểm thuộc xã đã lên kế hoạch, hay điểm gần vị trí hiện tại.</summary>
public enum TodaySource { Planned, PlannedCommune, Nearby }

public enum TodayStatus { NotVisited, Sold, NotSold }

/// <summary>Hint: việc nên làm khi điểm có trong gợi ý ghé (BR-134), ví dụ "Ghé hỏi lý do".</summary>
/// <summary>Số trong ngày của chuyên viên: số điểm đã ghé, số bao đã bán (phiếu đã vào sổ), số bao đang trên tay.</summary>
public sealed record FieldDay(int Visited, int SoldQty, int HeldQty);

/// <summary>Một điểm đã ghé trong ngày, theo giờ ghé lần đầu: có tọa độ điểm bán thì vẽ được trên sơ đồ đường đi (không dùng bản đồ nền).</summary>
public sealed record DayStop(int OutletId, string Name, double Lat, double Lng, bool Sold);

public sealed record TodayOutlet(int OutletId, string Name, string ShortAddress, TodaySource Source, int? DistanceMeters, int? DaysSinceVisit, TodayStatus Status,
    string? Hint = null, Guid? PhotoId = null);

/// <summary>Sản phẩm trên phiếu đơn (BR-93). Rank: 1 mới, 2 điểm này hay mua, 3 chuyên viên hay bán, 4 còn lại. Dimmed khi hết trên tay.</summary>
public sealed record ProductChoice(int ProductId, string Name, string Unit, decimal Price, int OnHand, bool IsNew, bool Dimmed, int Rank);

public sealed record ReasonChoice(int Id, string Name, bool RequiresNote);

/// <summary>
/// Mọi thứ để vẽ phiếu đơn F3 (BR-90, 93–95, 98, 161/193, 207, 212). IsFamiliarPlace: nơi quen nên ảnh là ảnh hàng (có bán), không thì ảnh mặt tiền.
/// DistanceMeters: từ GPS lúc mở phiếu tới điểm bán. FamiliarCandidate: đã xác minh, có ảnh mặt tiền và tọa độ, nên đứng trong
/// FamiliarPlaceRadiusMeters là nơi quen (máy tính lại khi có GPS). RequiresReason: điểm Ngủ đông, phiếu nào cũng phải chọn lý do (BR-136).
/// </summary>
public sealed record VisitFormModel(int OutletId, string OutletName, string? OwnerName, string? Phone, string? Address,
    bool HasCoords, bool NeedsOwnerConsent, string RepName, string BranchName,
    IReadOnlyList<ProductChoice> Products, IReadOnlyDictionary<int, int> Usual, int[] QuantityChips,
    IReadOnlyList<ReasonChoice> NoSaleReasons, int? DefaultNoSaleReasonId,
    IReadOnlyList<string> NoteChips, bool PhotoRequiredWhenSold, bool PhotoRequiredWhenNotSold, bool IsFamiliarPlace,
    ShopStockEstimate? Estimate, int? DistanceMeters, double? OutletLat = null, double? OutletLng = null, bool FamiliarCandidate = false,
    bool RequiresReason = false);

/// <summary>Nhập liệu thông minh cho chuyên viên (BR-90..98, 212). Mọi truy vấn qua ScopeService, chỉ dữ liệu của chính chuyên viên.</summary>
public class SmartEntryService(AppDbContext db, ScopeService scope, StockService stock, PlanService plans, SettingService settings, UserPreferenceService prefs, IClock clock,
    OutletLifecycleService lifecycle)
{
    public const int NearbyMax = 10;
    public const int OwnNotes = 5;
    public const int HabitDays = 90;

    private IQueryable<Outlet> Open(UserScope s) =>
        scope.Outlets(s).AsNoTracking().Where(o => o.LifecycleStage != LifecycleStage.Closed && o.LifecycleStage != LifecycleStage.Archived);

    /// <summary>
    /// Danh sách Hôm nay (BR-91): điểm đã chọn trong kế hoạch (theo thứ tự), rồi điểm thuộc xã đã lên kế hoạch — điểm nên ghé theo BR-134 trước
    /// (Có nguy cơ, đến hạn mua, đến hạn theo hạng, mới kích hoạt, tiềm năng), còn lại lâu chưa ghé trước —, rồi tối đa 10 điểm gần vị trí hiện tại
    /// trong NearbyOutletRadiusMeters (gần trước). Trạng thái theo phiếu chưa hủy của ngày date; điểm có trong gợi ý kèm việc nên làm.
    /// </summary>
    public async Task<IReadOnlyList<TodayOutlet>> GetTodayOutletsAsync(UserScope s, DateOnly date, double? lat, double? lng)
    {
        var repId = s.UserId;
        var plannedIds = await plans.PlannedOutletIdsAsync(repId, date);
        var communeIds = await plans.PlannedCommuneIdsAsync(repId, date);
        var rows = new List<(OutletRow Row, TodaySource Source)>();

        var planned = (await Rows(Open(s).Where(o => plannedIds.Contains(o.Id)))).ToDictionary(r => r.Id);
        rows.AddRange(plannedIds.Where(planned.ContainsKey).Select(id => (planned[id], TodaySource.Planned)));

        var suggested = communeIds.Count > 0 ? await lifecycle.SuggestVisitsAsync(s, repId, date, communeIds, int.MaxValue) : [];
        var rank = suggested.Select((x, i) => (x.OutletId, i)).ToDictionary(x => x.OutletId, x => x.i);
        var hints = suggested.ToDictionary(x => x.OutletId, x => x.ActionText);
        var inCommunes = await Rows(Open(s).Where(o => communeIds.Contains(o.CommuneId) && !plannedIds.Contains(o.Id)));
        rows.AddRange(inCommunes.OrderBy(r => rank.GetValueOrDefault(r.Id, int.MaxValue)).ThenBy(r => r.LastVisitAtUtc ?? DateTime.MinValue).ThenBy(r => r.Name)
            .Select(r => (r, TodaySource.PlannedCommune)));

        if (lat is { } la && lng is { } ln)
        {
            var radius = await settings.GetIntAsync("NearbyOutletRadiusMeters", 1000);
            var (minLat, maxLat, minLng, maxLng) = Geo.Box(la, ln, radius);
            var listed = rows.Select(r => r.Row.Id).ToList();
            var near = await Rows(Open(s).Where(o => !listed.Contains(o.Id) && o.Latitude != null && o.Longitude != null
                && o.Latitude >= minLat && o.Latitude <= maxLat && o.Longitude >= minLng && o.Longitude <= maxLng));
            rows.AddRange(near.Select(r => (Row: r, D: Geo.DistanceMeters(la, ln, r.Lat!.Value, r.Lng!.Value))).Where(x => x.D <= radius)
                .OrderBy(x => x.D).ThenBy(x => x.Row.Name).Take(NearbyMax).Select(x => (x.Row, TodaySource.Nearby)));
        }

        var ids = rows.Select(r => r.Row.Id).ToList();
        var visited = await db.Visits.AsNoTracking().Where(v => v.RepId == repId && v.BusinessDate == date && !v.IsCancelled && ids.Contains(v.OutletId))
            .GroupBy(v => v.OutletId).Select(g => new { g.Key, Sold = g.Any(v => v.Result == VisitResult.Sold) }).ToDictionaryAsync(x => x.Key, x => x.Sold);

        return rows.Select(x =>
        {
            var r = x.Row;
            int? distance = lat is { } a && lng is { } b && r.Lat is { } ol && r.Lng is { } og ? (int)Math.Round(Geo.DistanceMeters(a, b, ol, og)) : null;
            int? days = r.LastVisitAtUtc is { } last ? date.DayNumber - clock.BusinessDate(last).DayNumber : null;
            var status = visited.TryGetValue(r.Id, out var sold) ? sold ? TodayStatus.Sold : TodayStatus.NotSold : TodayStatus.NotVisited;
            return new TodayOutlet(r.Id, r.Name, string.IsNullOrWhiteSpace(r.Address) ? r.Commune : r.Address!, x.Source, distance, days, status, hints.GetValueOrDefault(r.Id), r.PhotoId);
        }).ToList();
    }

    /// <summary>Ba số trong ngày ở Hôm nay (F2) và màn Đã lưu phiếu: điểm đã ghé (phiếu chưa hủy), bao đã bán (phiếu đã vào sổ), bao trên tay.</summary>
    public async Task<FieldDay> DaySummaryAsync(UserScope s, DateOnly date)
    {
        var day = scope.ByRep(s, db.Visits).AsNoTracking().Where(v => v.RepId == s.UserId && v.BusinessDate == date && !v.IsCancelled);
        var visited = await day.Select(v => v.OutletId).Distinct().CountAsync();
        var sold = await day.Where(v => v.Status == VisitStatus.Saved).SelectMany(v => v.Lines).SumAsync(l => (int?)l.Quantity) ?? 0;
        var held = (await stock.GetOnHandAsync(s.UserId)).Values.Where(q => q > 0).Sum();
        return new(visited, sold, held);
    }

    /// <summary>Các điểm đã ghé trong ngày của chính chuyên viên, theo giờ ghé lần đầu (phiếu chưa hủy, điểm bán có tọa độ); bán nếu có phiếu bán trong ngày.</summary>
    public async Task<IReadOnlyList<DayStop>> TodayRouteAsync(UserScope s, DateOnly date)
    {
        var rows = await scope.ByRep(s, db.Visits).AsNoTracking()
            .Where(v => v.RepId == s.UserId && v.BusinessDate == date && !v.IsCancelled && v.Outlet.Latitude != null && v.Outlet.Longitude != null)
            .GroupBy(v => new { v.OutletId, v.Outlet.Name, Lat = v.Outlet.Latitude!.Value, Lng = v.Outlet.Longitude!.Value })
            .Select(g => new { g.Key.OutletId, g.Key.Name, g.Key.Lat, g.Key.Lng, First = g.Min(v => v.VisitedAtUtc), Sold = g.Any(v => v.Result == VisitResult.Sold) })
            .ToListAsync();
        return rows.OrderBy(r => r.First).Select(r => new DayStop(r.OutletId, r.Name, r.Lat, r.Lng, r.Sold)).ToList();
    }

    /// <summary>
    /// Điểm tiếp theo sau khi lưu phiếu ở fromOutletId: điểm chưa ghé đầu tiên trong danh sách Hôm nay (BR-91) — điểm đã chọn trong kế hoạch theo thứ tự,
    /// không có thì điểm thuộc xã đã lên kế hoạch. Khoảng cách tính đường chim bay từ điểm vừa ghé. Không có thì null.
    /// </summary>
    public async Task<TodayOutlet?> NextPlannedAsync(UserScope s, DateOnly date, int fromOutletId)
    {
        var from = await scope.Outlets(s).AsNoTracking().Where(o => o.Id == fromOutletId).Select(o => new { o.Latitude, o.Longitude }).FirstOrDefaultAsync();
        var list = await GetTodayOutletsAsync(s, date, from?.Latitude, from?.Longitude);
        return list.FirstOrDefault(o => o.OutletId != fromOutletId && o.Status == TodayStatus.NotVisited && o.Source == TodaySource.Planned)
            ?? list.FirstOrDefault(o => o.OutletId != fromOutletId && o.Status == TodayStatus.NotVisited && o.Source == TodaySource.PlannedCommune);
    }

    private sealed record OutletRow(int Id, string Name, string? Address, string Commune, double? Lat, double? Lng, DateTime? LastVisitAtUtc, Guid? PhotoId);

    private Task<List<OutletRow>> Rows(IQueryable<Outlet> q) =>
        q.Select(o => new OutletRow(o.Id, o.Name, o.Address, o.Commune.Name, o.Latitude, o.Longitude, o.LastVisitAtUtc, o.FrontPhotoId)).ToListAsync();

    /// <summary>
    /// Sản phẩm trên phiếu đơn theo thứ tự BR-93: mới (trạng thái Mới hoặc ra mắt trong NewProductDays), điểm này hay mua (90 ngày),
    /// chuyên viên hay bán (90 ngày), còn lại. Gồm sản phẩm đang bán và sản phẩm còn trên tay; hết trên tay thì hiện mờ (BR-25).
    /// </summary>
    public async Task<IReadOnlyList<ProductChoice>> GetProductChoicesAsync(UserScope s, int outletId)
    {
        if (!await Open(s).AnyAsync(o => o.Id == outletId)) return [];
        var repId = s.UserId;
        var today = clock.BusinessDate(clock.UtcNow);
        var newDays = await settings.GetIntAsync("NewProductDays", 90);
        var onHand = await stock.GetOnHandAsync(repId);
        var held = onHand.Where(x => x.Value > 0).Select(x => x.Key).ToList();
        var products = await db.Products.AsNoTracking()
            .Where(p => p.Status == ProductStatus.New || p.Status == ProductStatus.Regular || (p.Status != ProductStatus.Draft && held.Contains(p.Id))).ToListAsync();

        var since = today.AddDays(-HabitDays);
        var sold = db.VisitLines.AsNoTracking().Where(l => l.Visit.Result == VisitResult.Sold && l.Visit.Status == VisitStatus.Saved && !l.Visit.IsCancelled && l.Visit.BusinessDate >= since);
        var atOutlet = await sold.Where(l => l.Visit.OutletId == outletId).GroupBy(l => l.ProductId).Select(g => new { g.Key, N = g.Count() }).ToDictionaryAsync(x => x.Key, x => x.N);
        var byRep = await sold.Where(l => l.Visit.RepId == repId).GroupBy(l => l.ProductId).Select(g => new { g.Key, Q = g.Sum(l => l.Quantity) }).ToDictionaryAsync(x => x.Key, x => x.Q);

        return products.Select(p =>
        {
            var isNew = ProductRules.IsNew(p, today, newDays);
            var rank = isNew ? 1 : atOutlet.ContainsKey(p.Id) ? 2 : byRep.ContainsKey(p.Id) ? 3 : 4;
            var weight = rank switch { 1 => -(p.LaunchDate?.DayNumber ?? 0), 2 => -atOutlet[p.Id], 3 => -byRep[p.Id], _ => 0 };
            var qty = onHand.GetValueOrDefault(p.Id);
            return (Weight: weight, p.SortOrder, Choice: new ProductChoice(p.Id, p.Name, p.Unit, p.Price, qty, isNew, qty <= 0, rank));
        }).OrderBy(x => x.Choice.Rank).ThenBy(x => x.Weight).ThenBy(x => x.SortOrder).ThenBy(x => x.Choice.Name).Select(x => x.Choice).ToList();
    }

    /// <summary>"Như lần trước" (BR-36): số lượng theo phiếu có bán gần nhất tại điểm, chưa hủy, đã vào sổ.</summary>
    public async Task<IReadOnlyDictionary<int, int>> GetUsualQuantitiesAsync(UserScope s, int outletId)
    {
        var last = await LastSoldAsync(s, outletId);
        return last?.Lines ?? new Dictionary<int, int>();
    }

    private sealed record LastSold(DateOnly BusinessDate, Dictionary<int, int> Lines);

    private async Task<LastSold?> LastSoldAsync(UserScope s, int outletId)
    {
        var v = await scope.ByRep(s, db.Visits).AsNoTracking()
            .Where(x => x.OutletId == outletId && x.Result == VisitResult.Sold && x.Status == VisitStatus.Saved && !x.IsCancelled)
            .OrderByDescending(x => x.VisitedAtUtc).ThenByDescending(x => x.Id)
            .Select(x => new { x.BusinessDate, Lines = x.Lines.Select(l => new { l.ProductId, l.Quantity }).ToList() }).FirstOrDefaultAsync();
        return v is null ? null : new(v.BusinessDate, v.Lines.ToDictionary(l => l.ProductId, l => l.Quantity));
    }

    /// <summary>Chip ghi chú (BR-95): câu ghi chú nhanh đang dùng, cộng 5 ghi chú gần nhất của chính chuyên viên, không trùng.</summary>
    public async Task<IReadOnlyList<string>> GetNoteChipsAsync(UserScope s)
    {
        var quick = await db.QuickNotes.AsNoTracking().Where(q => q.IsActive).OrderBy(q => q.SortOrder).ThenBy(q => q.Text).Select(q => q.Text).ToListAsync();
        var recent = await db.Visits.AsNoTracking().Where(v => v.RepId == s.UserId && v.Note != null && v.Note != "")
            .OrderByDescending(v => v.VisitedAtUtc).ThenByDescending(v => v.Id).Select(v => v.Note!).Take(50).ToListAsync();
        var own = recent.Distinct().Where(n => !quick.Contains(n)).Take(OwnNotes);
        return quick.Concat(own).ToList();
    }

    /// <summary>Tìm điểm bán không dấu theo tên, chủ, số điện thoại (BR-92), trong phạm vi chuyên viên.</summary>
    public async Task<IReadOnlyList<Outlet>> SearchAsync(UserScope s, string? query, int take = 20)
    {
        var tokens = TextSearch.Tokens(query);
        if (tokens.Count == 0) return [];
        var q = Open(s).Include(o => o.Commune).AsQueryable();
        foreach (var t in tokens) q = q.Where(o => o.SearchText.Contains(t));
        return await q.OrderBy(o => o.Name).ThenBy(o => o.Id).Take(take).ToListAsync();
    }

    /// <summary>Dữ liệu để mở phiếu đơn tại một điểm bán (F3). Null khi không thấy điểm này trong phạm vi.</summary>
    public async Task<VisitFormModel?> BuildFormAsync(UserScope s, int outletId, double? lat, double? lng)
    {
        var o = await Open(s).Include(x => x.Commune).FirstOrDefaultAsync(x => x.Id == outletId);
        if (o is null) return null;
        var me = await db.Users.AsNoTracking().Where(u => u.Id == s.UserId).Select(u => new { u.FullName, Branch = u.Branch != null ? u.Branch.Name : "" }).SingleAsync();
        var reasons = await db.NoSaleReasons.AsNoTracking().Where(r => r.IsActive).OrderBy(r => r.SortOrder).ThenBy(r => r.Name)
            .Select(r => new ReasonChoice(r.Id, r.Name, r.RequiresNote)).ToListAsync();
        var lastReason = await prefs.GetIntAsync(s.UserId, PrefKeys.LastNoSaleReasonId);
        var distance = PhotoRule.Distance(o, lat, lng);
        var familiar = PhotoRule.IsFamiliar(o.IsVerified, PhotoRule.HasFrontPhoto(o), distance, await settings.GetIntAsync("FamiliarPlaceRadiusMeters", 150));
        var (whenSold, whenNotSold) = PhotoRule.Required(await settings.GetBoolAsync("RequireVisitPhoto", true), familiar, EntryMode.OnSite);

        return new VisitFormModel(o.Id, o.Name, o.OwnerName, o.Phone, string.IsNullOrWhiteSpace(o.Address) ? o.Commune.Name : o.Address,
            o.Latitude is not null && o.Longitude is not null, o.OwnerConsentAtUtc is null, me.FullName, me.Branch,
            await GetProductChoicesAsync(s, o.Id), await GetUsualQuantitiesAsync(s, o.Id), await settings.GetIntListAsync("QuantityChips", [5, 10, 20, 50]),
            reasons, reasons.Any(r => r.Id == lastReason) ? lastReason : null,
            await GetNoteChipsAsync(s), whenSold, whenNotSold, familiar, await EstimateShopStockAsync(s, o.Id), distance is { } d ? (int)Math.Round(d) : null,
            o.Latitude, o.Longitude, o.IsVerified && PhotoRule.HasFrontPhoto(o) && o.Latitude is not null && o.Longitude is not null,
            Lifecycle.LifecycleRules.RequiresReason(o.LifecycleStage));
    }

    /// <summary>Ước hàng còn ở điểm (BR-212) từ phiếu có bán gần nhất; chu kỳ của điểm hoặc DefaultOrderCycleDays. Null khi điểm chưa từng mua.</summary>
    public async Task<ShopStockEstimate?> EstimateShopStockAsync(UserScope s, int outletId)
    {
        var cycle = await Open(s).Where(o => o.Id == outletId).Select(o => new { o.OrderCycleDays }).FirstOrDefaultAsync();
        if (cycle is null || await LastSoldAsync(s, outletId) is not { } last) return null;
        var days = clock.BusinessDate(clock.UtcNow).DayNumber - last.BusinessDate.DayNumber;
        return ShopStockEstimator.Estimate(last.Lines.Values.Sum(), cycle.OrderCycleDays ?? await settings.GetIntAsync("DefaultOrderCycleDays", 14), days);
    }
}
