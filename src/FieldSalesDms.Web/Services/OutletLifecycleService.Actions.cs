using FieldSalesDms.Web.Domain;
using FieldSalesDms.Web.Services.Lifecycle;
using Microsoft.EntityFrameworkCore;

namespace FieldSalesDms.Web.Services;

/// <summary>Đề xuất đóng cửa đang chờ Giám sát xác nhận (A19, Việc cần làm).</summary>
public sealed record ClosureRequest(int RequestId, int OutletId, string OutletCode, string OutletName, Guid RepId, string RepName,
    DateTime RequestedAtUtc, Guid? PhotoId, string? Reason);

/// <summary>
/// Thao tác vòng đời (BR-132, 136, 137, 138, 160): có đơn thì lên ngay, báo và xác nhận đóng cửa, lưu trữ, khôi phục, mở lại.
/// Đóng cửa, lưu trữ, khôi phục, mở lại là việc đặt tay của văn phòng: sửa điểm bán qua nhật ký sửa đổi, có lý do, có dòng lịch sử giai đoạn.
/// Quyền: chuyên viên phụ trách báo đóng cửa; các việc còn lại cần quyền duyệt điểm bán (Perm.OutletsVerify), trong phạm vi.
/// </summary>
public partial class OutletLifecycleService
{
    public const string NotFound = "Không tìm thấy điểm bán.";
    public const string NoPermission = "Bạn không có quyền xác nhận việc này.";
    public const string NeedReason = "Phải ghi lý do.";
    public const string NeedClosePhoto = "Cần chụp ảnh cửa hàng đã đóng.";
    public const string BadPhoto = "Ảnh không hợp lệ, hãy chụp lại.";
    public const string AlreadyReported = "Đã báo đóng cửa, đang chờ Giám sát xác nhận.";
    public const string AlreadyClosed = "Điểm bán này đã đóng cửa hoặc đã lưu trữ.";
    public const string RequestHandled = "Đề xuất này đã được xử lý.";
    public const string OnlyProspect = "Chỉ lưu trữ được điểm Tiềm năng chưa mua hàng.";
    public const string NotArchived = "Điểm bán này không ở trạng thái lưu trữ.";
    public const string NotClosed = "Điểm bán này không ở trạng thái đóng cửa.";
    public const string DormantNeedsReason = "Điểm này lâu không lấy hàng, chọn lý do trước khi lưu.";

    /// <summary>BR-136: điểm Ngủ đông thì phiếu đơn tiếp theo phải chọn lý do (cả khi bán, câu hỏi mở 9).</summary>
    public static bool RequiresReason(Outlet outlet) => LifecycleRules.RequiresReason(outlet.LifecycleStage);

    /// <summary>
    /// Có đơn bán đã vào sổ (BR-160 "lên ngay"): đổi giai đoạn theo LifecycleRules.AfterSale, xóa chờ xuống, cập nhật lần mua đầu và gần nhất,
    /// Quay lại 30 ngày (BR-132), có lịch sử giai đoạn ghi người lập phiếu. VisitService gọi sau khi lưu phiếu, trong cùng giao dịch (kể cả phiếu gửi bù).
    /// Chỉ số ghi thẳng, không qua nhật ký (như lần ghé gần nhất).
    /// </summary>
    public async Task ApplySaleAsync(int outletId, Guid byUserId, DateTime visitedAtUtc, CancellationToken ct = default)
    {
        var o = await db.Outlets.AsNoTracking().Where(x => x.Id == outletId)
            .Select(x => new { x.LifecycleStage, x.FirstSaleAtUtc, x.LastSaleAtUtc, x.ComebackUntil }).SingleAsync(ct);
        var (stage, comeback) = LifecycleRules.AfterSale(o.LifecycleStage);
        var manual = o.LifecycleStage is LifecycleStage.Closed or LifecycleStage.Archived;
        var changed = stage != o.LifecycleStage;
        var now = clock.UtcNow;
        var until = comeback ? clock.BusinessDate(visitedAtUtc).AddDays(ComebackDays) : o.ComebackUntil;
        var last = o.LastSaleAtUtc is { } l && l > visitedAtUtc ? l : visitedAtUtc;
        var first = o.FirstSaleAtUtc is { } f && f < visitedAtUtc ? f : visitedAtUtc;

        await db.Outlets.Where(x => x.Id == outletId).ExecuteUpdateAsync(u => u
            .SetProperty(x => x.LastSaleAtUtc, last)
            .SetProperty(x => x.FirstSaleAtUtc, first)
            .SetProperty(x => x.LifecycleStage, stage)
            .SetProperty(x => x.PendingStage, x => manual ? x.PendingStage : null)
            .SetProperty(x => x.PendingSinceUtc, x => manual ? x.PendingSinceUtc : null)
            .SetProperty(x => x.StageChangedAtUtc, x => changed ? now : x.StageChangedAtUtc)
            .SetProperty(x => x.ComebackUntil, until), ct);
        if (!changed) return;
        db.OutletStageHistories.Add(new OutletStageHistory
        {
            OutletId = outletId, FromStage = o.LifecycleStage, ToStage = stage, ChangedAtUtc = now, ChangedById = byUserId,
            Reason = comeback ? ComebackReason : SaleReason,
        });
        await db.SaveChangesAsync(ct);
    }

