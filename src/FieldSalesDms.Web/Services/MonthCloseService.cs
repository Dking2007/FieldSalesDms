using System.Text.Json;
using FieldSalesDms.Web.Data;
using FieldSalesDms.Web.Domain;
using Microsoft.EntityFrameworkCore;

namespace FieldSalesDms.Web.Services;

/// <summary>Một dòng điều kiện chốt sổ trên A16: Ok = tick xanh, không thì cảnh báo (vẫn chốt được, trừ đối chiếu đã duyệt mà số đã đổi).</summary>
public sealed record CloseCheck(string Title, int Count, bool Ok, string Detail);

/// <summary>Điều kiện chốt sổ tháng (BR-75).</summary>
public sealed record CloseChecklist(int Year, int Month, bool MonthOver, int ApprovedSettlements, int TotalReps, IReadOnlyList<string> UnapprovedReps,
    IReadOnlyList<string> ChangedAfterApproval, IReadOnlyList<CloseCheck> Checks, IReadOnlyList<MonthEndSpike> Spikes, MonthClose? Current)
{
    public int Unapproved => TotalReps - ApprovedSettlements;
    public bool IsClosed => Current?.Status == MonthCloseStatus.Closed;
}

/// <summary>
/// Chốt sổ tháng (BR-75) và mở sổ (BR-76). Chốt: ảnh chụp số liệu (MonthSnapshot, jsonb), file Excel tổng hợp reports/TongHop_{yyyy-MM}_v{Version}.xlsx,
/// Status = Closed, rồi các IMonthClosedHandler, tất cả trong một giao dịch có pg_advisory_xact_lock; handler lỗi thì hủy cả lần chốt và xóa file vừa ghi.
/// Khóa chứng từ thật nằm ở MonthLockInterceptor; IsClosedAsync để màn hình và service báo sớm.
/// </summary>
public class MonthCloseService(AppDbContext db, MonthSummaryService summary, SettlementService settlements, ComplianceService compliance, UploadService uploads,
    SettingService settings, IAuditContext audit, IClock clock, IEnumerable<IMonthClosedHandler> handlers)
{
    public const string ReopenReasonRequired = "Phải ghi lý do mở sổ.";
    public const string NotOver = "Tháng chưa kết thúc, chưa chốt sổ được.";
    public const string AlreadyClosed = "Tháng này đã chốt sổ.";
    public const string NotClosed = "Tháng này chưa chốt sổ.";
    public static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    private const long LockKey = 0x4D4F4E5448; // "MONTH"

    /// <summary>True khi tháng chứa date đang ở trạng thái đã chốt sổ.</summary>
    public Task<bool> IsClosedAsync(DateOnly date, CancellationToken ct = default) =>
        db.MonthCloses.AnyAsync(c => c.Year == date.Year && c.Month == date.Month && c.Status == MonthCloseStatus.Closed, ct);

    /// <summary>Các tháng đang chốt sổ, mới nhất trước.</summary>
    public async Task<IReadOnlyList<(int Year, int Month)>> GetClosedMonthsAsync(CancellationToken ct = default) =>
        (await db.MonthCloses.AsNoTracking().Where(c => c.Status == MonthCloseStatus.Closed).OrderByDescending(c => c.Year).ThenByDescending(c => c.Month)
            .Select(c => new { c.Year, c.Month }).ToListAsync(ct)).Select(c => (c.Year, c.Month)).ToList();

    /// <summary>Mọi lần chốt sổ (cả tháng đã mở lại), mới nhất trước.</summary>
    public async Task<IReadOnlyList<MonthClose>> HistoryAsync(CancellationToken ct = default) =>
        await db.MonthCloses.AsNoTracking().OrderByDescending(c => c.Year).ThenByDescending(c => c.Month).ToListAsync(ct);

    public Task<MonthClose?> GetAsync(int year, int month, CancellationToken ct = default) =>
        db.MonthCloses.AsNoTracking().FirstOrDefaultAsync(c => c.Year == year && c.Month == month, ct);

    /// <summary>Ảnh chụp số liệu của tháng đã chốt, null nếu tháng chưa chốt.</summary>
    public async Task<MonthSnapshot?> GetSnapshotAsync(int year, int month, CancellationToken ct = default) =>
        await GetAsync(year, month, ct) is { Status: MonthCloseStatus.Closed, Snapshot: { } json } ? JsonSerializer.Deserialize<MonthSnapshot>(json, Json) : null;

    /// <summary>Đường dẫn thật file Excel tổng hợp của lần chốt gần nhất (người gọi kiểm quyền).</summary>
    public async Task<string?> ExcelFileAsync(int year, int month, CancellationToken ct = default) =>
        await GetAsync(year, month, ct) is { ExcelPath: { } p } ? uploads.ResolvePrivate(p) : null;

    /// <summary>
    /// Chuyên viên phải có đối chiếu tháng: có kiểm kê của tháng, có chuyển động hàng trong tháng, hoặc đã có bản đối chiếu.
    /// Người cả tháng không cầm hàng thì không cần đối chiếu.
    /// </summary>
    private async Task<List<(Guid Id, string Name)>> RepsNeedingSettlementAsync(int year, int month, CancellationToken ct)
    {
        var (from, to) = (new DateOnly(year, month, 1), MonthClose.LastDay(year, month));
        var withCount = db.StockCounts.Where(c => c.Year == year && c.Month == month).Select(c => c.RepId);
        var withSettlement = db.MonthlySettlements.Where(c => c.Year == year && c.Month == month).Select(c => c.RepId);
        var withReceipt = db.StockReceipts.Where(r => r.BusinessDate >= from && r.BusinessDate <= to).Select(r => r.RepId);
        var withSale = SalesQuery.ValidVisits(db.Visits).Where(v => v.BusinessDate >= from && v.BusinessDate <= to && v.Lines.Any()).Select(v => v.RepId);
        var withAdj = db.StockAdjustments.Where(a => a.BusinessDate >= from && a.BusinessDate <= to).Select(a => a.RepId);
        var ids = withCount.Union(withSettlement).Union(withReceipt).Union(withSale).Union(withAdj);
        return (await db.Users.AsNoTracking().Where(u => ids.Contains(u.Id)).OrderBy(u => u.FullName).Select(u => new { u.Id, u.FullName }).ToListAsync(ct))
            .Select(u => (u.Id, u.FullName)).ToList();
    }

    public async Task<CloseChecklist> GetChecklistAsync(int year, int month, CancellationToken ct = default)
    {
        var (from, to) = (new DateOnly(year, month, 1), MonthClose.LastDay(year, month));
        var reps = await RepsNeedingSettlementAsync(year, month, ct);
        var ids = reps.Select(r => r.Id).ToList();
        var approved = await db.MonthlySettlements.AsNoTracking().Where(x => x.Year == year && x.Month == month && x.Status == SettlementStatus.Approved && ids.Contains(x.RepId))
            .Select(x => new { x.Id, x.RepId }).ToListAsync(ct);
        var changed = new List<string>();
        foreach (var a in approved)
            if (!await settlements.IsStillValidAsync(a.Id, ct)) changed.Add(reps.First(r => r.Id == a.RepId).Name);
        var approvedReps = approved.Select(a => a.RepId).ToHashSet();

        var items = await compliance.ScanAsync(UserScope.System, new ComplianceQuery(from, to), ct);
        var checks = new List<CloseCheck>();
        void Add(ComplianceIssue issue, string ok)
        {
            var n = items.Count(i => i.Issue == issue);
            checks.Add(new CloseCheck(ComplianceText.Label(issue), n, n == 0, n == 0 ? ok : $"{n} mục"));
        }
        Add(ComplianceIssue.ReceiptPending, "Mọi phiếu nhận hàng đã kiểm tra");
        Add(ComplianceIssue.DayNotClosed, "Mọi ngày làm việc đã chốt");
        Add(ComplianceIssue.MissingPhoto, "Phiếu đơn đủ ảnh");
        if (items.Any(i => i.Issue == ComplianceIssue.SignedReportMissing) || await settings.GetAsync("RequireSignedMonthlyReport") is "1" or "true" or "True")
            Add(ComplianceIssue.SignedReportMissing, "Đủ báo cáo có dấu");
        var open = items.Where(i => i.OpenRequestId != null).Select(i => i.OpenRequestId).Distinct().Count();
        checks.Add(new CloseCheck("Yêu cầu bổ sung đang mở", open, open == 0, open == 0 ? "Không còn yêu cầu bổ sung đang mở" : $"{open} yêu cầu"));

        var today = clock.BusinessDate(clock.UtcNow);
        return new CloseChecklist(year, month, today > to, approvedReps.Count, reps.Count, reps.Where(r => !approvedReps.Contains(r.Id)).Select(r => r.Name).ToList(),
            changed, checks, await summary.GetMonthEndSpikesAsync(UserScope.System, year, month, ct), await GetAsync(year, month, ct));
    }

    /// <summary>
    /// Chốt sổ (BR-75). Trả lỗi (câu tiếng Việt) thay vì ném khi điều kiện chưa đạt. Chưa đủ đối chiếu đã duyệt thì bắt buộc lý do (ghi CloseNote).
    /// </summary>
    public async Task<(MonthClose? Close, string? Error)> CloseAsync(UserScope s, int year, int month, string? reasonIfIncomplete, CancellationToken ct = default)
    {
        s.Require(Perm.MonthClose, "Bạn không có quyền chốt sổ.");
        if (clock.BusinessDate(clock.UtcNow) <= MonthClose.LastDay(year, month)) return (null, NotOver);
        reasonIfIncomplete = string.IsNullOrWhiteSpace(reasonIfIncomplete) ? null : reasonIfIncomplete.Trim();

        await using var tx = await db.Database.BeginTransactionAsync(ct);
        await db.Database.ExecuteSqlRawAsync("SELECT pg_advisory_xact_lock({0})", [LockKey], ct);
        var row = await db.MonthCloses.FirstOrDefaultAsync(c => c.Year == year && c.Month == month, ct);
        if (row?.Status == MonthCloseStatus.Closed) return (null, AlreadyClosed);

        var check = await GetChecklistAsync(year, month, ct);
        if (check.ChangedAfterApproval.Count > 0)
            return (null, $"Đối chiếu tháng của {string.Join(", ", check.ChangedAfterApproval)} đã duyệt nhưng số liệu đã thay đổi. Duyệt lại trước khi chốt sổ.");
        if (check.Unapproved > 0 && reasonIfIncomplete is null)
            return (null, $"Còn {check.Unapproved} đối chiếu tháng chưa duyệt. Ghi lý do nếu vẫn muốn chốt.");

        var snapshot = await summary.BuildSnapshotAsync(year, month, ct);
        var version = (row?.Version ?? 0) + 1;
        var relative = $"{UploadService.ReportsFolder}/TongHop_{year:0000}-{month:00}_v{version}.xlsx";
        var company = await settings.GetAsync("CompanyName") ?? ExcelExportService.CompanyName;
        var note = check.Unapproved > 0 ? reasonIfIncomplete : null;
        await uploads.SaveFileAsync(relative, ExcelExportService.MonthSummary(snapshot.Summary, company, snapshot.Spikes, note), ct);
        try
        {
            if (row is null) db.MonthCloses.Add(row = new MonthClose { Year = year, Month = month });
            (row.Status, row.Version, row.ClosedById, row.ClosedAtUtc, row.CloseNote) = (MonthCloseStatus.Closed, version, s.UserId, clock.UtcNow, note);
            (row.Snapshot, row.ExcelPath) = (JsonSerializer.Serialize(snapshot, Json), relative);
            audit.Reason = note;
            await db.SaveChangesAsync(ct);
            foreach (var h in handlers.OrderBy(h => h.Order)) await h.OnClosedAsync(year, month, ct);
            await tx.CommitAsync(ct);
            return (row, null);
        }
        catch
        {
            uploads.DeleteFile(relative);
            db.ChangeTracker.Clear();
            throw;
        }
    }

    /// <summary>Mở sổ (BR-76): chỉ người có quyền mở sổ (mặc định Trưởng phòng), lý do bắt buộc, ghi vào nhật ký. Chốt lại thì Version + 1.</summary>
    public async Task<string?> ReopenAsync(UserScope s, int year, int month, string? reason, CancellationToken ct = default)
    {
        s.Require(Perm.MonthReopen, "Chỉ Trưởng phòng mở lại được sổ đã chốt.");
        if (string.IsNullOrWhiteSpace(reason)) return ReopenReasonRequired;
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        await db.Database.ExecuteSqlRawAsync("SELECT pg_advisory_xact_lock({0})", [LockKey], ct);
        var row = await db.MonthCloses.FirstOrDefaultAsync(c => c.Year == year && c.Month == month, ct);
        if (row is not { Status: MonthCloseStatus.Closed }) return NotClosed;
        try
        {
            (row.Status, row.ReopenedById, row.ReopenedAtUtc, row.ReopenReason) = (MonthCloseStatus.Open, s.UserId, clock.UtcNow, reason.Trim());
            audit.Reason = reason.Trim();
            await db.SaveChangesAsync(ct);
            foreach (var h in handlers.OrderBy(h => h.Order)) await h.OnReopenedAsync(year, month, ct);
            await tx.CommitAsync(ct);
            return null;
        }
        catch
        {
            db.ChangeTracker.Clear();
            throw;
        }
    }
}

/// <summary>IPeriodLock thật (thay OpenPeriodLock của M4): hỏi bảng MonthClose, để VisitService.CorrectAfterCloseAsync báo "Tháng đã chốt sổ" trước khi chạm interceptor.</summary>
public sealed class MonthClosePeriodLock(AppDbContext db) : IPeriodLock
{
    public Task<bool> IsMonthClosedAsync(DateOnly date) =>
        db.MonthCloses.AnyAsync(c => c.Year == date.Year && c.Month == date.Month && c.Status == MonthCloseStatus.Closed);
}
