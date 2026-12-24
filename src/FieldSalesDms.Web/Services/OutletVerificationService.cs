using System.Text.Json;
using FieldSalesDms.Web.Data;
using FieldSalesDms.Web.Domain;
using Microsoft.EntityFrameworkCore;

namespace FieldSalesDms.Web.Services;

/// <summary>Điểm có thể trùng với điểm đang xem. LastSaleAtUtc để Giám sát biết điểm nào đang có đơn.</summary>
public sealed record DuplicateCandidate(int OutletId, string Name, string? Phone, double? DistanceMeters, DuplicateReason Reason,
    string? OwnerName = null, string? RepName = null, Guid? FrontPhotoId = null, string? FrontPhotoPath = null, double? Lat = null, double? Lng = null,
    DateTime? LastSaleAtUtc = null, bool IsVerified = true)
{
    public string ReasonText => DuplicateRules.Describe(Reason, DistanceMeters);
}

/// <summary>Điểm bán chuyên viên thêm, chờ Giám sát xác minh (A19).</summary>
public sealed record UnverifiedOutlet(int Id, string Code, string Name, string? OwnerName, string? Phone, string? Address, string Commune, string? RepName,
    DateTime CreatedAtUtc, double? Lat, double? Lng, Guid? FrontPhotoId, string? FrontPhotoPath, IReadOnlyList<DuplicateCandidate> Candidates);

public sealed record FieldChange(string Field, string Label, string? Old, string? New, string? Current)
{
    public bool Conflict => Current != Old;
}

/// <summary>Đề xuất sửa thông tin của chuyên viên (BR-57). IsOverdue: chờ quá 3 ngày (lifecycle §3).</summary>
public sealed record ChangeRequestView(int Id, int OutletId, string OutletCode, string OutletName, string RepName, DateTime RequestedAtUtc, ChangeRequestKind Kind,
    IReadOnlyList<FieldChange> Changes, bool IsOverdue, bool HasConflict, Guid? PhotoId, string? Reason);

/// <summary>
/// Xác minh điểm bán mới, gộp điểm trùng, duyệt đề xuất sửa (A19, BR-57). Mọi việc ghi cần quyền duyệt điểm bán (Perm.OutletsVerify), trong phạm vi.
/// Gộp không xóa gì: điểm bị gộp đánh dấu MergedIntoId, phiếu đơn và kế hoạch chuyển sang điểm giữ lại, lịch sử giữ nguyên.
/// </summary>
public class OutletVerificationService(AppDbContext db, ScopeService scope, IClock clock, IAuditContext audit, OutletLifecycleService lifecycle)
{
    public const int OverdueDays = 3;
    public const string NotFound = "Không tìm thấy điểm bán.";
    public const string NoPermission = "Bạn không có quyền xác minh điểm bán.";
    public const string SameOutlet = "Chọn hai điểm bán khác nhau để gộp.";
    public const string AlreadyMerged = "Điểm bán này đã được gộp vào điểm khác.";
    public const string RequestNotFound = "Không tìm thấy đề xuất này.";
    public const string RequestHandled = "Đề xuất này đã được xử lý.";
    public const string NeedNote = "Phải ghi lý do từ chối.";
    public const string Conflict = "Thông tin điểm bán đã đổi sau khi chuyên viên đề xuất. Xem lại trước khi duyệt.";

    /// <summary>Các ô được áp khi duyệt đề xuất sửa; M4 hiện chỉ đề xuất Name, OwnerName, Phone, Address.</summary>
    public static readonly IReadOnlyDictionary<string, string> FieldLabels = new Dictionary<string, string>
    {
        ["Name"] = "Tên điểm bán", ["OwnerName"] = "Chủ điểm", ["Phone"] = "Số điện thoại", ["SecondaryPhone"] = "Số điện thoại phụ",
        ["Address"] = "Địa chỉ", ["RetailLicenseNo"] = "Số giấy phép", ["RetailLicenseExpiry"] = "Giấy phép hết hạn",
    };

    private DateOnly Today => clock.BusinessDate(clock.UtcNow);

    // ---------- Chờ xác minh ----------