    /// <summary>Chuyên viên phụ trách báo điểm đã đóng cửa (BR-138): ảnh bắt buộc, giai đoạn chưa đổi tới khi Giám sát xác nhận.</summary>
    public async Task<string?> ReportClosureAsync(UserScope s, int outletId, Guid? photoId, string? reason)
    {
        if (!s.IsRep) return NotFound;
        var o = await scope.Outlets(s).AsNoTracking().FirstOrDefaultAsync(x => x.Id == outletId);
        if (o is null) return NotFound;
        if (o.LifecycleStage is LifecycleStage.Closed or LifecycleStage.Archived) return AlreadyClosed;
        if (await db.OutletChangeRequests.AnyAsync(r => r.OutletId == outletId && r.Kind == ChangeRequestKind.Close && r.Status == ChangeRequestStatus.Pending))
            return AlreadyReported;
        if (photoId is not { } pid) return NeedClosePhoto;
        var usable = await db.Photos.AnyAsync(p => p.Id == pid && p.RepId == s.UserId
            && (p.Kind == PhotoKind.Other || p.Kind == PhotoKind.OutletFront || p.Kind == PhotoKind.VisitCheckIn));
        if (!usable || await db.OutletChangeRequests.AnyAsync(r => r.PhotoId == pid) || await db.Visits.AnyAsync(v => v.PhotoId == pid)
            || await db.Outlets.AnyAsync(x => x.FrontPhotoId == pid)) return BadPhoto;
        db.OutletChangeRequests.Add(new OutletChangeRequest
        {
            OutletId = outletId, RequestedById = s.UserId, RequestedAtUtc = clock.UtcNow, Kind = ChangeRequestKind.Close,
            Status = ChangeRequestStatus.Pending, PhotoId = pid, Reason = Clean(reason, 500),
        });
        await db.SaveChangesAsync();
        return null;
    }

    /// <summary>Đề xuất đóng cửa đang chờ, trong phạm vi người xem, cũ trước.</summary>
    public async Task<IReadOnlyList<ClosureRequest>> PendingClosuresAsync(UserScope s) =>
        await db.OutletChangeRequests.AsNoTracking()
            .Where(r => r.Kind == ChangeRequestKind.Close && r.Status == ChangeRequestStatus.Pending && scope.Outlets(s).Any(o => o.Id == r.OutletId))
            .OrderBy(r => r.RequestedAtUtc)
            .Select(r => new ClosureRequest(r.Id, r.OutletId, r.Outlet.Code, r.Outlet.Name, r.RequestedById,
                db.Users.Where(u => u.Id == r.RequestedById).Select(u => u.FullName).FirstOrDefault() ?? "", r.RequestedAtUtc, r.PhotoId, r.Reason))
            .ToListAsync();

    /// <summary>Giám sát xác nhận đóng cửa (BR-138): Đóng cửa, ngày đóng, lý do; điểm ra khỏi gợi ý, kế hoạch, mẫu số độ phủ.</summary>
    public async Task<string?> ConfirmClosureAsync(UserScope s, int changeRequestId, string? note)
    {
        if (!s.Can(Perm.OutletsVerify)) return NoPermission;
        var (req, error) = await FindClosureAsync(s, changeRequestId);
        if (req is null) return error;
        var o = req.Outlet;
        if (o.LifecycleStage is LifecycleStage.Closed or LifecycleStage.Archived) return AlreadyClosed;
        var now = clock.UtcNow;
        note = Clean(note, 500);
        AddHistory(o, LifecycleStage.Closed, s.UserId, now, "Xác nhận đóng cửa");
        (o.LifecycleStage, o.PendingStage, o.PendingSinceUtc, o.StageChangedAtUtc) = (LifecycleStage.Closed, null, null, now);
        (o.ClosedAtUtc, o.ClosedReason) = (now, req.Reason ?? note ?? "Chuyên viên báo đóng cửa");
        (req.Status, req.ReviewedById, req.ReviewedAtUtc, req.ReviewNote) = (ChangeRequestStatus.Approved, s.UserId, now, note);
        audit.Reason = note is null ? "Xác nhận đóng cửa" : $"Xác nhận đóng cửa: {note}";
        await db.SaveChangesAsync();
        return null;
    }

