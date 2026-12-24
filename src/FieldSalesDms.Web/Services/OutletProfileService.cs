using System.Text.Json;
using FieldSalesDms.Web.Data;
using FieldSalesDms.Web.Domain;
using FieldSalesDms.Web.Services.Lifecycle;
using Microsoft.EntityFrameworkCore;

namespace FieldSalesDms.Web.Services;

public enum OutletSort { Revenue, Name, LastSale, NextSale, Health }

/// <summary>Bộ lọc danh sách vòng đời (A27). HealthBand: 0 Sắp mất (&lt; 40), 1 Cần chú ý (40–69), 2 Ổn định (≥ 70). Tên trùng tham số trên địa chỉ trang.</summary>
public sealed record OutletListFilter(LifecycleStage? Stage = null, OutletTier? Tier = null, Guid? RepId = null, int? SalesAreaId = null, int? HealthBand = null,
    string? Q = null, OutletSort Sort = OutletSort.Revenue, int P = 1);

public sealed record OutletListRow(int Id, string Code, string Name, string? Phone, string Commune, string? RepName, LifecycleStage Stage, OutletTier Tier,
    int? Health, int? CycleDays, DateOnly? NextExpectedSale, DateTime? LastSaleAtUtc, decimal Revenue90d, bool IsVerified, double? Lat, double? Lng);

public sealed record OutletContact(int Id, string Code, string Name, OutletType Type, string? OwnerName, string? Phone, string? SecondaryPhone, string? Address,
    string Commune, string Province, double? Lat, double? Lng, Guid? FrontPhotoId, string? FrontPhotoPath, string? LicenseNo, DateOnly? LicenseExpiry,
    Guid? RepId, string? RepName, bool IsVerified, DateTime CreatedAtUtc, string? ClosedReason, DateTime? ClosedAtUtc);

public sealed record StageHistoryRow(DateTime AtUtc, LifecycleStage From, LifecycleStage To, string? By, string? Reason);

/// <summary>Chu kỳ mua (BR-130, 183): CycleDays, NextExpectedSale null khi chưa đủ 3 ngày mua. DaysLate &gt; 0 khi quá ngày dự kiến.</summary>
public sealed record CycleView(int? CycleDays, Regularity? Regularity, DateOnly? NextExpectedSale, DateTime? LastSaleAtUtc, int? DaysLate, int? DaysSinceSale);

public sealed record HabitShare(string Product, decimal Pct);
public sealed record HabitQty(string Product, int Qty, string Unit);
public sealed record HabitView(IReadOnlyList<HabitShare> ProductMix, IReadOnlyList<HabitQty> Usual, decimal? AvgOrderValue, DayOfWeek? PreferredWeekday,
    Daypart? PreferredDaypart, decimal? SuccessRate90d, decimal? Trend90dPct, DateTime ComputedAtUtc);

public sealed record SignalView(HabitSignalKind Kind, string Text, DateOnly OpenedOn, bool Negative);
public sealed record ProfileVisit(int Id, DateTime VisitedAtUtc, string RepName, bool Sold, decimal Amount, string Lines, string? Reason, string? Note, Guid? PhotoId, bool IsCancelled);
public sealed record FeedbackRow(DateOnly Date, string Product, string Feedback, string RepName);
public sealed record EditRow(DateTime AtUtc, string? By, string What, string? Reason);

public sealed record OutletProfile(OutletContact Contact, LifecycleStage Stage, DateTime? StageChangedAtUtc, IReadOnlyList<StageHistoryRow> StageHistory,
    HealthBreakdown? Health, CycleView Cycle, HabitView? Habit, IReadOnlyList<SignalView> OpenSignals, OutletLabels Labels, OutletTier Tier, decimal Revenue90d,
    IReadOnlyList<decimal> Revenue13Weeks, IReadOnlyList<ProfileVisit> Visits, IReadOnlyList<FeedbackRow> NewProductFeedback, IReadOnlyList<EditRow> EditHistory,
    bool SuggestArchive);

