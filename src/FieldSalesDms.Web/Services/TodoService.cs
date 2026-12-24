using FieldSalesDms.Web.Data;
using FieldSalesDms.Web.Domain;
using Microsoft.EntityFrameworkCore;

namespace FieldSalesDms.Web.Services;

/// <summary>
/// Loại việc trên trang chủ Giám sát. Không có "chuyên viên quá tải" (BR-135 đã bỏ theo BR-220: không đo năng lực từng người).
/// </summary>
public enum TodoKind { AtRiskOutlets, UnverifiedOutlets, PendingChangeRequests, PendingClosures, ArchiveSuggestions, PlansNotSubmitted, AreasWithoutPrimary, UnreadRequiredNotices, OverdueSupplements }

/// <summary>Một dòng trong thẻ việc. OutletId có thì trang hiện nút nhanh (mở hồ sơ, xác minh).</summary>
public record TodoItem(string Title, string Detail, string Href, int? OutletId = null, bool Overdue = false)
{
    /// <summary>Có thì trang vẽ thẻ ảnh (điểm sắp mất, điểm chờ xác minh).</summary>
    public TodoShop? Shop { get; init; }
}

/// <summary>Phần hình của thẻ điểm bán. Twin: điểm đã có nghi trùng với điểm mới.</summary>
public record TodoShop(Guid? PhotoId, string? PhotoPath, string? Rep, int? CycleDays = null, int? DaysSinceSale = null, DuplicateCandidate? Twin = null);

/// <summary>Kế hoạch của tuần đang tới hạn trình: mỗi người mấy lượt ghé, null là chưa trình.</summary>
public record WeekPlans(DateOnly Week, IReadOnlyList<(string Rep, int? Visits)> Rows)
{
    public string Href => $"/admin/ke-hoach?tuan={Week:yyyy-MM-dd}";
}

/// <summary>Một thẻ việc: tổng số, tối đa 5 dòng đầu, đường dẫn tới danh sách đầy đủ.</summary>
public record TodoGroup(TodoKind Kind, string Title, int Count, IReadOnlyList<TodoItem> Top, string Href);

