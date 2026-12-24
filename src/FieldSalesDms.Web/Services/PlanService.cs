using System.Linq.Expressions;
using System.Text.Json;
using FieldSalesDms.Web.Data;
using FieldSalesDms.Web.Domain;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace FieldSalesDms.Web.Services;

/// <summary>Một điểm bán gợi ý khi chọn xã; DaysSinceVisit null là chưa ghé lần nào.</summary>
/// <summary>Hint: việc nên làm khi điểm có trong gợi ý ghé (BR-134).</summary>
public sealed record OutletSuggestion(int OutletId, string Name, string? Address, int? DaysSinceVisit, string? Hint = null);

/// <summary>Một xã chọn được khi lập kế hoạch; InMyArea là xã thuộc khu vực mình đang phụ trách (BR-153, BR-179).</summary>
public sealed record CommuneOption(int Id, string Name, bool InMyArea);

/// <summary>Một ngày của kế hoạch để hiện: loại ngày, tên xã, tên điểm. Ids dùng để so, không hiện.</summary>
public sealed record PlanDayView(PlanDayType DayType, IReadOnlyList<string> Communes, IReadOnlyList<string> Outlets, IReadOnlyList<int> CommuneIds, IReadOnlyList<int> OutletIds)
{
    /// <summary>"Vũ Lễ, Vũ Lăng", "Nhận hàng", "Nghỉ" hoặc "Chưa chọn xã".</summary>
    public string Label => DayType switch
    {
        PlanDayType.Restock => "Nhận hàng",
        PlanDayType.Off => "Nghỉ",
        _ => Communes.Count == 0 ? "Chưa chọn xã" : string.Join(", ", Communes),
    };

    /// <summary>Khác nhau khi đổi loại ngày, bộ xã hoặc bộ điểm (không so tên).</summary>
    public bool SameAs(PlanDayView other) =>
        DayType == other.DayType && CommuneIds.ToHashSet().SetEquals(other.CommuneIds) && OutletIds.ToHashSet().SetEquals(other.OutletIds);
}

/// <summary>Một ngày: bản trình (null khi chưa trình) cạnh bản hiện tại.</summary>
public sealed record DayCompare(DateOnly Date, PlanDayView? Submitted, PlanDayView Current, bool Changed);

/// <summary>Một ô của lưới chuyên viên × ngày. SubmittedLabel có khi ngày đã đổi sau khi trình (nơi đi lúc trình).</summary>
public sealed record GridCell(DateOnly Date, PlanDayType? DayType, string Label, int OutletCount, bool ChangedAfterSubmit, string? SubmittedLabel);

/// <summary>Một dòng lưới: một chuyên viên trong phạm vi, kể cả người chưa lập kế hoạch (PlanId null).</summary>
public sealed record PlanGridRow(Guid RepId, string RepName, string? Phone, string BranchName, int? PlanId, PlanStatus? Status, DateTime? SubmittedAtUtc, bool IsLate, int RevisionNo,
    IReadOnlyList<GridCell> Cells)
{
    /// <summary>Tổng lượt ghé dự kiến trong tuần = số điểm bán đã chọn (BR-135 chỉ hiện tổng, không cảnh báo).</summary>
    public int TotalVisits => Cells.Sum(c => c.OutletCount);
}

/// <summary>Kế hoạch tuần của mọi chuyên viên trong phạm vi (A4), kèm số đếm cho dải ô số.</summary>
public sealed record PlanGrid(DateOnly WeekStart, IReadOnlyList<PlanGridRow> Rows, int SubmittedCount, int LateCount, int NotSubmittedCount, int ChangedDayCount);

/// <summary>Bản trình ban đầu so với bản hiện tại (BR-14), cho Giám sát, Trưởng phòng, Tổng hợp và chính chuyên viên xem.</summary>
public sealed record PlanComparison(int PlanId, Guid RepId, string RepName, PlanStatus Status, DateTime? SubmittedAtUtc, bool IsLate, int RevisionNo, DateTime? LastEditedAtUtc,
    IReadOnlyList<DayCompare> Days);