/// <summary>
/// Hồ sơ điểm bán 360° (A27, BR-140): phễu vòng đời, danh sách lọc theo giai đoạn, hạng, độ ổn định, và trang chi tiết gộp mọi thông tin.
/// Không có "RFM", không có điểm 1–5 (BR-141); "sức khỏe" hiện là "Độ ổn định mua hàng".
/// </summary>
public class OutletProfileService(AppDbContext db, ScopeService scope, IClock clock, SettingService settings, OutletLifecycleService lifecycle)
{
    public static readonly LifecycleStage[] FunnelStages =
        [LifecycleStage.Prospect, LifecycleStage.New, LifecycleStage.Active, LifecycleStage.AtRisk, LifecycleStage.Dormant, LifecycleStage.Lost];

    /// <summary>Chữ và lớp màu theo độ ổn định (A2 chú giải): ≥ 70 Ổn định, 40–69 Cần chú ý, &lt; 40 Sắp mất.</summary>
    public static (string Text, string Css) HealthBand(int? h) => h switch
    {
        null => ("Chưa có đơn", ""),
        >= 70 => ("Ổn định", "ok"),
        >= 40 => ("Cần chú ý", "warn"),
        _ => ("Sắp mất", "bad"),
    };

    public static readonly string[] HealthBandNames = ["Sắp mất", "Cần chú ý", "Ổn định"];

    public static string SignalText(HabitSignalKind k, string? product) => k switch
    {
        HabitSignalKind.CycleStretch => "Lâu hơn chu kỳ mua thường lệ",
        HabitSignalKind.QtyDrop => "Lượng lấy giảm" + (product is null ? "" : $" ({product})"),
        HabitSignalKind.ProductDropped => $"Ngừng lấy {product ?? "một sản phẩm"}",
        HabitSignalKind.ProductAdded => $"Bắt đầu lấy {product ?? "sản phẩm mới"}",
        HabitSignalKind.NoSaleStreak => "Nhiều lần ghé liền không bán",
        _ => "Nhắc tới hàng của hãng khác",
    };

    public static string Weekday(DayOfWeek d) => d == DayOfWeek.Sunday ? "Chủ nhật" : "Thứ " + ((int)d + 1);
    public static string DaypartText(Daypart p) => p switch { Daypart.Morning => "buổi sáng", Daypart.Midday => "buổi trưa", _ => "buổi chiều" };

    private IQueryable<Outlet> Filter(UserScope s, OutletListFilter f, bool withStage)
    {
        var q = scope.Outlets(s).AsNoTracking();
        foreach (var t in TextSearch.Tokens(f.Q)) q = q.Where(o => o.SearchText.Contains(t));
        if (f.Tier is { } tier) q = q.Where(o => o.Tier == tier);
        if (f.RepId is { } r) q = q.Where(o => o.AssignedRepId == r);
        if (f.SalesAreaId is { } a) q = q.Where(o => db.SalesAreaCommunes.Any(c => c.CommuneId == o.CommuneId && c.SalesAreaId == a));
        q = f.HealthBand switch
        {
            0 => q.Where(o => o.HealthScore != null && o.HealthScore < 40),
            1 => q.Where(o => o.HealthScore >= 40 && o.HealthScore < 70),
            2 => q.Where(o => o.HealthScore >= 70),
            _ => q,
        };
        if (!withStage) return q;
        return f.Stage is { } st ? q.Where(o => o.LifecycleStage == st)
            : q.Where(o => o.LifecycleStage != LifecycleStage.Closed && o.LifecycleStage != LifecycleStage.Archived);
    }

    /// <summary>Số điểm theo giai đoạn (mọi giai đoạn, kể cả Đóng cửa, Lưu trữ), theo các điều kiện lọc còn lại. Điểm đã gộp không tính.</summary>
    public async Task<IReadOnlyDictionary<LifecycleStage, int>> FunnelAsync(UserScope s, OutletListFilter f)
    {
        var counts = await Filter(s, f, false).GroupBy(o => o.LifecycleStage).Select(g => new { g.Key, N = g.Count() }).ToDictionaryAsync(x => x.Key, x => x.N);
        return Enum.GetValues<LifecycleStage>().ToDictionary(st => st, st => counts.GetValueOrDefault(st));
    }