/// <summary>
/// "Việc cần làm hôm nay" của Giám sát (navigation.md): gom việc tồn trong phạm vi người đang đăng nhập (ScopeService).
/// Chỉ đọc, không giao việc cho từng người (BR-219).
/// </summary>
public class TodoService(AppDbContext db, ScopeService scope, SettingService settings, IClock clock,
    OutletLifecycleService lifecycle, OutletVerificationService verify, AnnouncementService notices)
{
    public const int TopCount = 5;

    public static readonly IReadOnlyDictionary<TodoKind, string> Titles = new Dictionary<TodoKind, string>
    {
        [TodoKind.AtRiskOutlets] = "Điểm có nguy cơ mất",
        [TodoKind.UnverifiedOutlets] = "Điểm mới chờ xác minh",
        [TodoKind.PendingChangeRequests] = "Đề xuất sửa thông tin",
        [TodoKind.PendingClosures] = "Báo đóng cửa chờ xác nhận",
        [TodoKind.ArchiveSuggestions] = "Nên lưu trữ",
        [TodoKind.PlansNotSubmitted] = "Kế hoạch tuần chưa trình",
        [TodoKind.AreasWithoutPrimary] = "Khu vực chưa có người phụ trách chính",
        [TodoKind.UnreadRequiredNotices] = "Thông báo bắt buộc còn người chưa xác nhận",
        [TodoKind.OverdueSupplements] = "Yêu cầu bổ sung quá hạn",
    };

    /// <summary>Việc của phân hiệu chọn sẵn: Giám sát được giao một phân hiệu thì phân hiệu đó, không thì cả phòng (BR-51).</summary>
    public async Task<IReadOnlyList<TodoGroup>> ForSupervisorAsync() => await ForSupervisorAsync((await scope.CurrentAsync()).DefaultBranchId);

    /// <summary>Các thẻ có việc (Count &gt; 0), theo thứ tự TodoKind; branchId null là cả phòng.</summary>
    public async Task<IReadOnlyList<TodoGroup>> ForSupervisorAsync(int? branchId)
    {
        var s = (await scope.CurrentAsync()).OnlyBranch(branchId);
        var groups = new List<TodoGroup>
        {
            await AtRiskAsync(s),
            await ArchiveSuggestionsAsync(s),
            await PlansNotSubmittedAsync(s),
            await AreasWithoutPrimaryAsync(s),
        };
        if (s.Can(Perm.OutletsVerify))
        {
            groups.Add(await UnverifiedAsync(s));
            groups.Add(await ChangeRequestsAsync(s));
            groups.Add(await ClosuresAsync(s));
        }
        if (s.Can(Perm.AnnouncementsSend) || s.Can(Perm.ReportsView)) groups.Add(await NoticesAsync(s));
        groups.Add(await OverdueSupplementsAsync(s));
        return groups.Where(g => g.Count > 0).OrderBy(g => g.Kind).ToList();
    }

    /// <summary>Tổng số việc (để số đỏ trên menu ở M6).</summary>
    public async Task<int> CountAsync() => (await ForSupervisorAsync()).Sum(g => g.Count);

    private static TodoGroup Group(TodoKind kind, int count, IEnumerable<TodoItem> items, string href) => new(kind, Titles[kind], count, items.Take(TopCount).ToList(), href);

    private async Task<TodoGroup> AtRiskAsync(UserScope s)
    {
        var today = clock.BusinessDate(clock.UtcNow);
        var q = scope.Outlets(s).AsNoTracking().Where(o => o.LifecycleStage == LifecycleStage.AtRisk || o.LifecycleStage == LifecycleStage.Dormant);
        var rows = await q.OrderByDescending(o => o.Revenue90d).ThenBy(o => o.Id).Take(TopCount)
            .Select(o => new { o.Id, o.Name, o.LifecycleStage, o.LastSaleAtUtc, o.OrderCycleDays, o.Revenue90d, Commune = o.Commune.Name, o.FrontPhotoId, o.FrontPhotoPath, Rep = o.AssignedRep!.FullName }).ToListAsync();
        var items = rows.Select(o =>
        {
            var days = o.LastSaleAtUtc is { } ls ? today.DayNumber - clock.BusinessDate(ls).DayNumber : (int?)null;
            var late = days is { } d && o.OrderCycleDays is { } c && d > c ? $"Trễ {d - c} ngày so với chu kỳ mua · thường {c} ngày mua một lần" : days is { } d2 ? $"{d2} ngày chưa mua" : "Chưa mua";
            return new TodoItem(o.Name, $"{Labels.Of(o.LifecycleStage)} · {o.Commune} · {late} · 90 ngày {o.Revenue90d:N0}đ", $"/admin/diem-ban/{o.Id}", o.Id)
                { Shop = new(o.FrontPhotoId, o.FrontPhotoPath, o.Rep, o.OrderCycleDays, days) };
        });
        return Group(TodoKind.AtRiskOutlets, await q.CountAsync(), items, "/admin/diem-ban/danh-sach?Stage=AtRisk");
    }

    private async Task<TodoGroup> UnverifiedAsync(UserScope s)
    {
        var list = (await verify.ListUnverifiedAsync(s)).OrderByDescending(o => o.Candidates.Count > 0).ToList(); // nghi trùng lên đầu
        var items = list.Select(o => new TodoItem(o.Name,
            $"{o.Commune} · {o.RepName ?? "Văn phòng"} thêm {clock.ToLocal(o.CreatedAtUtc):dd/MM}" + (o.Candidates.Count > 0 ? $" · Có thể trùng: {o.Candidates[0].ReasonText}" : ""),
            $"/admin/diem-ban/cho-xac-minh?id={o.Id}", o.Id) { Shop = new(o.FrontPhotoId, o.FrontPhotoPath, o.RepName, Twin: o.Candidates.FirstOrDefault()) });
        return Group(TodoKind.UnverifiedOutlets, list.Count, items, "/admin/diem-ban/cho-xac-minh");
    }

    private async Task<TodoGroup> ChangeRequestsAsync(UserScope s)
    {
        var list = await verify.ListChangeRequestsAsync(s); // quá 3 ngày lên đầu
        var items = list.Select(r => new TodoItem(r.OutletName,
            $"{r.RepName} đề xuất {clock.ToLocal(r.RequestedAtUtc):dd/MM}: {string.Join(", ", r.Changes.Select(c => c.Label.ToLowerInvariant()))}" + (r.IsOverdue ? " · quá 3 ngày" : ""),
            "/admin/diem-ban/de-xuat", r.OutletId, r.IsOverdue));
        return Group(TodoKind.PendingChangeRequests, list.Count, items, "/admin/diem-ban/de-xuat");
    }

    private async Task<TodoGroup> ClosuresAsync(UserScope s)
    {
        var now = clock.UtcNow;
        var list = (await lifecycle.PendingClosuresAsync(s)).OrderBy(c => c.RequestedAtUtc).ToList(); // cũ nhất (quá hạn) lên đầu
        var items = list.Select(c =>
        {
            var overdue = now - c.RequestedAtUtc > TimeSpan.FromDays(OutletVerificationService.OverdueDays);
            return new TodoItem(c.OutletName, $"{c.RepName} báo {clock.ToLocal(c.RequestedAtUtc):dd/MM}" + (overdue ? " · quá 3 ngày" : ""), "/admin/diem-ban/dong-cua", c.OutletId, overdue);
        });
        return Group(TodoKind.PendingClosures, list.Count, items, "/admin/diem-ban/dong-cua");
    }

    private async Task<TodoGroup> ArchiveSuggestionsAsync(UserScope s)
    {
        var q = scope.Outlets(s).AsNoTracking().Where(o => o.ArchiveSuggestedOn != null && o.LifecycleStage != LifecycleStage.Archived && o.LifecycleStage != LifecycleStage.Closed);
        var rows = await q.OrderBy(o => o.ArchiveSuggestedOn).ThenBy(o => o.Id).Take(TopCount)
            .Select(o => new { o.Id, o.Name, o.LifecycleStage, o.ArchiveSuggestedOn, Commune = o.Commune.Name }).ToListAsync();
        var items = rows.Select(o => new TodoItem(o.Name, $"{Labels.Of(o.LifecycleStage)} · {o.Commune} · gợi ý từ {o.ArchiveSuggestedOn:dd/MM}", $"/admin/diem-ban/{o.Id}", o.Id));
        return Group(TodoKind.ArchiveSuggestions, await q.CountAsync(), items, "/admin/diem-ban/danh-sach?Stage=Prospect");
    }

    /// <summary>Tuần gần nhất đã qua hạn trình kế hoạch (BR-13).</summary>
    private async Task<DateOnly> DueWeekAsync()
    {
        var now = clock.UtcNow;
        var setting = await settings.GetAsync("PlanSubmitDeadline");
        var week = WeekMath.WeekStartOf(clock.BusinessDate(now)).AddDays(7);
        while (now <= WeekMath.DeadlineUtc(week, setting, clock)) week = week.AddDays(-7);
        return week;
    }

    /// <summary>Số lượt ghé từng người đã lên kế hoạch cho tuần đang tới hạn; người chưa trình đứng đầu.</summary>
    public async Task<WeekPlans> WeekPlansAsync(int? branchId)
    {
        var s = (await scope.CurrentAsync()).OnlyBranch(branchId);
        var week = await DueWeekAsync();
        var plans = await scope.ByRep(s, db.WeeklyPlans).Where(p => p.WeekStart == week && p.Status == PlanStatus.Submitted)
            .Select(p => new { p.RepId, N = p.Days.SelectMany(d => d.Outlets).Count() }).ToDictionaryAsync(p => p.RepId, p => p.N);
        var reps = await scope.Reps(s).AsNoTracking().Where(u => u.Status == AccountStatus.Active).OrderBy(u => u.FullName).Select(u => new { u.Id, u.FullName }).ToListAsync();
        return new(week, reps.Select(r => (r.FullName, Visits: plans.TryGetValue(r.Id, out var n) ? n : (int?)null)).OrderBy(r => r.Visits is not null).ThenByDescending(r => r.Visits).ToList());
    }

    /// <summary>
    /// Kế hoạch tuần đang tới hạn mà chuyên viên chưa trình (BR-13): tuần gần nhất đã qua hạn trình (Chủ nhật trước tuần, giờ PlanSubmitDeadline).
    /// Chủ nhật 23:00 vẫn xét tuần đang chạy; sang thứ Hai 00:00 xét tuần mới.
    /// </summary>
    private async Task<TodoGroup> PlansNotSubmittedAsync(UserScope s)
    {
        var week = await DueWeekAsync();
        var reps = await scope.Reps(s).AsNoTracking().Where(u => u.Status == AccountStatus.Active)
            .Where(u => !db.WeeklyPlans.Any(p => p.RepId == u.Id && p.WeekStart == week && p.Status == PlanStatus.Submitted))
            .OrderBy(u => u.FullName).Select(u => new { u.Id, u.FullName, u.PhoneNumber }).ToListAsync();
        var items = reps.Select(r => new TodoItem(r.FullName, $"Tuần {WeekMath.RangeLabel(week)}" + (r.PhoneNumber is { } ph ? $" · {PhoneNumber.Format(ph)}" : ""), $"/admin/ke-hoach?tuan={week:yyyy-MM-dd}"));
        return Group(TodoKind.PlansNotSubmitted, reps.Count, items, $"/admin/ke-hoach?tuan={week:yyyy-MM-dd}");
    }

    /// <summary>Yêu cầu bổ sung quá hạn thêm 3 ngày mà chuyên viên chưa làm (BR-148, ComplianceJob đánh dấu): báo Giám sát để gọi nhắc.</summary>
    private async Task<TodoGroup> OverdueSupplementsAsync(UserScope s)
    {
        var q = scope.ByRep(s, db.SupplementRequests.AsNoTracking())
            .Where(r => r.EscalatedAtUtc != null && (r.Status == SupplementStatus.Open || r.Status == SupplementStatus.Returned));
        var rows = await q.OrderBy(r => r.DueDate).ThenBy(r => r.Id).Take(TopCount)
            .Select(r => new { r.Subject, r.DueDate, Rep = r.Rep.FullName, r.Rep.PhoneNumber }).ToListAsync();
        var items = rows.Select(r => new TodoItem(r.Rep, $"{r.Subject} · hạn {r.DueDate:dd/MM}" + (r.PhoneNumber is { } ph ? $" · {PhoneNumber.Format(ph)}" : ""),
            "/admin/ho-so?tab=qua-han", Overdue: true));
        return Group(TodoKind.OverdueSupplements, await q.CountAsync(), items, "/admin/ho-so?tab=qua-han");
    }

    /// <summary>Khu vực đang dùng mà hôm nay không có người phụ trách chính (BR-181).</summary>
    private async Task<TodoGroup> AreasWithoutPrimaryAsync(UserScope s)
    {
        var today = clock.BusinessDate(clock.UtcNow);
        var rows = await scope.SalesAreas(s).AsNoTracking().Where(a => a.IsActive)
            .Where(a => !a.Assignments.Any(x => x.Role == AreaRole.Primary && x.FromDate <= today && (x.ToDate == null || x.ToDate >= today)))
            .OrderBy(a => a.Name).Select(a => new { a.Id, a.Name, Branch = a.Branch.Name, Communes = a.Communes.Count }).ToListAsync();
        var items = rows.Select(a => new TodoItem(a.Name, $"{a.Branch} · {a.Communes} xã/phường", "/admin/catalog/areas"));
        return Group(TodoKind.AreasWithoutPrimary, rows.Count, items, "/admin/catalog/areas");
    }

    /// <summary>Thông báo bắt buộc xác nhận đang hiệu lực mà còn chuyên viên chưa xác nhận (BR-82).</summary>
    private async Task<TodoGroup> NoticesAsync(UserScope s)
    {
        var rows = (await notices.ListForOfficeAsync(s)).Where(n => n.RequireAck && n.State == NoticeState.Live && n.Done < n.Targets)
            .OrderByDescending(n => n.Targets - n.Done).ToList();
        var items = rows.Select(n => new TodoItem(n.Title, $"{n.Targets - n.Done}/{n.Targets} người chưa xác nhận", $"/admin/san-pham/thong-bao/{n.Id}"));
        return Group(TodoKind.UnreadRequiredNotices, rows.Count, items, "/admin/san-pham/thong-bao");
    }
}
