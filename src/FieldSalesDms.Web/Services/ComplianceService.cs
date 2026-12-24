using System.Globalization;
using FieldSalesDms.Web.Data;
using FieldSalesDms.Web.Domain;
using Microsoft.EntityFrameworkCore;

namespace FieldSalesDms.Web.Services;

/// <summary>
/// Một hồ sơ thiếu (BR-70). EntityType/EntityId chỉ ra chứng từ: id phiếu, "yyyy-MM-dd" cho ngày (C4) và tuần (C5), "yyyy-MM" cho tháng (C7, C8, C9).
/// Title và Detail là chữ hiện trên màn hình, không có mã C1..C8.
/// </summary>
public sealed record ComplianceItem(ComplianceIssue Issue, ComplianceSeverity Severity, Guid RepId, string RepName, int? BranchId, string BranchName, DateOnly? Date,
    string EntityType, string EntityId, string Title, string Detail, int? OpenRequestId);

/// <summary>Khoảng ngày nghiệp vụ cần quét, lọc thêm phân hiệu, chuyên viên, loại lỗi.</summary>
public sealed record ComplianceQuery(DateOnly From, DateOnly To, int? BranchId = null, Guid? RepId = null, ComplianceIssue? Issue = null);

/// <summary>Tên lỗi hiện trên giao diện (glossary.md mục 3).</summary>
public static class ComplianceText
{
    public static string Label(ComplianceIssue issue) => issue switch
    {
        ComplianceIssue.MissingPhoto => "Thiếu ảnh check-in",
        ComplianceIssue.LocationUnexplained => "Sai vị trí, chưa giải trình",
        ComplianceIssue.ReceiptPending => "Phiếu nhận hàng chưa đạt",
        ComplianceIssue.DayNotClosed => "Chưa chốt ngày",
        ComplianceIssue.PlanNotSubmitted => "Chưa trình kế hoạch tuần",
        ComplianceIssue.OutletIncomplete => "Điểm bán thiếu thông tin",
        ComplianceIssue.StockCountMissing => "Chưa nộp kiểm kê",
        ComplianceIssue.SettlementOpen => "Đối chiếu tháng chưa ký / chưa duyệt",
        ComplianceIssue.SignedReportMissing => "Chưa có báo cáo có dấu",
        _ => "",
    };
}