    public async Task<IReadOnlyList<UnverifiedOutlet>> ListUnverifiedAsync(UserScope s)
    {
        var rows = await scope.Outlets(s).AsNoTracking().Where(o => !o.IsVerified)
            .OrderByDescending(o => o.CreatedAtUtc).ThenByDescending(o => o.Id).Take(200)
            .Select(o => new
            {
                o.Id, o.Code, o.Name, o.OwnerName, o.Phone, o.SecondaryPhone, o.Address, Commune = o.Commune.Name, Rep = o.AssignedRep!.FullName,
                o.CreatedAtUtc, o.Latitude, o.Longitude, o.FrontPhotoId, o.FrontPhotoPath,
            }).ToListAsync();
        if (rows.Count == 0) return [];
        var pool = await PoolAsync(s);
        return rows.Select(o => new UnverifiedOutlet(o.Id, o.Code, o.Name, o.OwnerName, o.Phone, o.Address, o.Commune, o.Rep, o.CreatedAtUtc,
            o.Latitude, o.Longitude, o.FrontPhotoId, o.FrontPhotoPath,
            Candidates(new OutletGeo(o.Id, o.Name, o.Phone, o.SecondaryPhone, o.Latitude, o.Longitude), pool))).ToList();
    }

    /// <summary>Điểm trong phạm vi có thể trùng với outletId: cùng số điện thoại trước, rồi theo khoảng cách.</summary>
    public async Task<IReadOnlyList<DuplicateCandidate>> FindDuplicatesAsync(UserScope s, int outletId)
    {
        var o = await scope.Outlets(s).AsNoTracking().Where(x => x.Id == outletId)
            .Select(x => new OutletGeo(x.Id, x.Name, x.Phone, x.SecondaryPhone, x.Latitude, x.Longitude)).FirstOrDefaultAsync();
        return o is null ? [] : Candidates(o, await PoolAsync(s));
    }

    private sealed record PoolRow(OutletGeo Geo, string? OwnerName, string? RepName, Guid? FrontPhotoId, string? FrontPhotoPath, DateTime? LastSaleAtUtc, bool IsVerified);

    private async Task<List<PoolRow>> PoolAsync(UserScope s) =>
        await scope.Outlets(s).AsNoTracking().Where(o => o.LifecycleStage != LifecycleStage.Archived)
            .Select(o => new PoolRow(new OutletGeo(o.Id, o.Name, o.Phone, o.SecondaryPhone, o.Latitude, o.Longitude), o.OwnerName, o.AssignedRep!.FullName,
                o.FrontPhotoId, o.FrontPhotoPath, o.LastSaleAtUtc, o.IsVerified))
            .ToListAsync();

    private static IReadOnlyList<DuplicateCandidate> Candidates(OutletGeo o, List<PoolRow> pool) =>
        pool.Where(p => p.Geo.Id != o.Id)
            .Select(p => (p, Reason: DuplicateRules.Match(o, p.Geo)))
            .Where(x => x.Reason is not null)
            .Select(x => new DuplicateCandidate(x.p.Geo.Id, x.p.Geo.Name, x.p.Geo.Phone, DuplicateRules.Distance(o, x.p.Geo), x.Reason!.Value,
                x.p.OwnerName, x.p.RepName, x.p.FrontPhotoId, x.p.FrontPhotoPath, x.p.Geo.Lat, x.p.Geo.Lng, x.p.LastSaleAtUtc, x.p.IsVerified))
            .OrderBy(c => c.Reason).ThenBy(c => c.DistanceMeters ?? double.MaxValue).Take(5).ToList();

    /// <summary>Giám sát đã kiểm ảnh, vị trí: đánh dấu đã xác minh (BR-57), có nhật ký.</summary>
    public async Task<string?> VerifyAsync(UserScope s, int outletId)
    {
        if (!s.Can(Perm.OutletsVerify)) return NoPermission;
        var o = await scope.Outlets(s).FirstOrDefaultAsync(x => x.Id == outletId);
        if (o is null) return NotFound;
        if (o.IsVerified) return null;
        (o.IsVerified, o.VerifiedById, o.VerifiedAtUtc) = (true, s.UserId, clock.UtcNow);
        audit.Reason = "Xác minh điểm bán";
        await db.SaveChangesAsync();
        return null;
    }

