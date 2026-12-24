using System.Globalization;
using FieldSalesDms.Web.Domain;
using Microsoft.EntityFrameworkCore;

namespace FieldSalesDms.Web.Services;

/// <summary>Sửa phiếu đơn của ngày đã chốt (BR-41, BR-54). Lines/Result/NoSaleReasonId/Note thay nội dung phiếu; Explanation là giải trình của chuyên viên cho cờ.</summary>
public sealed record VisitCorrection(IReadOnlyList<VisitLineInput>? Lines, VisitResult? Result, int? NoSaleReasonId, string? Note, string? Explanation);

/// <summary>Bộ lọc bảng phiếu đơn văn phòng (A3). Page đếm từ 1, mỗi trang VisitService.PageSize dòng.</summary>
public sealed record VisitFilter(DateOnly? From, DateOnly? To, int? BranchId, Guid? RepId, VisitFlags? Flag, VisitStatus? Status, bool IncludeCancelled, int Page = 1,
    bool? Sold = null, EntryMode? Mode = null);

public sealed record VisitRow(int Id, DateTime VisitedAtUtc, string RepName, string BranchName, string OutletName,
    string ResultLabel, int Quantity, decimal Amount, IReadOnlyList<string> FlagLabels, bool IsCancelled, bool IsDayClosed, EntryMode Mode, VisitStatus Status, Guid? PhotoId);

/// <summary>Số đếm ở dải ô số của A3 trong khoảng ngày đang xem (không tính phiếu hủy).</summary>
public sealed record VisitCounts(int All, int Sold, int Far, int Backfilled, int NeedsFix);

public partial class VisitService
{
    public const int PageSize = 25;
    public const string OnlyCorrectors = "Chỉ Tổng hợp hoặc Trưởng phòng sửa được phiếu đã chốt";
    public const string NeedCorrectReason = "Phải ghi lý do sửa";
    public const string MonthClosed = "Tháng đã chốt sổ, không sửa được";
    public const string NotClosedYet = "Ngày này chưa chốt, chuyên viên tự sửa được.";

    /// <summary>
    /// Tổng hợp hoặc Trưởng phòng sửa phiếu của ngày đã chốt (BR-41, BR-54): bắt buộc lý do, kiểm lại tồn (BR-25), từ chối khi tháng đã chốt sổ.
    /// Nhật ký ghi số cũ, số mới, lý do (BR-61). Trả null khi sửa được, không thì câu báo.
    /// </summary>
    public async Task<string?> CorrectAfterCloseAsync(UserScope s, int visitId, VisitCorrection c, string? reason)
    {
        if (!s.Can(Perm.DataCorrect)) return OnlyCorrectors;
        reason = Clean(reason, 500);
        if (reason is null) return NeedCorrectReason;
        var found = await Query(s).Where(v => v.Id == visitId && !v.IsCancelled).Select(v => new { v.RepId, v.BusinessDate }).FirstOrDefaultAsync();
        if (found is null) return NotFound;
        if (await periods.IsMonthClosedAsync(found.BusinessDate)) return MonthClosed;
        if (!await dayClose.IsClosedAsync(found.RepId, found.BusinessDate)) return NotClosedYet;

        await using var tx = await db.Database.BeginTransactionAsync();
        await RepLock.AcquireAsync(db, found.RepId);
        var visit = await db.Visits.Include(v => v.Lines).SingleAsync(v => v.Id == visitId);
        var result = c.Result ?? visit.Result;
        var input = c.Lines ?? visit.Lines.Select(l => new VisitLineInput(l.ProductId, l.Quantity)).ToList();
        var (lines, error) = await ValidateContentAsync(result, input, c.NoSaleReasonId ?? visit.NoSaleReasonId, c.Note ?? visit.Note, default);
        if (error is not null) return error.Error;
        var returned = visit.Status == VisitStatus.Saved ? visit.Lines.ToDictionary(l => l.ProductId, l => l.Quantity) : null;
        if (await CheckStockAsync(visit.RepId, lines, returned, default) is { } stockError) return stockError;

        ApplyContent(visit, result, lines, c.NoSaleReasonId ?? visit.NoSaleReasonId, c.Note ?? visit.Note);
        if (Clean(c.Explanation, 500) is { } explanation) visit.Explanation = explanation;
        (visit.Status, visit.NeedsFixReason) = (VisitStatus.Saved, null);
        audit.Reason = reason;
        await db.SaveChangesAsync();
        await tx.CommitAsync();
        return null;
    }