    public async Task<PagedList<OutletListRow>> ListAsync(UserScope s, OutletListFilter f, int pageSize = 25)
    {
        var q = Filter(s, f, true);
        IOrderedQueryable<Outlet> sorted = f.Sort switch
        {
            OutletSort.Name => q.OrderBy(o => o.Name),
            OutletSort.LastSale => q.OrderByDescending(o => o.LastSaleAtUtc.HasValue).ThenByDescending(o => o.LastSaleAtUtc),
            OutletSort.NextSale => q.OrderBy(o => o.NextExpectedSaleAt == null).ThenBy(o => o.NextExpectedSaleAt),
            OutletSort.Health => q.OrderBy(o => o.HealthScore == null).ThenBy(o => o.HealthScore),
            _ => q.OrderByDescending(o => o.Revenue90d),
        };
        return await sorted.ThenBy(o => o.Id).Select(o => new OutletListRow(o.Id, o.Code, o.Name, o.Phone, o.Commune.Name, o.AssignedRep!.FullName, o.LifecycleStage, o.Tier,
            o.HealthScore, o.OrderCycleDays, o.NextExpectedSaleAt, o.LastSaleAtUtc, o.Revenue90d, o.IsVerified, o.Latitude, o.Longitude)).ToPagedAsync(f.P, pageSize);
    }