    /// <summary>
    /// Gộp điểm trùng nguồn → đích (BR-57), một giao dịch: chuyển phiếu đơn (mọi tháng, câu hỏi mở 12), điểm trong kế hoạch, đề xuất đang chờ sang đích;
    /// ô trống của đích lấy từ nguồn; nguồn đánh dấu đã gộp, giai đoạn Lưu trữ, có lịch sử; đóng tín hiệu của nguồn; đích được xác minh và tính lại chỉ số.
    /// </summary>
    public async Task<string?> MergeAsync(UserScope s, int sourceId, int targetId, string? reason)
    {
        if (!s.Can(Perm.OutletsVerify)) return NoPermission;
        if (sourceId == targetId) return SameOutlet;
        var pair = await db.Outlets.Where(o => o.Id == sourceId || o.Id == targetId).ToListAsync();
        var (src, dst) = (pair.FirstOrDefault(o => o.Id == sourceId), pair.FirstOrDefault(o => o.Id == targetId));
        if (src is null || dst is null) return NotFound;
        if (src.MergedIntoId is not null || dst.MergedIntoId is not null) return AlreadyMerged;
        if (await scope.Outlets(s).CountAsync(o => o.Id == sourceId || o.Id == targetId) != 2) return NotFound;

        reason = reason?.Trim() is { Length: > 0 } r ? (r.Length > 250 ? r[..250] : r) : null;
        var now = clock.UtcNow;
        var today = Today;
        audit.Reason = reason is null ? "Gộp điểm trùng" : "Gộp điểm trùng: " + reason;
        await using var tx = await db.Database.BeginTransactionAsync();

        foreach (var v in await db.Visits.Where(v => v.OutletId == sourceId).ToListAsync()) v.OutletId = targetId;
        foreach (var l in await db.LegacyMonthlySales.Where(l => l.OutletId == sourceId).ToListAsync()) l.OutletId = targetId;

        var planLinks = await db.PlanDayOutlets.Where(p => p.OutletId == sourceId).ToListAsync();
        var dayIds = planLinks.Select(p => p.PlanDayId).ToList();
        var taken = (await db.PlanDayOutlets.Where(p => p.OutletId == targetId && dayIds.Contains(p.PlanDayId)).Select(p => p.PlanDayId).ToListAsync()).ToHashSet();
        foreach (var link in planLinks)
        {
            // Ngày đã có cả hai điểm: bỏ dòng của điểm bị gộp (chỉ là liên kết kế hoạch, không phải chứng từ)
            if (taken.Contains(link.PlanDayId)) db.PlanDayOutlets.Remove(link);
            else link.OutletId = targetId;
        }

        foreach (var req in await db.OutletChangeRequests.Where(x => x.OutletId == sourceId && x.Status == ChangeRequestStatus.Pending).ToListAsync())
            req.OutletId = targetId;
        foreach (var sig in await db.HabitSignals.Where(x => x.OutletId == sourceId && x.ClosedOn == null).ToListAsync()) sig.ClosedOn = today;

        dst.OwnerName ??= src.OwnerName;
        dst.Address ??= src.Address;
        if (dst.Phone is null) dst.Phone = src.Phone;
        else if (dst.SecondaryPhone is null && src.Phone is not null && src.Phone != dst.Phone) dst.SecondaryPhone = src.Phone;
        dst.SecondaryPhone ??= src.SecondaryPhone != dst.Phone ? src.SecondaryPhone : null;
        if (dst.Latitude is null || dst.Longitude is null) (dst.Latitude, dst.Longitude) = (src.Latitude, src.Longitude);
        dst.FrontPhotoId ??= src.FrontPhotoId;
        dst.FrontPhotoPath ??= src.FrontPhotoPath;
        if (dst.RetailLicenseNo is null) (dst.RetailLicenseNo, dst.RetailLicenseExpiry) = (src.RetailLicenseNo, src.RetailLicenseExpiry);
        if (!dst.IsVerified) (dst.IsVerified, dst.VerifiedById, dst.VerifiedAtUtc) = (true, s.UserId, now);
        if (src.FrontPhotoId == dst.FrontPhotoId) src.FrontPhotoId = null; // ảnh chỉ gắn một điểm

        db.OutletStageHistories.Add(new OutletStageHistory
        {
            OutletId = src.Id, FromStage = src.LifecycleStage, ToStage = LifecycleStage.Archived, ChangedAtUtc = now, ChangedById = s.UserId,
            Reason = Cut($"Gộp vào {dst.Code} {dst.Name}", 300),
        });
        (src.MergedIntoId, src.LifecycleStage, src.PendingStage, src.PendingSinceUtc, src.StageChangedAtUtc) = (dst.Id, LifecycleStage.Archived, null, null, now);
        await db.SaveChangesAsync();
        await lifecycle.RecomputeOutletsAsync([dst.Id], today);
        await tx.CommitAsync();
        return null;
    }