    private IQueryable<Visit> Filtered(UserScope s, VisitFilter f)
    {
        var q = Query(s).AsNoTracking();
        if (f.From is { } from) q = q.Where(v => v.BusinessDate >= from);
        if (f.To is { } to) q = q.Where(v => v.BusinessDate <= to);
        if (f.BranchId is { } b) q = q.Where(v => v.Rep.BranchId == b);
        if (f.RepId is { } r) q = q.Where(v => v.RepId == r);
        if (!f.IncludeCancelled) q = q.Where(v => !v.IsCancelled);
        return q;
    }

    /// <summary>Bảng phiếu đơn văn phòng (A3): lọc theo ngày, phân hiệu, chuyên viên, cờ, trạng thái; trong phạm vi người xem (BR-51..53). Mới nhất trước.</summary>
    public async Task<(IReadOnlyList<VisitRow> Rows, int Total)> ListAsync(UserScope s, VisitFilter f)
    {
        var q = Filtered(s, f);
        if (f.Flag is { } flag and not VisitFlags.None) q = q.Where(v => (v.Flags & flag) == flag);
        if (f.Status is { } st) q = q.Where(v => v.Status == st);
        if (f.Sold is { } sold) q = q.Where(v => (v.Result == VisitResult.Sold) == sold);
        if (f.Mode is { } mode) q = q.Where(v => v.EntryMode == mode);
        var total = await q.CountAsync();
        var page = Math.Max(1, f.Page);
        var rows = await q.OrderByDescending(v => v.VisitedAtUtc).ThenByDescending(v => v.Id).Skip((page - 1) * PageSize).Take(PageSize)
            .Select(v => new
            {
                v.Id, v.VisitedAtUtc, v.RepId, v.BusinessDate, Rep = v.Rep.FullName, Branch = v.Rep.Branch != null ? v.Rep.Branch.Name : "", Outlet = v.Outlet.Name,
                v.Result, Reason = v.NoSaleReason != null ? v.NoSaleReason.Name : null, Qty = v.Lines.Sum(l => (int?)l.Quantity) ?? 0, v.TotalAmount, v.Flags,
                v.IsCancelled, v.EntryMode, v.Status, v.PhotoId,
                Closed = db.DayCloses.Any(d => d.RepId == v.RepId && d.BusinessDate == v.BusinessDate),
            }).ToListAsync();
        return (rows.Select(v => new VisitRow(v.Id, v.VisitedAtUtc, v.Rep, v.Branch, v.Outlet,
            v.Result == VisitResult.Sold ? "Có bán" : v.Reason is { } why ? $"Không bán, {why.ToLower(CultureInfo.GetCultureInfo("vi-VN"))}" : "Không bán",
            v.Qty, v.TotalAmount, VisitFlagLabels.All(v.Flags, v.EntryMode, v.Status), v.IsCancelled, v.Closed, v.EntryMode, v.Status, v.PhotoId)).ToList(), total);
    }

    /// <summary>Số đếm cho dải ô số A3 theo ngày, phân hiệu, chuyên viên của bộ lọc (bỏ qua cờ, trạng thái đang chọn).</summary>
    public async Task<VisitCounts> CountsAsync(UserScope s, VisitFilter f)
    {
        var q = Filtered(s, f with { IncludeCancelled = false });
        var c = (await q.GroupBy(v => 1).Select(g => new
        {
            All = g.Count(), Sold = g.Count(v => v.Result == VisitResult.Sold), Far = g.Count(v => (v.Flags & VisitFlags.FarFromOutlet) != 0),
            Back = g.Count(v => v.EntryMode == EntryMode.Backfilled), Fix = g.Count(v => v.Status == VisitStatus.NeedsFix),
        }).ToListAsync()).SingleOrDefault();
        return c is null ? new(0, 0, 0, 0, 0) : new(c.All, c.Sold, c.Far, c.Back, c.Fix);
    }
}