/// <summary>
/// Kế hoạch tuần (BR-10..15). Chuyên viên tự lập, sửa, trình kế hoạch của chính mình; không có bước duyệt, không có nhận xét (BR-13, BR-220).
/// Quy tắc "ngày nào sửa được" chỉ nằm ở IsEditable, dùng cho cả nháp lẫn đã trình.
/// </summary>
public class PlanService(AppDbContext db, ScopeService scope, SettingService settings, IClock clock, OutletLifecycleService lifecycle) : IRestockScheduleSource
{
    public const string OnlyTwoWeeks = "Chỉ lập được kế hoạch tuần này và tuần sau.";
    public const string PastDay = "Ngày đã qua hoặc là hôm nay, không sửa được nữa.";
    public const string NoSunday = "Chủ nhật không có kế hoạch.";
    public const string CommuneOutOfScope = "Xã/phường này không thuộc tỉnh của phân hiệu.";
    public const string EmptyFieldDay = "Chọn ít nhất một xã/phường, hoặc đánh dấu Nhận hàng / Nghỉ.";
    public const string OutletNotInDay = "Điểm bán này không thuộc xã/phường đã chọn trong ngày.";
    public const string WeekOver = "Tuần này đã qua, không trình được nữa.";
    public const string RepOnly = "Chỉ chuyên viên bán hàng lập kế hoạch tuần.";
    public const string NothingToCopy = "Tuần trước chưa có kế hoạch để chép.";
    public const string AlreadySubmittedCopy = "Kế hoạch đã trình, hãy sửa từng ngày.";

    /// <summary>Nhãn trạng thái trình: Chưa lập, Chưa trình, Đã trình, Trình trễ (không có "Đã duyệt", BR-13).</summary>
    public static string StatusLabel(PlanStatus? status, bool isLate) => status switch
    {
        null => "Chưa lập",
        PlanStatus.Draft => "Chưa trình",
        _ => isLate ? "Trình trễ" : "Đã trình",
    };

    /// <summary>"Chủ nhật 20:30" theo giờ Việt Nam.</summary>
    public static string When(IClock clock, DateTime utc)
    {
        var local = clock.ToLocal(utc);
        return $"{WeekMath.DayName(local.DayOfWeek)} {local:HH:mm}";
    }

    /// <summary>Chỉ ngày sau hôm nay mới sửa được (BR-14), cả khi kế hoạch còn nháp.</summary>
    public static bool IsEditable(DateOnly date, DateOnly today) => date > today;

    /// <summary>Điểm bán còn đáng lên kế hoạch: chưa mất, chưa đóng cửa, chưa lưu trữ.</summary>
    internal static readonly Expression<Func<Outlet, bool>> Plannable = o =>
        o.MergedIntoId == null && o.LifecycleStage != LifecycleStage.Lost && o.LifecycleStage != LifecycleStage.Closed && o.LifecycleStage != LifecycleStage.Archived;

    private DateOnly Today => clock.BusinessDate(clock.UtcNow);

    private static void RequireRep(UserScope s)
    {
        if (!s.IsRep) throw new ForbiddenException(RepOnly);
    }

    private IQueryable<WeeklyPlan> Full() =>
        db.WeeklyPlans.Include(p => p.Days).ThenInclude(d => d.Communes).Include(p => p.Days).ThenInclude(d => d.Outlets);

    /// <summary>Kế hoạch của chính chuyên viên cho tuần weekStart, null nếu chưa lập. Không tạo mới.</summary>
    public Task<WeeklyPlan?> MineAsync(UserScope s, DateOnly weekStart)
    {
        RequireRep(s);
        return Full().AsNoTracking().FirstOrDefaultAsync(p => p.RepId == s.UserId && p.WeekStart == weekStart);
    }