    /// <summary>Hồ sơ đầy đủ; null khi không có hoặc ngoài phạm vi (BR-53).</summary>
    public async Task<OutletProfile?> GetAsync(UserScope s, int outletId)
    {
        var o = await scope.Outlets(s).AsNoTracking().Where(x => x.Id == outletId).Select(x => new
        {
            Outlet = x, Commune = x.Commune.Name, Province = x.Commune.Province.Name, Rep = x.AssignedRep!.FullName,
        }).FirstOrDefaultAsync();
        if (o is null) return null;
        var x = o.Outlet;
        var today = clock.BusinessDate(clock.UtcNow);
        var contact = new OutletContact(x.Id, x.Code, x.Name, x.Type, x.OwnerName, x.Phone, x.SecondaryPhone, x.Address, o.Commune, o.Province, x.Latitude, x.Longitude,
            x.FrontPhotoId, x.FrontPhotoPath, x.RetailLicenseNo, x.RetailLicenseExpiry, x.AssignedRepId, o.Rep, x.IsVerified, x.CreatedAtUtc, x.ClosedReason, x.ClosedAtUtc);

        var products = await db.Products.AsNoTracking().ToListAsync();
        var names = products.ToDictionary(p => p.Id, p => p.Name);
        var users = new Dictionary<Guid, string>();

        var history = await db.OutletStageHistories.AsNoTracking().Where(h => h.OutletId == outletId).OrderByDescending(h => h.ChangedAtUtc).ThenByDescending(h => h.Id)
            .Select(h => new { h.ChangedAtUtc, h.FromStage, h.ToStage, h.ChangedById, h.Reason }).ToListAsync();
        var audits = await db.AuditLogs.AsNoTracking().Where(a => a.Entity == nameof(Outlet) && a.Key == x.Code)
            .OrderByDescending(a => a.AtUtc).ThenByDescending(a => a.Id).Take(30).ToListAsync();
        var requests = await db.OutletChangeRequests.AsNoTracking().Where(r => r.OutletId == outletId && r.Status != ChangeRequestStatus.Pending)
            .OrderByDescending(r => r.ReviewedAtUtc).Take(20).ToListAsync();
        var visits = await db.Visits.AsNoTracking().Where(v => v.OutletId == outletId).OrderByDescending(v => v.VisitedAtUtc).ThenByDescending(v => v.Id).Take(20)
            .Select(v => new
            {
                v.Id, v.VisitedAtUtc, v.RepId, Sold = v.Result == VisitResult.Sold, v.TotalAmount, Reason = v.NoSaleReason != null ? v.NoSaleReason.Name : null, v.Note, v.PhotoId,
                v.IsCancelled, Lines = v.Lines.Select(l => new { l.ProductId, l.Quantity }).ToList(),
            }).ToListAsync();
        var feedback = await db.VisitFeedback.AsNoTracking().Where(f => f.Visit.OutletId == outletId && !f.Visit.IsCancelled)
            .OrderByDescending(f => f.Visit.VisitedAtUtc).Take(20)
            .Select(f => new { f.Visit.BusinessDate, f.ProductId, f.Feedback, f.Visit.RepId }).ToListAsync();

        var userIds = history.Select(h => h.ChangedById).Concat(audits.Select(a => a.UserId)).Concat(requests.SelectMany(r => new Guid?[] { r.RequestedById, r.ReviewedById }))
            .Concat(visits.Select(v => (Guid?)v.RepId)).Concat(feedback.Select(f => (Guid?)f.RepId)).OfType<Guid>().Distinct().ToList();
        foreach (var u in await db.Users.AsNoTracking().Where(u => userIds.Contains(u.Id)).Select(u => new { u.Id, u.FullName }).ToListAsync()) users[u.Id] = u.FullName;
        string? Who(Guid? id) => id is { } g ? users.GetValueOrDefault(g) : null;

        var stageHistory = history.Select(h => new StageHistoryRow(h.ChangedAtUtc, h.FromStage, h.ToStage, h.ChangedById is null ? null : Who(h.ChangedById) ?? "", h.Reason)).ToList();

        var edits = audits.Select(a => new EditRow(a.AtUtc, Who(a.UserId), AuditLabels.Describe(a, users), a.Reason))
            .Concat(requests.Select(r => new EditRow(r.ReviewedAtUtc ?? r.RequestedAtUtc, Who(r.ReviewedById),
                (r.Kind == ChangeRequestKind.Close ? "Báo đóng cửa" : "Đề xuất sửa") + $" của {Who(r.RequestedById)}: " + (r.Status == ChangeRequestStatus.Approved ? "đã duyệt" : "không đồng ý"),
                r.ReviewNote)))
            .OrderByDescending(e => e.AtUtc).Take(30).ToList();

        var visitRows = visits.Select(v => new ProfileVisit(v.Id, v.VisitedAtUtc, Who(v.RepId) ?? "", v.Sold, v.TotalAmount,
            string.Join(", ", v.Lines.GroupBy(l => l.ProductId).Select(g => $"{names.GetValueOrDefault(g.Key, "")} {g.Sum(l => l.Quantity)}")),
            v.Reason, v.Note, v.PhotoId, v.IsCancelled)).ToList();
        var feedbackRows = feedback.Select(f => new FeedbackRow(f.BusinessDate, names.GetValueOrDefault(f.ProductId, ""), Pages.Admin.Products.IndexModel.FeedbackLabel(f.Feedback), Who(f.RepId) ?? "")).ToList();

        var habitRow = await db.OutletHabits.AsNoTracking().FirstOrDefaultAsync(h => h.OutletId == outletId);
        var units = products.ToDictionary(p => p.Id, p => p.Unit ?? "bao");
        HabitView? habit = habitRow is null ? null : new HabitView(
            ParseList(habitRow.ProductMix, "pct").Select(m => new HabitShare(names.GetValueOrDefault(m.ProductId, ""), m.Value)).Where(m => m.Product != "").OrderByDescending(m => m.Pct).ToList(),
            ParseList(habitRow.UsualQuantities, "qty").Select(m => new HabitQty(names.GetValueOrDefault(m.ProductId, ""), (int)m.Value, units.GetValueOrDefault(m.ProductId, "bao"))).Where(m => m.Product != "").ToList(),
            habitRow.AvgOrderValue, habitRow.PreferredWeekday, habitRow.PreferredDaypart, habitRow.SuccessRate90d, habitRow.Trend90dPct, habitRow.ComputedAtUtc);

        var signals = (await db.HabitSignals.AsNoTracking().Where(h => h.OutletId == outletId && h.ClosedOn == null).OrderByDescending(h => h.OpenedOn).ToListAsync())
            .Select(h => new SignalView(h.Kind, SignalText(h.Kind, h.ProductId is { } pid ? names.GetValueOrDefault(pid) : null), h.OpenedOn, HabitSignalDetector.IsNegative(h.Kind))).ToList();

        var explain = await lifecycle.ExplainAsync(outletId, today);
        var lastSale = x.LastSaleAtUtc is { } ls ? clock.BusinessDate(ls) : (DateOnly?)null;
        int? daysLate = x.NextExpectedSaleAt is { } next && next < today ? today.DayNumber - next.DayNumber : null;
        var cycle = new CycleView(x.OrderCycleDays, x.Regularity, x.NextExpectedSaleAt, x.LastSaleAtUtc, daysLate, lastSale is { } d ? today.DayNumber - d.DayNumber : null);

        var newDays = await settings.GetIntAsync("NewProductDays", LifecycleSettings.Default.NewProductDays);
        var anyNew = products.Any(p => ProductRules.IsNew(p, today, newDays));
        var labels = OutletLabelRules.Compute(new LabelInput(clock.BusinessDate(x.CreatedAtUtc), x.LastVisitAtUtc is { } lv ? clock.BusinessDate(lv) : null, x.LifecycleStage,
            x.RetailLicenseNo, x.RetailLicenseExpiry, x.IsVerified, x.HasCurrentNewProduct, anyNew, x.ComebackUntil), today,
            await settings.GetIntAsync("NewOutletDays", 30), await settings.GetIntAsync("StaleOutletDays", 30));

        return new OutletProfile(contact, x.LifecycleStage, x.StageChangedAtUtc, stageHistory, explain?.Health, cycle, habit, signals, labels, x.Tier, x.Revenue90d,
            await WeeklyRevenueAsync(outletId, today, 13), visitRows, feedbackRows, edits,
            x.LifecycleStage == LifecycleStage.Prospect && x.ArchiveSuggestedOn is not null);
    }

