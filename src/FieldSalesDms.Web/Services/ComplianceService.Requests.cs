using System.Globalization;
using FieldSalesDms.Web.Domain;
using Microsoft.EntityFrameworkCore;

namespace FieldSalesDms.Web.Services;

/// <summary>Khóa của một dòng hồ sơ thiếu, gửi từ màn Hồ sơ cần xử lý (dạng chữ "Issue|RepId|EntityType|EntityId").</summary>
public sealed record ComplianceItemRef(ComplianceIssue Issue, Guid RepId, string EntityType, string EntityId)
{
    public static ComplianceItemRef Of(ComplianceItem i) => new(i.Issue, i.RepId, i.EntityType, i.EntityId);
    public string Encode() => $"{Issue}|{RepId:N}|{EntityType}|{EntityId}";

    public static ComplianceItemRef? Parse(string? s)
    {
        var p = (s ?? "").Split('|');
        return p.Length == 4 && Enum.TryParse<ComplianceIssue>(p[0], out var issue) && Enum.IsDefined(issue) && Guid.TryParse(p[1], out var rep)
            && p[2].Length is > 0 and <= 40 && p[3].Length is > 0 and <= 40 ? new(issue, rep, p[2], p[3]) : null;
    }
}

/// <summary>
/// Phần chuyên viên bổ sung (BR-71). Chỉ ô đúng loại yêu cầu được dùng: PhotoId (ảnh đã gửi qua /field/photos), SignaturePng ("data:image/png;base64,…"),
/// Explanation, OutletChanges (Name, OwnerName, Phone, Address → đề xuất sửa, Giám sát duyệt BR-57), Note.
/// </summary>
public sealed record SupplementResponse(Guid? PhotoId = null, string? SignaturePng = null, string? Explanation = null,
    IReadOnlyDictionary<string, string?>? OutletChanges = null, string? Note = null);

/// <summary>Một yêu cầu bổ sung để hiện ở A21 và F13.</summary>
public sealed record SupplementRow(int Id, Guid RepId, string RepName, int? BranchId, string BranchName, ComplianceIssue Issue, SupplementKind Kind, string Subject, string Message,
    DateOnly DueDate, SupplementStatus Status, bool IsOverdue, DateTime CreatedAtUtc, DateTime? RespondedAtUtc, string? ResponseNote, Guid? ResponsePhotoId, string? ReturnNote,
    DateTime? EscalatedAtUtc, string EntityType, string EntityId);

public enum SupplementFilter { Waiting, Responded, Closed, Overdue, All }

public partial class ComplianceService
{
    public const string RespondedReason = "Bổ sung theo yêu cầu";
    public const string CannotManage = "Chỉ Bộ phận tổng hợp hoặc Trưởng phòng được gửi và xử lý yêu cầu bổ sung.";
    public const string NotFound = "Không tìm thấy yêu cầu bổ sung này.";
    public const string NeedReturnNote = "Phải ghi lý do trả lại.";
    public const string OnlyRespondedCanReturn = "Chỉ trả lại được yêu cầu chuyên viên đã bổ sung.";
    public const string AlreadyClosed = "Yêu cầu này đã đóng.";
    public const string NotWaiting = "Yêu cầu này không còn chờ bổ sung.";
    public const string BadDueDate = "Hạn bổ sung phải từ hôm nay trở đi.";
    public const string NothingSelected = "Chưa chọn hồ sơ nào.";

    public static string NeedOf(SupplementKind k) => k switch
    {
        SupplementKind.Photo => "Yêu cầu này cần chụp ảnh.",
        SupplementKind.Explanation => "Yêu cầu này cần ghi giải trình.",
        SupplementKind.Signature => "Yêu cầu này cần ký tay.",
        SupplementKind.OutletInfo => "Yêu cầu này cần sửa thông tin điểm bán hoặc ghi chú.",
        _ => "",
    };