    // ---------- Đề xuất sửa ----------

    public async Task<IReadOnlyList<ChangeRequestView>> ListChangeRequestsAsync(UserScope s, ChangeRequestKind? kind = ChangeRequestKind.Edit)
    {
        var rows = await db.OutletChangeRequests.AsNoTracking()
            .Where(r => r.Status == ChangeRequestStatus.Pending && (kind == null || r.Kind == kind) && scope.Outlets(s).Any(o => o.Id == r.OutletId))
            .OrderBy(r => r.RequestedAtUtc)
            .Select(r => new
            {
                Req = r, r.Outlet.Code, r.Outlet.Name, r.Outlet.OwnerName, r.Outlet.Phone, r.Outlet.SecondaryPhone, r.Outlet.Address,
                r.Outlet.RetailLicenseNo, r.Outlet.RetailLicenseExpiry,
                Rep = db.Users.Where(u => u.Id == r.RequestedById).Select(u => u.FullName).FirstOrDefault(),
            }).ToListAsync();
        var overdueBefore = clock.UtcNow.AddDays(-OverdueDays);
        var list = rows.Select(x =>
        {
            var current = new Outlet
            {
                Name = x.Name, OwnerName = x.OwnerName, Phone = x.Phone, SecondaryPhone = x.SecondaryPhone, Address = x.Address,
                RetailLicenseNo = x.RetailLicenseNo, RetailLicenseExpiry = x.RetailLicenseExpiry,
            };
            var changes = Parse(x.Req.Changes).Select(c => new FieldChange(c.Field, FieldLabels.GetValueOrDefault(c.Field, c.Field), c.Old, c.New, Value(current, c.Field))).ToList();
            return new ChangeRequestView(x.Req.Id, x.Req.OutletId, x.Code, x.Name, x.Rep ?? "", x.Req.RequestedAtUtc, x.Req.Kind, changes,
                x.Req.RequestedAtUtc < overdueBefore, changes.Any(c => c.Conflict), x.Req.PhotoId, x.Req.Reason);
        });
        // Quá 3 ngày lên đầu, rồi cũ trước
        return list.OrderByDescending(v => v.IsOverdue).ThenBy(v => v.RequestedAtUtc).ToList();
    }

    /// <summary>
    /// Duyệt đề xuất sửa: áp các ô được phép (BR-57), cập nhật ô tìm kiếm (BR-92, qua AuditInterceptor), có nhật ký.
    /// Thông tin hiện tại khác giá trị cũ trong đề xuất thì phải duyệt lại có chủ đích (force). Đề xuất đóng cửa chuyển sang xác nhận đóng cửa (BR-138).
    /// </summary>
    public async Task<string?> ApproveChangeAsync(UserScope s, int requestId, string? note, bool force = false)
    {
        if (!s.Can(Perm.OutletsVerify)) return NoPermission;
        var req = await db.OutletChangeRequests.Include(r => r.Outlet)
            .FirstOrDefaultAsync(r => r.Id == requestId && scope.Outlets(s).Any(o => o.Id == r.OutletId));
        if (req is null) return RequestNotFound;
        if (req.Status != ChangeRequestStatus.Pending) return RequestHandled;
        if (req.Kind == ChangeRequestKind.Close) return await lifecycle.ConfirmClosureAsync(s, requestId, note);

        var o = req.Outlet;
        var changes = Parse(req.Changes).Where(c => FieldLabels.ContainsKey(c.Field)).ToList();
        if (!force && changes.Any(c => Value(o, c.Field) != c.Old)) return Conflict;
        foreach (var c in changes)
        {
            var error = Apply(o, c.Field, c.New);
            if (error is not null) return error;
        }
        note = Cut(note?.Trim(), 500) is { Length: > 0 } n ? n : null;
        (req.Status, req.ReviewedById, req.ReviewedAtUtc, req.ReviewNote) = (ChangeRequestStatus.Approved, s.UserId, clock.UtcNow, note);
        audit.Reason = note is null ? "Duyệt đề xuất sửa của chuyên viên" : "Duyệt đề xuất sửa: " + note;
        await db.SaveChangesAsync();
        return null;
    }