    /// <summary>Doanh thu từng tuần (thứ Hai – Chủ nhật) của weeks tuần gần nhất, cũ trước, tuần cuối là tuần chứa today. Chỉ phiếu bán đã vào sổ, chưa hủy.</summary>
    public async Task<IReadOnlyList<decimal>> WeeklyRevenueAsync(int outletId, DateOnly today, int weeks)
    {
        var start = WeekMath.WeekStartOf(today).AddDays(-7 * (weeks - 1));
        var rows = await db.Visits.AsNoTracking()
            .Where(v => v.OutletId == outletId && !v.IsCancelled && v.Status == VisitStatus.Saved && v.Result == VisitResult.Sold && v.BusinessDate >= start && v.BusinessDate <= today)
            .GroupBy(v => v.BusinessDate).Select(g => new { g.Key, Sum = g.Sum(v => v.TotalAmount) }).ToListAsync();
        var result = new decimal[weeks];
        foreach (var r in rows) result[(r.Key.DayNumber - start.DayNumber) / 7] += r.Sum;
        return result;
    }

    private static List<(int ProductId, decimal Value)> ParseList(string json, string valueName)
    {
        var list = new List<(int, decimal)>();
        try
        {
            using var doc = JsonDocument.Parse(json);
            if (doc.RootElement.ValueKind != JsonValueKind.Array) return list;
            foreach (var e in doc.RootElement.EnumerateArray())
                if (e.TryGetProperty("productId", out var id) && e.TryGetProperty(valueName, out var v) && id.TryGetInt32(out var pid) && v.TryGetDecimal(out var val))
                    list.Add((pid, val));
        }
        catch (JsonException) { }
        return list;
    }
}