    /// <summary>Lời nhắn soạn sẵn theo loại hồ sơ.</summary>
    public static string DefaultMessage(ComplianceIssue i) => i switch
    {
        ComplianceIssue.MissingPhoto => "Chụp bổ sung ảnh xác nhận tại điểm bán.",
        ComplianceIssue.LocationUnexplained => "Ghi giải trình vì sao phiếu không đúng vị trí điểm bán.",
        ComplianceIssue.ReceiptPending => "Chụp lại ảnh phiếu xuất của nhà phân phối cho rõ số.",
        ComplianceIssue.DayNotClosed => "Ký xác nhận chốt ngày.",
        ComplianceIssue.PlanNotSubmitted => "Lập và trình kế hoạch tuần.",
        ComplianceIssue.OutletIncomplete => "Bổ sung thông tin điểm bán: số điện thoại, giấy phép bán lẻ.",
        ComplianceIssue.StockCountMissing => "Nộp kiểm kê cuối tháng.",
        ComplianceIssue.SettlementOpen => "Ký xác nhận đối chiếu tháng.",
        ComplianceIssue.SignedReportMissing => "Tải ảnh báo cáo bán hàng tháng đã ký, đóng dấu.",
        _ => "",
    };

    /// <summary>
    /// Gửi yêu cầu bổ sung hàng loạt (BR-71): bỏ qua dòng đã có yêu cầu đang mở, dòng không thấy được hoặc chứng từ không của chuyên viên đó.
    /// Hạn mặc định hôm nay + SupplementDueDays. Trả các yêu cầu vừa tạo.
    /// </summary>
    public async Task<IReadOnlyList<SupplementRequest>> CreateRequestsAsync(UserScope s, IReadOnlyList<ComplianceItemRef> items, string? message = null, DateOnly? dueDate = null,
        CancellationToken ct = default)
    {
        s.Require(Perm.ComplianceManage, CannotManage);
        var today = clock.BusinessDate(clock.UtcNow);
        var due = dueDate ?? today.AddDays(await settings.GetIntAsync("SupplementDueDays", 3));
        if (due < today) throw new ArgumentException(BadDueDate);
        var text = Clean(message, 500);

        var repIds = items.Select(i => i.RepId).Distinct().ToList();
        var visible = (await scope.Reps(s).Where(u => repIds.Contains(u.Id)).Select(u => u.Id).ToListAsync(ct)).ToHashSet();
        var active = (await db.SupplementRequests.AsNoTracking()
            .Where(r => repIds.Contains(r.RepId) && (r.Status == SupplementStatus.Open || r.Status == SupplementStatus.Responded || r.Status == SupplementStatus.Returned))
            .Select(r => new { r.RepId, r.CheckCode, r.EntityType, r.EntityId }).ToListAsync(ct))
            .Select(r => (r.RepId, r.CheckCode, r.EntityType, r.EntityId)).ToHashSet();

        var created = new List<SupplementRequest>();
        foreach (var i in items.DistinctBy(i => (i.RepId, i.Issue, i.EntityType, i.EntityId)))
        {
            if (!visible.Contains(i.RepId) || active.Contains((i.RepId, i.Issue, i.EntityType, i.EntityId))) continue;
            if (await DescribeAsync(i, ct) is not { } subject) continue;
            created.Add(new SupplementRequest
            {
                RepId = i.RepId, CheckCode = i.Issue, EntityType = i.EntityType, EntityId = i.EntityId, Subject = subject, Message = text ?? DefaultMessage(i.Issue),
                DueDate = due, Status = SupplementStatus.Open, CreatedById = s.UserId, CreatedAtUtc = clock.UtcNow,
            });
        }
        if (created.Count == 0) return created;
        db.SupplementRequests.AddRange(created);
        await db.SaveChangesAsync(ct);
        return created;
    }