    /// <summary>Giám sát không đồng ý đóng cửa: bắt buộc ghi lý do, điểm giữ nguyên.</summary>
    public async Task<string?> RejectClosureAsync(UserScope s, int changeRequestId, string? note)
    {
        if (!s.Can(Perm.OutletsVerify)) return NoPermission;
        note = Clean(note, 500);
        if (note is null) return NeedReason;
        var (req, error) = await FindClosureAsync(s, changeRequestId);
        if (req is null) return error;
        (req.Status, req.ReviewedById, req.ReviewedAtUtc, req.ReviewNote) = (ChangeRequestStatus.Rejected, s.UserId, clock.UtcNow, note);
        audit.Reason = note;
        await db.SaveChangesAsync();
        return null;
    }

    /// <summary>Giám sát lưu trữ điểm Tiềm năng không chuyển đổi (BR-137). Chỉ từ Tiềm năng, bắt buộc lý do.</summary>
    public async Task<string?> ArchiveAsync(UserScope s, int outletId, string? reason)
    {
        if (!s.Can(Perm.OutletsVerify)) return NoPermission;
        reason = Clean(reason, 300);
        if (reason is null) return NeedReason;
        var o = await scope.Outlets(s).FirstOrDefaultAsync(x => x.Id == outletId);
        if (o is null) return NotFound;
        if (o.LifecycleStage != LifecycleStage.Prospect) return OnlyProspect;
        var now = clock.UtcNow;
        AddHistory(o, LifecycleStage.Archived, s.UserId, now, reason);
        (o.LifecycleStage, o.PendingStage, o.PendingSinceUtc, o.StageChangedAtUtc, o.ArchiveSuggestedOn) = (LifecycleStage.Archived, null, null, now, null);
        audit.Reason = reason;
        await db.SaveChangesAsync();
        return null;
    }

    /// <summary>Khôi phục điểm Lưu trữ: giai đoạn tính lại từ lịch sử mua, chỉ số tính lại ngay.</summary>
    public Task<string?> RestoreAsync(UserScope s, int outletId, string? reason) => ReactivateAsync(s, outletId, reason, LifecycleStage.Archived, NotArchived);

    /// <summary>Mở lại điểm Đóng cửa (câu hỏi mở 23): bắt buộc lý do, xóa ngày và lý do đóng, giai đoạn tính lại từ lịch sử mua.</summary>
    public Task<string?> ReopenAsync(UserScope s, int outletId, string? reason) => ReactivateAsync(s, outletId, reason, LifecycleStage.Closed, NotClosed);

    private async Task<string?> ReactivateAsync(UserScope s, int outletId, string? reason, LifecycleStage from, string wrongStage)
    {
        if (!s.Can(Perm.OutletsVerify)) return NoPermission;
        reason = Clean(reason, 300);
        if (reason is null) return NeedReason;
        var o = await scope.Outlets(s).FirstOrDefaultAsync(x => x.Id == outletId);
        if (o is null) return NotFound;
        if (o.LifecycleStage != from) return wrongStage;

        var today = clock.BusinessDate(clock.UtcNow);
        var settingsNow = await LoadSettingsAsync();
        var data = await LoadBatchAsync([outletId], today, default);
        var row = data.Outlets.Single() with { Stage = LifecycleStage.Prospect, PendingStage = null, PendingSinceUtc = null };
        var target = Compute(row, data, today, settingsNow).Outcome.Stage;

        var now = clock.UtcNow;
        await using var tx = db.Database.CurrentTransaction is null ? await db.Database.BeginTransactionAsync() : null;
        AddHistory(o, target, s.UserId, now, reason);
        (o.LifecycleStage, o.PendingStage, o.PendingSinceUtc, o.StageChangedAtUtc) = (target, null, null, now);
        if (from == LifecycleStage.Closed) (o.ClosedAtUtc, o.ClosedReason) = (null, null);
        audit.Reason = reason;
        await db.SaveChangesAsync();
        await RecomputeOutletsAsync([outletId], today, settingsNow);
        if (tx is not null) await tx.CommitAsync();
        return null;
    }

    private async Task<(OutletChangeRequest? Request, string? Error)> FindClosureAsync(UserScope s, int changeRequestId)
    {
        var req = await db.OutletChangeRequests.Include(r => r.Outlet)
            .FirstOrDefaultAsync(r => r.Id == changeRequestId && r.Kind == ChangeRequestKind.Close && scope.Outlets(s).Any(o => o.Id == r.OutletId));
        if (req is null) return (null, NotFound);
        return req.Status != ChangeRequestStatus.Pending ? (null, RequestHandled) : (req, null);
    }

    private void AddHistory(Outlet o, LifecycleStage to, Guid by, DateTime now, string reason) =>
        db.OutletStageHistories.Add(new OutletStageHistory { OutletId = o.Id, FromStage = o.LifecycleStage, ToStage = to, ChangedAtUtc = now, ChangedById = by, Reason = reason });

    private static string? Clean(string? v, int max)
    {
        var t = v?.Trim();
        return string.IsNullOrEmpty(t) ? null : t.Length > max ? t[..max] : t;
    }
}