/// <summary>
/// Hồ sơ cần xử lý (BR-70): quét thẳng từ chứng từ, không lưu bảng riêng, luôn qua ScopeService (BR-53). Yêu cầu bổ sung (BR-71) ở ComplianceService.Requests.cs.
/// Mức chứng từ (C1–C4) lọc theo ngày nghiệp vụ trong [From, To]; tuần (C5) theo thứ Hai trong khoảng; tháng (C7–C9) là các tháng đã qua, kết thúc từ tháng trước From tới To.
/// </summary>
public partial class ComplianceService(AppDbContext db, ScopeService scope, SettingService settings, IClock clock, IMonthEndStatusSource monthEnd,
    PhotoService photos, DayCloseService dayClose, OutletService outlets, IPeriodLock periods, IAuditContext audit)
{
    /// <summary>Phiếu nhận chờ kiểm tra quá bấy nhiêu ngày thì vào hồ sơ thiếu (BR-70 ghi cứng 2 ngày).</summary>
    public const int ReceiptPendingDays = 2;
    /// <summary>Giấy phép bán lẻ hết hạn trong bấy nhiêu ngày tới thì coi là sắp hết hạn.</summary>
    public const int LicenseWarningDays = 30;

    private static readonly CultureInfo Vi = CultureInfo.GetCultureInfo("vi-VN");
    private const VisitFlags ReviewPhotoFlags = VisitFlags.PhotoFallback | VisitFlags.PhotoDuplicate | VisitFlags.PhotoStale;

    private sealed record RepInfo(Guid Id, string Name, int? BranchId, string BranchName, DateOnly? StartDate);

    public async Task<IReadOnlyList<ComplianceItem>> ScanAsync(UserScope s, ComplianceQuery q, CancellationToken ct = default)
    {
        var today = clock.BusinessDate(clock.UtcNow);
        var reps = scope.Reps(s);
        if (q.BranchId is { } b) reps = reps.Where(u => u.BranchId == b);
        if (q.RepId is { } r) reps = reps.Where(u => u.Id == r);
        var repList = await reps.AsNoTracking().Select(u => new RepInfo(u.Id, u.FullName, u.BranchId, u.Branch != null ? u.Branch.Name : "", u.StartDate)).ToListAsync(ct);
        if (repList.Count == 0 || q.To < q.From) return [];
        var byId = repList.ToDictionary(x => x.Id);
        var ids = byId.Keys.ToList();

        var items = new List<ComplianceItem>();
        bool On(ComplianceIssue i) => q.Issue is null || q.Issue == i;
        if (On(ComplianceIssue.MissingPhoto)) items.AddRange(await ScanMissingPhotoAsync(byId, ids, q, ct));
        if (On(ComplianceIssue.LocationUnexplained)) items.AddRange(await ScanLocationAsync(byId, ids, q, ct));
        if (On(ComplianceIssue.ReceiptPending)) items.AddRange(await ScanReceiptsAsync(byId, ids, q, today, ct));
        if (On(ComplianceIssue.DayNotClosed)) items.AddRange(await ScanDaysAsync(byId, ids, q, today, ct));
        if (On(ComplianceIssue.PlanNotSubmitted)) items.AddRange(await ScanPlansAsync(byId, ids, q, today, ct));
        if (On(ComplianceIssue.OutletIncomplete)) items.AddRange(await ScanOutletsAsync(s, byId, ids, today, ct));
        var months = MonthsToCheck(q, today);
        if (On(ComplianceIssue.StockCountMissing)) items.AddRange(await ScanStockCountsAsync(byId, ids, months, today, ct));
        if (On(ComplianceIssue.SettlementOpen)) items.AddRange(await ScanSettlementsAsync(byId, months, ct));
        if (On(ComplianceIssue.SignedReportMissing) && await settings.GetBoolAsync("RequireSignedMonthlyReport", false))
            items.AddRange(await ScanSignedReportsAsync(byId, months, today, ct));

        items = await AttachOpenRequestsAsync(items, ct);
        return items.OrderBy(i => i.BranchName, StringComparer.Create(Vi, false)).ThenBy(i => i.RepName, StringComparer.Create(Vi, false))
            .ThenBy(i => i.Issue).ThenBy(i => i.Date).ThenBy(i => i.EntityId).ToList();
    }

    private static ComplianceItem Item(RepInfo r, ComplianceIssue issue, ComplianceSeverity sev, DateOnly? date, string type, string id, string title, string detail) =>
        new(issue, sev, r.Id, r.Name, r.BranchId, r.BranchName, date, type, id, title, detail, null);

    private static string Dm(DateOnly d) => d.ToString("dd/MM", CultureInfo.InvariantCulture);
    private static string Iso(DateOnly d) => d.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
    private static string MonthKey(int y, int m) => $"{y:0000}-{m:00}";

    /// <summary>C1: phiếu đơn cần ảnh mà chưa có (BR-37, 161, 193 qua PhotoRule); có ảnh nhưng là ảnh dự phòng, ảnh trùng, ảnh cũ thì "cần xem lại".</summary>
    private async Task<IEnumerable<ComplianceItem>> ScanMissingPhotoAsync(Dictionary<Guid, RepInfo> reps, List<Guid> ids, ComplianceQuery q, CancellationToken ct)
    {
        var require = await settings.GetBoolAsync("RequireVisitPhoto", true);
        var rows = await db.Visits.AsNoTracking()
            .Where(v => ids.Contains(v.RepId) && !v.IsCancelled && v.BusinessDate >= q.From && v.BusinessDate <= q.To && (v.PhotoId == null || (v.Flags & ReviewPhotoFlags) != 0))
            .Select(v => new
            {
                v.Id, v.RepId, v.BusinessDate, v.Result, v.EntryMode, v.Flags, HasPhoto = v.PhotoId != null, Outlet = v.Outlet.Name, v.Outlet.IsVerified,
                Front = v.Outlet.FrontPhotoId != null || (v.Outlet.FrontPhotoPath != null && v.Outlet.FrontPhotoPath != ""),
            }).ToListAsync(ct);
        var list = new List<ComplianceItem>();
        foreach (var v in rows)
        {
            var title = $"Phiếu đơn {v.Outlet} · {Dm(v.BusinessDate)}";
            var familiar = v.IsVerified && v.Front && (v.Flags & (VisitFlags.FarFromOutlet | VisitFlags.NoGps)) == 0;
            var (whenSold, whenNotSold) = PhotoRule.Required(require, familiar, v.EntryMode);
            if (!v.HasPhoto && (v.Result == VisitResult.Sold ? whenSold : whenNotSold))
                list.Add(Item(reps[v.RepId], ComplianceIssue.MissingPhoto, ComplianceSeverity.Missing, v.BusinessDate, "Visit", v.Id.ToString(), title,
                    v.Result == VisitResult.Sold ? "Chưa có ảnh hàng vừa giao." : "Chưa có ảnh mặt tiền cửa hàng."));
            else if ((v.Flags & ReviewPhotoFlags) != 0)
                list.Add(Item(reps[v.RepId], ComplianceIssue.MissingPhoto, ComplianceSeverity.Review, v.BusinessDate, "Visit", v.Id.ToString(), title,
                    string.Join(", ", new[] { (VisitFlags.PhotoFallback, "Ảnh chụp dự phòng"), (VisitFlags.PhotoDuplicate, "Ảnh trùng"), (VisitFlags.PhotoStale, "Ảnh cũ") }
                        .Where(x => v.Flags.HasFlag(x.Item1)).Select(x => x.Item2)) + ", cần xem lại."));
        }
        return list;
    }

    /// <summary>C2: phiếu đơn xa điểm bán hoặc không có GPS mà chưa có giải trình.</summary>
    private async Task<IEnumerable<ComplianceItem>> ScanLocationAsync(Dictionary<Guid, RepInfo> reps, List<Guid> ids, ComplianceQuery q, CancellationToken ct)
    {
        var rows = await db.Visits.AsNoTracking()
            .Where(v => ids.Contains(v.RepId) && !v.IsCancelled && v.BusinessDate >= q.From && v.BusinessDate <= q.To
                && (v.Flags & (VisitFlags.FarFromOutlet | VisitFlags.NoGps)) != 0 && (v.Explanation == null || v.Explanation.Trim() == ""))
            .Select(v => new { v.Id, v.RepId, v.BusinessDate, v.Flags, v.DistanceMeters, Outlet = v.Outlet.Name }).ToListAsync(ct);
        return rows.Select(v => Item(reps[v.RepId], ComplianceIssue.LocationUnexplained, ComplianceSeverity.Missing, v.BusinessDate, "Visit", v.Id.ToString(),
            $"Phiếu đơn {v.Outlet} · {Dm(v.BusinessDate)}",
            v.Flags.HasFlag(VisitFlags.NoGps) ? "Không có vị trí GPS, chưa ghi giải trình."
                : v.DistanceMeters is { } m ? $"Cách điểm bán {m.ToString("N0", Vi)} m, chưa ghi giải trình." : "Xa điểm bán, chưa ghi giải trình."));
    }

    /// <summary>C3: phiếu nhận cần bổ sung (thiếu), hoặc chờ kiểm tra quá 2 ngày (cần xem lại, việc của Tổng hợp).</summary>
    private async Task<IEnumerable<ComplianceItem>> ScanReceiptsAsync(Dictionary<Guid, RepInfo> reps, List<Guid> ids, ComplianceQuery q, DateOnly today, CancellationToken ct)
    {
        var pendingBefore = today.AddDays(-ReceiptPendingDays);
        var rows = await db.StockReceipts.AsNoTracking()
            .Where(r => ids.Contains(r.RepId) && !r.IsDeleted && r.BusinessDate >= q.From && r.BusinessDate <= q.To
                && (r.CheckStatus == ReceiptCheckStatus.NeedsSupplement || (r.CheckStatus == ReceiptCheckStatus.Pending && r.BusinessDate < pendingBefore)))
            .Select(r => new { r.Id, r.RepId, r.BusinessDate, r.CheckStatus, r.CheckNote, Distributor = r.Distributor.Name }).ToListAsync(ct);
        return rows.Select(r => r.CheckStatus == ReceiptCheckStatus.NeedsSupplement
            ? Item(reps[r.RepId], ComplianceIssue.ReceiptPending, ComplianceSeverity.Missing, r.BusinessDate, "StockReceipt", r.Id.ToString(),
                $"Phiếu nhận {r.Distributor} · {Dm(r.BusinessDate)}", string.IsNullOrWhiteSpace(r.CheckNote) ? "Cần bổ sung." : $"Cần bổ sung: {r.CheckNote}")
            : Item(reps[r.RepId], ComplianceIssue.ReceiptPending, ComplianceSeverity.Review, r.BusinessDate, "StockReceipt", r.Id.ToString(),
                $"Phiếu nhận {r.Distributor} · {Dm(r.BusinessDate)}", $"Chờ kiểm tra đã {today.DayNumber - r.BusinessDate.DayNumber} ngày."));
    }

    /// <summary>
    /// C4: ngày làm việc trước hôm nay chưa chốt hoặc chốt mà chưa ký (BR-42). Ngày làm việc = có phiếu đơn, phiếu nhận, hoặc kế hoạch là Đi bán / Nhận hàng.
    /// Hôm nay chưa qua 23:59 nên chưa tính.
    /// </summary>
    private async Task<IEnumerable<ComplianceItem>> ScanDaysAsync(Dictionary<Guid, RepInfo> reps, List<Guid> ids, ComplianceQuery q, DateOnly today, CancellationToken ct)
    {
        var to = q.To < today ? q.To : today.AddDays(-1);
        if (to < q.From) return [];
        var visitDays = await db.Visits.AsNoTracking().Where(v => ids.Contains(v.RepId) && !v.IsCancelled && v.BusinessDate >= q.From && v.BusinessDate <= to)
            .Select(v => new { v.RepId, Day = v.BusinessDate }).Distinct().ToListAsync(ct);
        var receiptDays = await db.StockReceipts.AsNoTracking().Where(r => ids.Contains(r.RepId) && !r.IsDeleted && r.BusinessDate >= q.From && r.BusinessDate <= to)
            .Select(r => new { r.RepId, Day = r.BusinessDate }).Distinct().ToListAsync(ct);
        var planDays = await db.PlanDays.AsNoTracking().Where(d => ids.Contains(d.WeeklyPlan.RepId) && d.Date >= q.From && d.Date <= to && d.DayType != PlanDayType.Off)
            .Select(d => new { d.WeeklyPlan.RepId, Day = d.Date }).Distinct().ToListAsync(ct);
        var closes = (await db.DayCloses.AsNoTracking().Where(c => ids.Contains(c.RepId) && c.BusinessDate >= q.From && c.BusinessDate <= to)
            .Select(c => new { c.RepId, c.BusinessDate, Signed = c.SignaturePhotoId != null }).ToListAsync(ct)).ToDictionary(c => (c.RepId, c.BusinessDate), c => c.Signed);

        return visitDays.Concat(receiptDays).Concat(planDays).Distinct()
            .Where(x => !closes.TryGetValue((x.RepId, x.Day), out var signed) || !signed)
            .Select(x => Item(reps[x.RepId], ComplianceIssue.DayNotClosed, ComplianceSeverity.Missing, x.Day, "DayClose", Iso(x.Day), $"Ngày {Dm(x.Day)}",
                closes.ContainsKey((x.RepId, x.Day)) ? "Đã chốt nhưng chưa ký." : "Chưa chốt ngày, chưa ký."));
    }

    /// <summary>C5: tuần bắt đầu (thứ Hai) trong khoảng, đã qua hạn trình (Chủ nhật 23:59 trước tuần đó, BR-12), chưa có kế hoạch đã trình.</summary>
    private async Task<IEnumerable<ComplianceItem>> ScanPlansAsync(Dictionary<Guid, RepInfo> reps, List<Guid> ids, ComplianceQuery q, DateOnly today, CancellationToken ct)
    {
        var (now, setting) = (clock.UtcNow, await settings.GetAsync("PlanSubmitDeadline"));
        var mondays = new List<DateOnly>();
        for (var d = q.From; d <= q.To && d <= today; d = d.AddDays(1))
            if (d.DayOfWeek == DayOfWeek.Monday && now > WeekMath.DeadlineUtc(d, setting, clock)) mondays.Add(d);
        if (mondays.Count == 0) return [];
        var submitted = (await db.WeeklyPlans.AsNoTracking().Where(p => ids.Contains(p.RepId) && mondays.Contains(p.WeekStart) && p.Status == PlanStatus.Submitted)
            .Select(p => new { p.RepId, p.WeekStart }).ToListAsync(ct)).Select(p => (p.RepId, p.WeekStart)).ToHashSet();
        return from r in reps.Values
               from m in mondays
               where (r.StartDate is null || r.StartDate <= m.AddDays(6)) && !submitted.Contains((r.Id, m))
               select Item(r, ComplianceIssue.PlanNotSubmitted, ComplianceSeverity.Missing, m, "WeeklyPlan", Iso(m), $"Kế hoạch tuần {Dm(m)}",
                   $"Hạn trình Chủ nhật {Dm(m.AddDays(-1))} 23:59, chưa trình.");
    }

    /// <summary>C6: điểm bán đang hoạt động thiếu số điện thoại, tọa độ, chưa xác minh, giấy phép bán lẻ thiếu hoặc hết hạn trong 30 ngày. Mỗi điểm một dòng.</summary>
    private async Task<IEnumerable<ComplianceItem>> ScanOutletsAsync(UserScope s, Dictionary<Guid, RepInfo> reps, List<Guid> ids, DateOnly today, CancellationToken ct)
    {
        var soon = today.AddDays(LicenseWarningDays);
        var rows = await scope.Outlets(s).AsNoTracking()
            .Where(o => o.AssignedRepId != null && ids.Contains(o.AssignedRepId.Value) && o.LifecycleStage != LifecycleStage.Closed && o.LifecycleStage != LifecycleStage.Archived)
            .Where(o => o.Phone == null || o.Phone == "" || o.Latitude == null || o.Longitude == null || !o.IsVerified
                || o.RetailLicenseNo == null || o.RetailLicenseNo == "" || o.RetailLicenseExpiry == null || o.RetailLicenseExpiry <= soon)
            .Select(o => new { o.Id, Rep = o.AssignedRepId!.Value, o.Name, o.Phone, o.Latitude, o.Longitude, o.IsVerified, o.RetailLicenseNo, o.RetailLicenseExpiry })
            .ToListAsync(ct);
        return rows.Select(o =>
        {
            var parts = new List<string>();
            if (string.IsNullOrEmpty(o.Phone)) parts.Add("thiếu số điện thoại");
            if (o.Latitude is null || o.Longitude is null) parts.Add("thiếu tọa độ");
            if (!o.IsVerified) parts.Add("chưa xác minh");
            if (string.IsNullOrEmpty(o.RetailLicenseNo) || o.RetailLicenseExpiry is null) parts.Add("thiếu giấy phép bán lẻ");
            else if (o.RetailLicenseExpiry < today) parts.Add($"giấy phép hết hạn {o.RetailLicenseExpiry.Value.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture)}");
            else if (o.RetailLicenseExpiry <= soon) parts.Add($"giấy phép sắp hết hạn {o.RetailLicenseExpiry.Value.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture)}");
            var text = string.Join(", ", parts);
            return Item(reps[o.Rep], ComplianceIssue.OutletIncomplete, ComplianceSeverity.Missing, null, "Outlet", o.Id.ToString(), $"Điểm bán {o.Name}",
                char.ToUpper(text[0], Vi) + text[1..] + ".");
        });
    }

    /// <summary>Tháng cần xét cho C7–C9: đã kết thúc trước hôm nay, ngày cuối nằm từ đầu tháng trước From tới To.</summary>
    private static List<(int Year, int Month)> MonthsToCheck(ComplianceQuery q, DateOnly today)
    {
        var list = new List<(int, int)>();
        for (var m = new DateOnly(q.From.Year, q.From.Month, 1).AddMonths(-1); ; m = m.AddMonths(1))
        {
            var last = MonthClose.LastDay(m.Year, m.Month);
            if (last > q.To || last >= today) break;
            list.Add((m.Year, m.Month));
        }
        return list;
    }

    /// <summary>Hạn nộp kiểm kê tháng (y, m): hết ngày StockCountDeadlineDay của tháng sau (BR-72).</summary>
    public async Task<DateOnly> CountDeadlineAsync(int year, int month)
    {
        var day = Math.Clamp(await settings.GetIntAsync("StockCountDeadlineDay", 2), 1, 28);
        return new DateOnly(year, month, 1).AddMonths(1).AddDays(day - 1);
    }

    /// <summary>C7: qua hạn nộp kiểm kê mà chưa có bản kiểm kê của tháng (nộp trễ rồi thì thôi liệt kê).</summary>
    private async Task<IEnumerable<ComplianceItem>> ScanStockCountsAsync(Dictionary<Guid, RepInfo> reps, List<Guid> ids, List<(int Year, int Month)> months, DateOnly today, CancellationToken ct)
    {
        var list = new List<ComplianceItem>();
        foreach (var (y, m) in months)
        {
            var deadline = await CountDeadlineAsync(y, m);
            if (today <= deadline) continue;
            var done = (await db.StockCounts.AsNoTracking().Where(c => ids.Contains(c.RepId) && c.Year == y && c.Month == m).Select(c => c.RepId).ToListAsync(ct)).ToHashSet();
            var last = MonthClose.LastDay(y, m);
            list.AddRange(reps.Values.Where(r => !done.Contains(r.Id) && (r.StartDate is null || r.StartDate <= last))
                .Select(r => Item(r, ComplianceIssue.StockCountMissing, ComplianceSeverity.Missing, last, "StockCount", MonthKey(y, m), $"Kiểm kê tháng {m:00}/{y}",
                    $"Hạn nộp {Dm(deadline)}, chưa nộp.")));
        }
        return list;
    }

    /// <summary>C8: đối chiếu tháng chưa duyệt. Chờ chuyên viên ký là "thiếu"; bản nháp và đã ký chờ duyệt là việc của Tổng hợp ("cần xem lại").</summary>
    private async Task<IEnumerable<ComplianceItem>> ScanSettlementsAsync(Dictionary<Guid, RepInfo> reps, List<(int Year, int Month)> months, CancellationToken ct)
    {
        var list = new List<ComplianceItem>();
        foreach (var (y, m) in months)
            foreach (var st in await monthEnd.SettlementsAsync(y, m, ct))
            {
                if (st.Status == SettlementStatus.Approved || !reps.TryGetValue(st.RepId, out var r)) continue;
                var (sev, detail) = st.Status switch
                {
                    SettlementStatus.WaitingRep => (ComplianceSeverity.Missing, "Chờ chuyên viên ký xác nhận."),
                    SettlementStatus.Signed => (ComplianceSeverity.Review, "Chuyên viên đã ký, chờ duyệt."),
                    _ => (ComplianceSeverity.Review, "Chưa gửi chuyên viên ký."),
                };
                list.Add(Item(r, ComplianceIssue.SettlementOpen, sev, MonthClose.LastDay(y, m), "MonthlySettlement", MonthKey(y, m), $"Đối chiếu tháng {m:00}/{y}", detail));
            }
        return list;
    }

    /// <summary>C9 (BR-151, chỉ khi RequireSignedMonthlyReport): qua hạn kiểm kê của tháng mà chưa có ảnh báo cáo bán hàng tháng có dấu.</summary>
    private async Task<IEnumerable<ComplianceItem>> ScanSignedReportsAsync(Dictionary<Guid, RepInfo> reps, List<(int Year, int Month)> months, DateOnly today, CancellationToken ct)
    {
        var list = new List<ComplianceItem>();
        foreach (var (y, m) in months)
        {
            if (today <= await CountDeadlineAsync(y, m)) continue;
            var signed = await monthEnd.SignedReportRepsAsync(y, m, ct);
            var last = MonthClose.LastDay(y, m);
            list.AddRange(reps.Values.Where(r => !signed.Contains(r.Id) && (r.StartDate is null || r.StartDate <= last))
                .Select(r => Item(r, ComplianceIssue.SignedReportMissing, ComplianceSeverity.Missing, last, "SignedReport", MonthKey(y, m), $"Báo cáo bán hàng tháng {m:00}/{y}",
                    "Chưa tải ảnh bản đã ký, đóng dấu.")));
        }
        return list;
    }

}