    /// <summary>Từ chối đề xuất: bắt buộc ghi lý do, điểm bán giữ nguyên.</summary>
    public async Task<string?> RejectChangeAsync(UserScope s, int requestId, string? note)
    {
        if (!s.Can(Perm.OutletsVerify)) return NoPermission;
        note = Cut(note?.Trim(), 500);
        if (string.IsNullOrEmpty(note)) return NeedNote;
        var req = await db.OutletChangeRequests.FirstOrDefaultAsync(r => r.Id == requestId && scope.Outlets(s).Any(o => o.Id == r.OutletId));
        if (req is null) return RequestNotFound;
        if (req.Status != ChangeRequestStatus.Pending) return RequestHandled;
        if (req.Kind == ChangeRequestKind.Close) return await lifecycle.RejectClosureAsync(s, requestId, note);
        (req.Status, req.ReviewedById, req.ReviewedAtUtc, req.ReviewNote) = (ChangeRequestStatus.Rejected, s.UserId, clock.UtcNow, note);
        audit.Reason = note;
        await db.SaveChangesAsync();
        return null;
    }

    private sealed record RawChange(string Field, string? Old, string? New);

    /// <summary>Đọc jsonb {"Phone":{"Old":"…","New":"…"}} (PostgreSQL có thể đổi thứ tự khóa và khoảng trắng nên phải parse).</summary>
    private static List<RawChange> Parse(string json)
    {
        var list = new List<RawChange>();
        try
        {
            using var doc = JsonDocument.Parse(json);
            if (doc.RootElement.ValueKind != JsonValueKind.Object) return list;
            foreach (var p in doc.RootElement.EnumerateObject())
            {
                if (p.Value.ValueKind != JsonValueKind.Object) continue;
                list.Add(new RawChange(p.Name, Str(p.Value, "Old"), Str(p.Value, "New")));
            }
        }
        catch (JsonException) { }
        return list;
    }

    private static string? Str(JsonElement e, string name) =>
        e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;

    private static string? Value(Outlet o, string field) => field switch
    {
        "Name" => o.Name, "OwnerName" => o.OwnerName, "Phone" => o.Phone, "SecondaryPhone" => o.SecondaryPhone, "Address" => o.Address,
        "RetailLicenseNo" => o.RetailLicenseNo, "RetailLicenseExpiry" => o.RetailLicenseExpiry?.ToString("yyyy-MM-dd"), _ => null,
    };

    private static string? Apply(Outlet o, string field, string? value)
    {
        value = string.IsNullOrWhiteSpace(value) ? null : value.Trim();
        switch (field)
        {
            case "Name":
                if (value is not { Length: >= 3 and <= 150 }) return "Tên điểm bán trong đề xuất không hợp lệ.";
                o.Name = value;
                break;
            case "OwnerName": o.OwnerName = value; break;
            case "Address": o.Address = value; break;
            case "Phone" or "SecondaryPhone":
                var fix = PhoneNumber.Fix(value);
                if (fix.Kind == PhoneFixKind.Invalid) return OutletService.BadPhone;
                if (field == "Phone") o.Phone = fix.Value; else o.SecondaryPhone = fix.Value;
                break;
            case "RetailLicenseNo": o.RetailLicenseNo = value; break;
            case "RetailLicenseExpiry": o.RetailLicenseExpiry = DateOnly.TryParse(value, out var d) ? d : null; break;
        }
        return null;
    }

    private static string? Cut(string? v, int max) => v is null ? null : v.Length > max ? v[..max] : v;
}