    /// <summary>Chữ "chứng từ liên quan" của yêu cầu; null khi chứng từ không có hoặc không thuộc chuyên viên đó.</summary>
    private async Task<string?> DescribeAsync(ComplianceItemRef i, CancellationToken ct)
    {
        int.TryParse(i.EntityId, NumberStyles.None, CultureInfo.InvariantCulture, out var id);
        DateOnly.TryParseExact(i.EntityId, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var day);
        var month = DateOnly.TryParseExact(i.EntityId + "-01", "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var m) ? m : default;
        switch (i.EntityType)
        {
            case "Visit":
                var v = await db.Visits.AsNoTracking().Where(x => x.Id == id && x.RepId == i.RepId).Select(x => new { Outlet = x.Outlet.Name, x.BusinessDate }).FirstOrDefaultAsync(ct);
                return v is null ? null : $"Phiếu đơn {v.Outlet} · {Dm(v.BusinessDate)}";
            case "StockReceipt":
                var r = await db.StockReceipts.AsNoTracking().Where(x => x.Id == id && x.RepId == i.RepId).Select(x => new { D = x.Distributor.Name, x.BusinessDate }).FirstOrDefaultAsync(ct);
                return r is null ? null : $"Phiếu nhận {r.D} · {Dm(r.BusinessDate)}";
            case "Outlet":
                var o = await db.Outlets.AsNoTracking().Where(x => x.Id == id && x.AssignedRepId == i.RepId).Select(x => x.Name).FirstOrDefaultAsync(ct);
                return o is null ? null : $"Điểm bán {o}";
            case "DayClose" when day != default: return $"Ngày {Dm(day)}";
            case "WeeklyPlan" when day != default: return $"Kế hoạch tuần {Dm(day)}";
            case "StockCount" when month != default: return $"Kiểm kê tháng {month.Month:00}/{month.Year}";
            case "MonthlySettlement" when month != default: return $"Đối chiếu tháng {month.Month:00}/{month.Year}";
            case "SignedReport" when month != default: return $"Báo cáo bán hàng tháng {month.Month:00}/{month.Year}";
            default: return null;
        }
    }

    /// <summary>Ngày nghiệp vụ của chứng từ liên quan, để chặn bổ sung khi tháng đã chốt sổ (BR-75). Không xác định (điểm bán) thì null.</summary>
    private async Task<DateOnly?> DocumentDateAsync(SupplementRequest r, CancellationToken ct)
    {
        int.TryParse(r.EntityId, NumberStyles.None, CultureInfo.InvariantCulture, out var id);
        return r.EntityType switch
        {
            "Visit" => await db.Visits.Where(x => x.Id == id).Select(x => (DateOnly?)x.BusinessDate).FirstOrDefaultAsync(ct),
            "StockReceipt" => await db.StockReceipts.Where(x => x.Id == id).Select(x => (DateOnly?)x.BusinessDate).FirstOrDefaultAsync(ct),
            "DayClose" or "WeeklyPlan" => DateOnly.TryParseExact(r.EntityId, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var d) ? d : null,
            "StockCount" or "MonthlySettlement" or "SignedReport" =>
                DateOnly.TryParseExact(r.EntityId + "-01", "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var m) ? MonthClose.LastDay(m.Year, m.Month) : null,
            _ => null,
        };
    }

    /// <summary>
    /// Chuyên viên bổ sung (BR-71): chỉ ghi đúng trường của loại yêu cầu, bỏ qua khóa chốt ngày (BR-41) nhưng không bỏ qua khóa tháng (BR-75, ném MonthLockedException).
    /// Nhật ký ghi lý do "Bổ sung theo yêu cầu". Trả null khi xong, không thì câu báo.
    /// </summary>
    public async Task<string?> RespondAsync(UserScope s, int requestId, SupplementResponse resp, CancellationToken ct = default)
    {
        var r = await db.SupplementRequests.FirstOrDefaultAsync(x => x.Id == requestId, ct);
        if (r is null || r.RepId != s.UserId) throw new ForbiddenException(NotFound);
        if (r.Status is not (SupplementStatus.Open or SupplementStatus.Returned)) return NotWaiting;
        if (await DocumentDateAsync(r, ct) is { } date && await periods.IsMonthClosedAsync(date)) throw new MonthLockedException(date.Year, date.Month);

        var kind = SupplementRequest.KindOf(r.CheckCode);
        int.TryParse(r.EntityId, NumberStyles.None, CultureInfo.InvariantCulture, out var id);
        var note = Clean(resp.Note, 500);
        switch (kind)
        {
            case SupplementKind.Photo:
            {
                if (resp.PhotoId is not { } photoId) return NeedOf(kind);
                var photo = await db.Photos.AsNoTracking().FirstOrDefaultAsync(p => p.Id == photoId && p.RepId == s.UserId, ct);
                if (photo is null || photo.Kind == PhotoKind.Signature || await photos.IsAttachedAsync(photoId)) return "Ảnh không dùng được, hãy chụp lại.";
                if (r.EntityType == "Visit")
                {
                    var v = await db.Visits.FirstOrDefaultAsync(x => x.Id == id && x.RepId == s.UserId, ct);
                    if (v is null) return NotFound;
                    v.PhotoId = photoId;
                }
                else if (r.EntityType == "StockReceipt")
                {
                    var rc = await db.StockReceipts.FirstOrDefaultAsync(x => x.Id == id && x.RepId == s.UserId, ct);
                    if (rc is null) return NotFound;
                    rc.DocumentPhotoId = photoId;
                    if (rc.CheckStatus == ReceiptCheckStatus.NeedsSupplement) rc.CheckStatus = ReceiptCheckStatus.Pending; // Tổng hợp kiểm tra lại
                }
                r.ResponsePhotoId = photoId;
                break;
            }
            case SupplementKind.Explanation:
            {
                var text = Clean(resp.Explanation, 500);
                if (text is null) return NeedOf(kind);
                var v = await db.Visits.FirstOrDefaultAsync(x => x.Id == id && x.RepId == s.UserId, ct);
                if (v is null) return NotFound;
                v.Explanation = text;
                note ??= text;
                break;
            }
            case SupplementKind.Signature:
            {
                if (DayCloseService.ParsePng(resp.SignaturePng) is not { } png) return NeedOf(kind);
                if (!DateOnly.TryParseExact(r.EntityId, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var day)) return NotFound;
                var sig = await photos.SaveSignatureAsync(s, png, ct);
                if (!sig.Ok) return sig.Error;
                var close = await db.DayCloses.FirstOrDefaultAsync(c => c.RepId == s.UserId && c.BusinessDate == day, ct);
                if (close is null)
                {
                    // Ngày quá cửa sổ chốt bình thường (BackfillMaxDays): chốt bù kèm chữ ký, ghi là chốt muộn
                    var summary = await dayClose.GetSummaryAsync(s.UserId, day);
                    var now = clock.UtcNow;
                    db.DayCloses.Add(new DayClose
                    {
                        RepId = s.UserId, BusinessDate = day, ClosedAtUtc = now, IsLate = true, SignaturePhotoId = sig.Value!.Id,
                        Summary = System.Text.Json.JsonSerializer.Serialize(summary with { IsClosed = true, ClosedAt = now }),
                    });
                }
                else close.SignaturePhotoId = sig.Value!.Id;
                r.ResponsePhotoId = sig.Value!.Id;
                break;
            }
            case SupplementKind.OutletInfo:
            {
                var changes = (resp.OutletChanges ?? new Dictionary<string, string?>()).Where(c => !string.IsNullOrWhiteSpace(c.Value)).ToDictionary();
                if (changes.Count == 0 && note is null) return NeedOf(kind);
                if (changes.Count > 0 && await outlets.ProposeChangeAsync(s, id, changes) is { } error && (error != OutletService.NothingChanged || note is null)) return error;
                break;
            }
        }
        r.Status = SupplementStatus.Responded;
        r.RespondedAtUtc = clock.UtcNow;
        r.ResponseNote = note;
        audit.Reason = RespondedReason;
        await db.SaveChangesAsync(ct);
        return null;
    }

    /// <summary>Tổng hợp xem phần bổ sung đạt thì đóng (BR-71).</summary>
    public async Task<string?> CloseAsync(UserScope s, int id, CancellationToken ct = default)
    {
        s.Require(Perm.ComplianceManage, CannotManage);
        var r = await scope.ByRep(s, db.SupplementRequests).FirstOrDefaultAsync(x => x.Id == id, ct);
        if (r is null) return NotFound;
        if (r.Status == SupplementStatus.Closed) return AlreadyClosed;
        (r.Status, r.ClosedById, r.ClosedAtUtc) = (SupplementStatus.Closed, s.UserId, clock.UtcNow);
        await db.SaveChangesAsync(ct);
        return null;
    }

    /// <summary>Trả lại phần bổ sung chưa đạt, bắt buộc lý do; hạn mới tính từ hôm nay (BR-71).</summary>
    public async Task<string?> ReturnAsync(UserScope s, int id, string? note, CancellationToken ct = default)
    {
        s.Require(Perm.ComplianceManage, CannotManage);
        if (Clean(note, 500) is not { } why) return NeedReturnNote;
        var r = await scope.ByRep(s, db.SupplementRequests).FirstOrDefaultAsync(x => x.Id == id, ct);
        if (r is null) return NotFound;
        if (r.Status != SupplementStatus.Responded) return OnlyRespondedCanReturn;
        r.Status = SupplementStatus.Returned;
        r.ReturnNote = why;
        r.DueDate = clock.BusinessDate(clock.UtcNow).AddDays(await settings.GetIntAsync("SupplementDueDays", 3));
        r.EscalatedAtUtc = null;
        await db.SaveChangesAsync(ct);
        return null;
    }

    /// <summary>Quá hạn thêm 3 ngày mà chuyên viên chưa bổ sung thì đánh dấu báo Giám sát (BR-148). Chạy lại không đổi kết quả. Trả số yêu cầu vừa đánh dấu.</summary>
    public Task<int> EscalateOverdueAsync(DateOnly today, CancellationToken ct = default)
    {
        var limit = today.AddDays(-EscalateAfterDays);
        var now = clock.UtcNow;
        return db.SupplementRequests.Where(r => (r.Status == SupplementStatus.Open || r.Status == SupplementStatus.Returned) && r.EscalatedAtUtc == null && r.DueDate < limit)
            .ExecuteUpdateAsync(x => x.SetProperty(r => r.EscalatedAtUtc, now), ct);
    }

    public const int EscalateAfterDays = 3;

    /// <summary>Yêu cầu trong phạm vi người xem (A21), mới nhất trước.</summary>
    public async Task<IReadOnlyList<SupplementRow>> ListRequestsAsync(UserScope s, SupplementFilter f = SupplementFilter.All, int? branchId = null, Guid? repId = null,
        bool escalatedOnly = false, int? id = null, CancellationToken ct = default)
    {
        var today = clock.BusinessDate(clock.UtcNow);
        var q = scope.ByRep(s, db.SupplementRequests.AsNoTracking());
        if (id is { } one) q = q.Where(r => r.Id == one);
        if (branchId is { } b) q = q.Where(r => r.Rep.BranchId == b);
        if (repId is { } rid) q = q.Where(r => r.RepId == rid);
        if (escalatedOnly) q = q.Where(r => r.EscalatedAtUtc != null && (r.Status == SupplementStatus.Open || r.Status == SupplementStatus.Returned));
        q = f switch
        {
            SupplementFilter.Waiting => q.Where(r => (r.Status == SupplementStatus.Open || r.Status == SupplementStatus.Returned) && r.DueDate >= today),
            SupplementFilter.Overdue => q.Where(r => (r.Status == SupplementStatus.Open || r.Status == SupplementStatus.Returned) && r.DueDate < today),
            SupplementFilter.Responded => q.Where(r => r.Status == SupplementStatus.Responded),
            SupplementFilter.Closed => q.Where(r => r.Status == SupplementStatus.Closed),
            _ => q,
        };
        var rows = await q.OrderByDescending(r => r.CreatedAtUtc).ThenByDescending(r => r.Id).Take(500)
            .Select(r => new
            {
                r.Id, r.RepId, Rep = r.Rep.FullName, r.Rep.BranchId, Branch = r.Rep.Branch != null ? r.Rep.Branch.Name : "", r.CheckCode, r.Subject, r.Message, r.DueDate, r.Status,
                r.CreatedAtUtc, r.RespondedAtUtc, r.ResponseNote, r.ResponsePhotoId, r.ReturnNote, r.EscalatedAtUtc, r.EntityType, r.EntityId,
            }).ToListAsync(ct);
        return rows.Select(r => new SupplementRow(r.Id, r.RepId, r.Rep, r.BranchId, r.Branch, r.CheckCode, SupplementRequest.KindOf(r.CheckCode), r.Subject, r.Message, r.DueDate, r.Status,
            r.Status is SupplementStatus.Open or SupplementStatus.Returned && today > r.DueDate, r.CreatedAtUtc, r.RespondedAtUtc, r.ResponseNote, r.ResponsePhotoId, r.ReturnNote,
            r.EscalatedAtUtc, r.EntityType, r.EntityId)).ToList();
    }

    /// <summary>Một yêu cầu trong phạm vi người xem; chuyên viên chỉ thấy của mình. Null khi không thấy.</summary>
    public async Task<SupplementRow?> GetRequestAsync(UserScope s, int id, CancellationToken ct = default) =>
        (await ListRequestsAsync(s, SupplementFilter.All, id: id, ct: ct)).FirstOrDefault();

    /// <summary>Số yêu cầu chuyên viên đang phải làm (chờ hoặc bị trả lại) — huy hiệu trên màn Hôm nay (BR-71).</summary>
    public Task<int> OpenCountForRepAsync(UserScope s, CancellationToken ct = default) =>
        db.SupplementRequests.CountAsync(r => r.RepId == s.UserId && (r.Status == SupplementStatus.Open || r.Status == SupplementStatus.Returned), ct);

    /// <summary>F13: yêu cầu của chính chuyên viên còn phải làm, quá hạn lên trước rồi theo hạn.</summary>
    public async Task<IReadOnlyList<SupplementRow>> ForRepAsync(UserScope s, CancellationToken ct = default) =>
        (await ListRequestsAsync(s, SupplementFilter.All, repId: s.UserId, ct: ct))
            .Where(r => r.Status is SupplementStatus.Open or SupplementStatus.Returned).OrderByDescending(r => r.IsOverdue).ThenBy(r => r.DueDate).ThenBy(r => r.Id).ToList();

    /// <summary>Gắn mã yêu cầu đang mở vào từng dòng hồ sơ thiếu (để màn Hồ sơ cần xử lý ghi "Đã gửi").</summary>
    private async Task<List<ComplianceItem>> AttachOpenRequestsAsync(List<ComplianceItem> items, CancellationToken ct)
    {
        if (items.Count == 0) return items;
        var repIds = items.Select(i => i.RepId).Distinct().ToList();
        var open = (await db.SupplementRequests.AsNoTracking()
            .Where(r => repIds.Contains(r.RepId) && (r.Status == SupplementStatus.Open || r.Status == SupplementStatus.Responded || r.Status == SupplementStatus.Returned))
            .Select(r => new { r.Id, r.RepId, r.CheckCode, r.EntityType, r.EntityId }).ToListAsync(ct))
            .ToDictionary(r => (r.RepId, r.CheckCode, r.EntityType, r.EntityId), r => r.Id);
        return items.Select(i => open.TryGetValue((i.RepId, i.Issue, i.EntityType, i.EntityId), out var rid) ? i with { OpenRequestId = rid } : i).ToList();
    }

    /// <summary>Hạn bổ sung mặc định: hôm nay + SupplementDueDays.</summary>
    public async Task<DateOnly> DefaultDueAsync() => clock.BusinessDate(clock.UtcNow).AddDays(await settings.GetIntAsync("SupplementDueDays", 3));

    /// <summary>Đối chiếu tháng đã duyệt / tổng theo phân hiệu, trong phạm vi người xem (A15).</summary>
    public async Task<IReadOnlyDictionary<int, (int Approved, int Total)>> SettlementProgressAsync(UserScope s, int year, int month, CancellationToken ct = default)
    {
        var rows = await monthEnd.SettlementsAsync(year, month, ct);
        if (rows.Count == 0) return new Dictionary<int, (int, int)>();
        var ids = rows.Select(r => r.RepId).ToList();
        var branchOf = await scope.Reps(s).Where(u => ids.Contains(u.Id) && u.BranchId != null).Select(u => new { u.Id, u.BranchId }).ToDictionaryAsync(u => u.Id, u => u.BranchId!.Value, ct);
        return rows.Where(r => branchOf.ContainsKey(r.RepId)).GroupBy(r => branchOf[r.RepId])
            .ToDictionary(g => g.Key, g => (g.Count(r => r.Status == SettlementStatus.Approved), g.Count()));
    }

    private static string? Clean(string? s, int max) => string.IsNullOrWhiteSpace(s) ? null : s.Trim() is var t && t.Length > max ? t[..max] : s.Trim();
}