    /// <summary>Kế hoạch của chính chuyên viên; chưa có thì tạo nháp 6 ngày Đi bán trống, chỉ cho tuần này và tuần sau (BR-10).</summary>
    public async Task<ServiceResult<WeeklyPlan>> GetOrCreateMineAsync(UserScope s, DateOnly weekStart)
    {
        RequireRep(s);
        if (await Full().FirstOrDefaultAsync(p => p.RepId == s.UserId && p.WeekStart == weekStart) is { } plan) return ServiceResult<WeeklyPlan>.Success(plan);
        var thisWeek = WeekMath.WeekStartOf(Today);
        if (weekStart != thisWeek && weekStart != thisWeek.AddDays(7)) return ServiceResult<WeeklyPlan>.Fail(OnlyTwoWeeks);

        plan = new WeeklyPlan { RepId = s.UserId, WeekStart = weekStart, Status = PlanStatus.Draft };
        foreach (var d in WeekMath.WorkDays(weekStart)) plan.Days.Add(new PlanDay { Date = d, DayType = PlanDayType.Field, WeeklyPlan = plan });
        db.WeeklyPlans.Add(plan);
        try
        {
            await db.SaveChangesAsync();
        }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            // Hai lượt cùng mở tuần mới: lấy kế hoạch lượt kia vừa tạo
            db.ChangeTracker.Clear();
            plan = await Full().SingleAsync(p => p.RepId == s.UserId && p.WeekStart == weekStart);
        }
        return ServiceResult<WeeklyPlan>.Success(plan);
    }

    /// <summary>Đặt loại ngày và bộ xã (BR-11). Nhận hàng, Nghỉ thì bỏ hết xã và điểm; bỏ xã thì bỏ luôn điểm thuộc xã đó. Null là lưu được.</summary>
    public async Task<string?> SetDayAsync(UserScope s, DateOnly date, PlanDayType type, IReadOnlyCollection<int> communeIds)
    {
        var (plan, day, error) = await EditableDayAsync(s, date);
        if (error is not null) return error;

        var ids = type == PlanDayType.Field ? communeIds.Distinct().ToList() : [];
        if (ids.Count > 0 && await scope.Communes(s).CountAsync(c => ids.Contains(c.Id)) != ids.Count) return CommuneOutOfScope;
        if (type == PlanDayType.Field && ids.Count == 0 && plan!.Status == PlanStatus.Submitted) return EmptyFieldDay;
        if (!Enum.IsDefined(type)) return "Chọn Đi bán, Nhận hàng hoặc Nghỉ.";

        var changed = day!.DayType != type;
        day.DayType = type;
        foreach (var c in day.Communes.Where(c => !ids.Contains(c.CommuneId)).ToList()) { db.PlanDayCommunes.Remove(c); changed = true; }
        foreach (var id in ids.Where(id => day.Communes.All(c => c.CommuneId != id))) { day.Communes.Add(new PlanDayCommune { CommuneId = id, PlanDay = day }); changed = true; }

        var outletIds = day.Outlets.Select(o => o.OutletId).ToList();
        if (outletIds.Count > 0)
        {
            List<int> keep = ids.Count == 0 ? [] : await db.Outlets.Where(o => outletIds.Contains(o.Id) && ids.Contains(o.CommuneId)).Select(o => o.Id).ToListAsync();
            foreach (var o in day.Outlets.Where(o => !keep.Contains(o.OutletId)).ToList()) { db.PlanDayOutlets.Remove(o); changed = true; }
        }
        if (changed) await SaveEditAsync(plan!);
        return null;
    }

    /// <summary>Thêm hoặc bỏ một điểm bán dự kiến của ngày (BR-11, BR-12). Điểm phải là của mình và thuộc một xã đã chọn trong ngày.</summary>
    public async Task<string?> ToggleOutletAsync(UserScope s, DateOnly date, int outletId)
    {
        var (plan, day, error) = await EditableDayAsync(s, date);
        if (error is not null) return error;

        if (day!.Outlets.FirstOrDefault(o => o.OutletId == outletId) is { } existing) db.PlanDayOutlets.Remove(existing);
        else
        {
            var communes = day.Communes.Select(c => c.CommuneId).ToList();
            if (day.DayType != PlanDayType.Field || !await scope.Outlets(s).Where(Plannable).AnyAsync(o => o.Id == outletId && communes.Contains(o.CommuneId)))
                return OutletNotInDay;
            day.Outlets.Add(new PlanDayOutlet { OutletId = outletId, PlanDay = day, Sequence = (day.Outlets.Max(o => (int?)o.Sequence) ?? 0) + 1 });
        }
        await SaveEditAsync(plan!);
        return null;
    }

    /// <summary>
    /// Trình kế hoạch (BR-13): mỗi ngày còn sửa được phải có xã hoặc là Nhận hàng / Nghỉ (BR-11); ngày đã qua không bắt buộc.
    /// Đánh dấu trễ theo hạn PlanSubmitDeadline, chụp bản trình một lần. Đã trình rồi thì không làm gì, không chụp lại (BR-14).
    /// </summary>
    public async Task<string?> SubmitAsync(UserScope s, DateOnly weekStart)
    {
        RequireRep(s);
        var existing = await db.WeeklyPlans.AsNoTracking().Where(p => p.RepId == s.UserId && p.WeekStart == weekStart).Select(p => (PlanStatus?)p.Status).FirstOrDefaultAsync();
        if (existing == PlanStatus.Submitted) return null;
        var today = Today;
        var editable = WeekMath.WorkDays(weekStart).Where(d => IsEditable(d, today)).ToList();
        if (editable.Count == 0) return WeekOver;

        var r = await GetOrCreateMineAsync(s, weekStart);
        if (!r.Ok) return r.Error;
        var plan = r.Value!;
        var missing = plan.Days.Where(d => editable.Contains(d.Date) && d.DayType == PlanDayType.Field && d.Communes.Count == 0)
            .OrderBy(d => d.Date).Select(d => $"{WeekMath.DayLabel(d.Date)} chưa chọn xã/phường").ToList();
        if (missing.Count > 0) return string.Join("; ", missing) + ".";

        var now = clock.UtcNow;
        plan.Status = PlanStatus.Submitted;
        plan.SubmittedAtUtc = now;
        plan.IsLate = now > WeekMath.DeadlineUtc(weekStart, await settings.GetAsync("PlanSubmitDeadline"), clock);
        plan.SubmittedSnapshot = JsonSerializer.Serialize(await SnapshotAsync(plan, now));
        await db.SaveChangesAsync();
        return null;
    }

    /// <summary>
    /// Xã chọn được khi lập kế hoạch: xã thuộc tỉnh, khu vực của phân hiệu (ScopeService), xã trong khu vực mình phụ trách lên đầu, rồi theo tên.
    /// Lọc không dấu trong bộ nhớ (một tỉnh vài trăm xã), tối đa take dòng. Không chặn xã ngoài khu vực (BR-16 chỉ gắn cờ).
    /// </summary>
    public async Task<IReadOnlyList<CommuneOption>> CommuneOptionsAsync(UserScope s, string? query, int take = 30)
    {
        var mine = await scope.SalesAreas(s).Where(a => a.IsActive).SelectMany(a => a.Communes).Select(c => c.CommuneId).ToListAsync();
        var rows = await scope.Communes(s).AsNoTracking().Select(c => new { c.Id, c.Name, c.SearchText }).ToListAsync();
        var words = TextSearch.Fold(query).Split(' ', StringSplitOptions.RemoveEmptyEntries);
        return rows.Where(c => words.All(w => (c.SearchText.Length > 0 ? c.SearchText : TextSearch.Fold(c.Name)).Contains(w)))
            .Select(c => new CommuneOption(c.Id, c.Name, mine.Contains(c.Id)))
            .OrderByDescending(c => c.InMyArea).ThenBy(c => c.Name, StringComparer.Create(new System.Globalization.CultureInfo("vi-VN"), true)).Take(take).ToList();
    }

    /// <summary>Tên các xã theo mã, trong phạm vi người xem.</summary>
    public async Task<IReadOnlyList<CommuneOption>> CommunesByIdAsync(UserScope s, IReadOnlyCollection<int> ids)
    {
        var mine = await scope.SalesAreas(s).Where(a => a.IsActive).SelectMany(a => a.Communes).Select(c => c.CommuneId).ToListAsync();
        var rows = await scope.Communes(s).AsNoTracking().Where(c => ids.Contains(c.Id)).Select(c => new { c.Id, c.Name }).ToListAsync();
        return rows.Select(c => new CommuneOption(c.Id, c.Name, mine.Contains(c.Id))).OrderBy(c => c.Name).ToList();
    }

    /// <summary>
    /// "Chép tuần trước" (BR-12): lấy bản hiện tại của kế hoạch tuần weekStart − 7, ghi đè vào các ngày còn sửa được của kế hoạch nháp.
    /// Bỏ xã ngoài phạm vi và điểm bán không còn của mình, đã mất, đóng cửa, lưu trữ hoặc đã gộp. Trả số ngày đã chép.
    /// </summary>
    public async Task<ServiceResult<int>> CopyPreviousWeekAsync(UserScope s, DateOnly weekStart)
    {
        RequireRep(s);
        var source = await Full().AsNoTracking().FirstOrDefaultAsync(p => p.RepId == s.UserId && p.WeekStart == weekStart.AddDays(-7));
        if (source is null) return ServiceResult<int>.Fail(NothingToCopy);
        var r = await GetOrCreateMineAsync(s, weekStart);
        if (!r.Ok) return ServiceResult<int>.Fail(r.Error!);
        var plan = r.Value!;
        if (plan.Status == PlanStatus.Submitted) return ServiceResult<int>.Fail(AlreadySubmittedCopy);

        var cids = source.Days.SelectMany(d => d.Communes).Select(c => c.CommuneId).Distinct().ToList();
        var oids = source.Days.SelectMany(d => d.Outlets).Select(o => o.OutletId).Distinct().ToList();
        var communes = (await scope.Communes(s).Where(c => cids.Contains(c.Id)).Select(c => c.Id).ToListAsync()).ToHashSet();
        var outlets = await scope.Outlets(s).Where(Plannable).Where(o => oids.Contains(o.Id)).ToDictionaryAsync(o => o.Id, o => o.CommuneId);

        var today = Today;
        var copied = 0;
        foreach (var from in source.Days.OrderBy(d => d.Date))
        {
            var day = plan.Days.SingleOrDefault(d => d.Date == from.Date.AddDays(7));
            if (day is null || !IsEditable(day.Date, today)) continue;
            var keepCommunes = from.DayType == PlanDayType.Field ? from.Communes.Select(c => c.CommuneId).Where(communes.Contains).ToList() : [];
            var keepOutlets = from.Outlets.OrderBy(o => o.Sequence).Select(o => o.OutletId)
                .Where(id => outlets.TryGetValue(id, out var c) && keepCommunes.Contains(c)).ToList();

            day.DayType = from.DayType;
            // Chỉ bỏ dòng thừa, thêm dòng thiếu: xóa rồi thêm lại cùng xã trong một lần lưu dễ vướng khóa duy nhất
            foreach (var c in day.Communes.Where(c => !keepCommunes.Contains(c.CommuneId)).ToList()) db.PlanDayCommunes.Remove(c);
            foreach (var id in keepCommunes.Where(id => day.Communes.All(c => c.CommuneId != id))) day.Communes.Add(new PlanDayCommune { CommuneId = id, PlanDay = day });
            foreach (var o in day.Outlets.Where(o => !keepOutlets.Contains(o.OutletId)).ToList()) db.PlanDayOutlets.Remove(o);
            var seq = 0;
            foreach (var id in keepOutlets)
            {
                if (day.Outlets.FirstOrDefault(o => o.OutletId == id) is { } kept) kept.Sequence = ++seq;
                else day.Outlets.Add(new PlanDayOutlet { OutletId = id, PlanDay = day, Sequence = ++seq });
            }
            copied++;
        }
        await db.SaveChangesAsync();
        return ServiceResult<int>.Success(copied);
    }

    /// <summary>
    /// Gợi ý điểm bán trong một xã cho kế hoạch ngày (BR-12, BR-134): trước hết điểm nên ghé theo vòng đời (Có nguy cơ, đến hạn mua, đến hạn theo hạng,
    /// mới kích hoạt, tiềm năng — OutletLifecycleService.SuggestVisitsAsync), sau đó các điểm còn lại của mình: chưa ghé lần nào lên đầu, rồi lần ghé cũ nhất, rồi theo tên.
    /// </summary>
    public async Task<IReadOnlyList<OutletSuggestion>> SuggestOutletsAsync(UserScope s, int communeId, DateOnly today, int take = 8)
    {
        var ranked = s.IsRep ? await lifecycle.SuggestVisitsAsync(s, s.UserId, today, [communeId], take) : [];
        var rank = ranked.Select((x, i) => (x.OutletId, i)).ToDictionary(x => x.OutletId, x => x.i);
        var hints = ranked.ToDictionary(x => x.OutletId, x => x.ActionText);
        var rankedIds = rank.Keys.ToList();
        var top = await scope.Outlets(s).Where(Plannable).Where(o => rankedIds.Contains(o.Id))
            .Select(o => new { o.Id, o.Name, o.Address, o.LastVisitAtUtc }).AsNoTracking().ToListAsync();
        var rest = await scope.Outlets(s).Where(Plannable).Where(o => o.CommuneId == communeId && !rankedIds.Contains(o.Id))
            .OrderBy(o => o.LastVisitAtUtc != null).ThenBy(o => o.LastVisitAtUtc).ThenBy(o => o.Name).Take(take)
            .Select(o => new { o.Id, o.Name, o.Address, o.LastVisitAtUtc }).AsNoTracking().ToListAsync();
        return top.OrderBy(o => rank[o.Id]).Concat(rest).Take(take).Select(o => new OutletSuggestion(o.Id, o.Name, o.Address,
            o.LastVisitAtUtc is { } v ? today.DayNumber - clock.BusinessDate(v).DayNumber : null, hints.GetValueOrDefault(o.Id))).ToList();
    }

    /// <summary>So bản trình với bản hiện tại của một kế hoạch trong phạm vi người xem (BR-14, BR-53). Ngoài phạm vi thì null như không tồn tại.</summary>
    public async Task<PlanComparison?> CompareAsync(UserScope s, int planId)
    {
        var plan = await scope.ByRep(s, Full().AsNoTracking()).FirstOrDefaultAsync(p => p.Id == planId);
        if (plan is null) return null;
        var repName = await db.Users.Where(u => u.Id == plan.RepId).Select(u => u.FullName).SingleAsync();
        var (communes, outlets) = await NamesAsync(plan.Days);
        return new(plan.Id, plan.RepId, repName, plan.Status, plan.SubmittedAtUtc, plan.IsLate, plan.RevisionNo, plan.LastEditedAtUtc, Compare(plan, communes, outlets));
    }

    /// <summary>
    /// Lưới chuyên viên × Thứ Hai..Thứ Bảy (A4, BR-15): mọi chuyên viên trong phạm vi người xem (BR-53), kể cả người chưa lập;
    /// một truy vấn lấy kế hoạch, ngày, xã, điểm của cả tuần rồi so với bản trình trong bộ nhớ.
    /// </summary>
    public async Task<PlanGrid> GetWeekGridAsync(UserScope s, DateOnly weekStart, int? branchId = null)
    {
        var reps = scope.Reps(s);
        if (branchId is { } b) reps = reps.Where(u => u.BranchId == b);
        var people = await reps.AsNoTracking().Select(u => new { u.Id, u.FullName, u.PhoneNumber, Branch = u.Branch != null ? u.Branch.Name : "" }).ToListAsync();
        var ids = people.Select(p => p.Id).ToList();
        var plans = await Full().AsNoTracking().AsSplitQuery().Where(p => p.WeekStart == weekStart && ids.Contains(p.RepId)).ToDictionaryAsync(p => p.RepId);
        var (communes, outlets) = await NamesAsync(plans.Values.SelectMany(p => p.Days));

        var rows = people.Select(u =>
        {
            if (!plans.TryGetValue(u.Id, out var plan))
                return new PlanGridRow(u.Id, u.FullName, u.PhoneNumber, u.Branch, null, null, null, false, 0,
                    WeekMath.WorkDays(weekStart).Select(d => new GridCell(d, null, "", 0, false, null)).ToList());
            var cells = Compare(plan, communes, outlets).Select(d => new GridCell(d.Date, d.Current.DayType, d.Current.Label, d.Current.Outlets.Count, d.Changed,
                d.Changed ? d.Submitted!.Label : null)).ToList();
            return new PlanGridRow(u.Id, u.FullName, u.PhoneNumber, u.Branch, plan.Id, plan.Status, plan.SubmittedAtUtc, plan.IsLate, plan.RevisionNo, cells);
        }).OrderBy(r => r.BranchName).ThenBy(r => r.RepName).ThenBy(r => r.RepId).ToList();

        return new(weekStart, rows, rows.Count(r => r.Status == PlanStatus.Submitted), rows.Count(r => r.Status == PlanStatus.Submitted && r.IsLate),
            rows.Count(r => r.Status != PlanStatus.Submitted), rows.Sum(r => r.Cells.Count(c => c.ChangedAfterSubmit)));
    }

    /// <summary>Từng ngày T2–T7: bản trình đọc từ SubmittedSnapshot, bản hiện tại từ các dòng PlanDay*.</summary>
    internal static IReadOnlyList<DayCompare> Compare(WeeklyPlan plan, IReadOnlyDictionary<int, string> communes, IReadOnlyDictionary<int, string> outlets)
    {
        var snap = plan.SubmittedSnapshot is { } json ? JsonSerializer.Deserialize<PlanSnapshot>(json) : null;
        return WeekMath.WorkDays(plan.WeekStart).Select(date =>
        {
            var day = plan.Days.FirstOrDefault(d => d.Date == date);
            var current = day is null ? new PlanDayView(PlanDayType.Field, [], [], [], []) : View(day, communes, outlets);
            var sd = snap?.Days.FirstOrDefault(d => d.Date == date);
            var submitted = sd is null ? null : new PlanDayView(sd.DayType, sd.CommuneNames, sd.OutletNames, sd.CommuneIds, sd.OutletIds);
            return new DayCompare(date, submitted, current, submitted is not null && !submitted.SameAs(current));
        }).ToList();
    }

    private static PlanDayView View(PlanDay d, IReadOnlyDictionary<int, string> communes, IReadOnlyDictionary<int, string> outlets)
    {
        var c = d.Communes.Select(x => x.CommuneId).OrderBy(id => communes.GetValueOrDefault(id)).ToList();
        var o = d.Outlets.OrderBy(x => x.Sequence).Select(x => x.OutletId).ToList();
        return new(d.DayType, c.Select(id => communes.GetValueOrDefault(id, "")).ToList(), o.Select(id => outlets.GetValueOrDefault(id, "")).ToList(), c, o);
    }

    // Các hàm dưới cho bước sau (M4 phiếu đơn, M6 KPI, M7 hồ sơ). Đầu vào repId đã được tầng trên kiểm phạm vi,
    // nên không lọc lại theo người đang đăng nhập; job đêm cũng gọi được.

    /// <summary>Kế hoạch (kèm ngày, xã, điểm) của chuyên viên cho tuần weekStart, null nếu chưa lập. Cho nhắc "Chưa trình kế hoạch tuần" (M7) và K10 (M6).</summary>
    public Task<WeeklyPlan?> FindAsync(Guid repId, DateOnly weekStart) =>
        Full().AsNoTracking().FirstOrDefaultAsync(p => p.RepId == repId && p.WeekStart == weekStart);

    private IQueryable<PlanDay> DayOf(Guid repId, DateOnly date) => db.PlanDays.Where(d => d.WeeklyPlan.RepId == repId && d.Date == date);

    /// <summary>Xã đã lên kế hoạch cho ngày date (BR-16 cờ ngoài kế hoạch, BR-17). Ngày Nhận hàng, Nghỉ hoặc chưa có kế hoạch thì rỗng.</summary>
    public async Task<IReadOnlyList<int>> PlannedCommuneIdsAsync(Guid repId, DateOnly date) =>
        await DayOf(repId, date).SelectMany(d => d.Communes).Select(c => c.CommuneId).ToListAsync();

    /// <summary>Điểm bán dự kiến của ngày date theo thứ tự đã chọn (màn Hôm nay, M4).</summary>
    public async Task<IReadOnlyList<int>> PlannedOutletIdsAsync(Guid repId, DateOnly date) =>
        await DayOf(repId, date).SelectMany(d => d.Outlets).OrderBy(o => o.Sequence).Select(o => o.OutletId).ToListAsync();

    /// <summary>Loại ngày (BR-115 ngày Nghỉ, BR-125 lịch tháng), null nếu ngày đó chưa có kế hoạch.</summary>
    public async Task<PlanDayType?> DayTypeAsync(Guid repId, DateOnly date) =>
        await DayOf(repId, date).Select(d => (PlanDayType?)d.DayType).FirstOrDefaultAsync();

    /// <summary>Ngày Nhận hàng đầu tiên sau after trong kế hoạch của chuyên viên, nháp hay đã trình đều tính (BR-211).</summary>
    public async Task<DateOnly?> NextRestockDateAsync(Guid repId, DateOnly after) =>
        await db.PlanDays.Where(d => d.WeeklyPlan.RepId == repId && d.Date > after && d.DayType == PlanDayType.Restock)
            .OrderBy(d => d.Date).Select(d => (DateOnly?)d.Date).FirstOrDefaultAsync();

    private async Task<PlanSnapshot> SnapshotAsync(WeeklyPlan plan, DateTime submittedAtUtc)
    {
        var (communes, outlets) = await NamesAsync(plan.Days);
        return new(plan.WeekStart, submittedAtUtc, plan.Days.OrderBy(d => d.Date).Select(d =>
        {
            var c = d.Communes.Select(x => x.CommuneId).OrderBy(id => communes.GetValueOrDefault(id)).ToArray();
            var o = d.Outlets.OrderBy(x => x.Sequence).Select(x => x.OutletId).ToArray();
            return new PlanSnapshotDay(d.Date, d.DayType, c, c.Select(id => communes.GetValueOrDefault(id, "")).ToArray(), o, o.Select(id => outlets.GetValueOrDefault(id, "")).ToArray());
        }).ToList());
    }

    /// <summary>Tên xã và tên điểm bán của các ngày, một lần truy vấn mỗi loại.</summary>
    private async Task<(Dictionary<int, string> Communes, Dictionary<int, string> Outlets)> NamesAsync(IEnumerable<PlanDay> days)
    {
        var list = days.ToList();
        var cids = list.SelectMany(d => d.Communes).Select(c => c.CommuneId).Distinct().ToList();
        var oids = list.SelectMany(d => d.Outlets).Select(o => o.OutletId).Distinct().ToList();
        return (await db.Communes.AsNoTracking().Where(c => cids.Contains(c.Id)).ToDictionaryAsync(c => c.Id, c => c.Name),
            await db.Outlets.AsNoTracking().Where(o => oids.Contains(o.Id)).ToDictionaryAsync(o => o.Id, o => o.Name));
    }

    /// <summary>Ngày của kế hoạch mình còn sửa được (tạo kế hoạch nếu chưa có), hoặc câu báo lỗi.</summary>
    private async Task<(WeeklyPlan? Plan, PlanDay? Day, string? Error)> EditableDayAsync(UserScope s, DateOnly date)
    {
        RequireRep(s);
        if (date.DayOfWeek == DayOfWeek.Sunday) return (null, null, NoSunday);
        if (!IsEditable(date, Today)) return (null, null, PastDay);
        var r = await GetOrCreateMineAsync(s, WeekMath.WeekStartOf(date));
        if (!r.Ok) return (null, null, r.Error);
        return (r.Value, r.Value!.Days.Single(d => d.Date == date), null);
    }

    /// <summary>Sửa sau khi trình: tăng số lần sửa, ghi giờ sửa; nhật ký sửa đổi tự ghi từng dòng (BR-14).</summary>
    private async Task SaveEditAsync(WeeklyPlan plan)
    {
        if (plan.Status == PlanStatus.Submitted)
        {
            plan.RevisionNo++;
            plan.LastEditedAtUtc = clock.UtcNow;
        }
        await db.SaveChangesAsync();
    }
}
