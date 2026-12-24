using System.Globalization;
using FieldSalesDms.Web.Data;
using FieldSalesDms.Web.Domain;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace FieldSalesDms.Web.Services;

public sealed record VisitLineInput(int ProductId, int Quantity);

public sealed record VisitFeedbackInput(int ProductId, ProductFeedback Feedback);

/// <summary>
/// Phiếu đơn máy gửi lên (JSON của POST /field/api/visits). Giờ là UTC theo đồng hồ máy: StartedAt lúc mở phiếu, VisitedAt lúc bấm lưu
/// (nhập bù: giờ chuyên viên chọn), SentAt lúc gửi thật. OutletId hoặc OutletClientId (điểm mới lập khi mất mạng). Queued: gửi từ hàng đợi.
/// </summary>
public sealed record VisitInput(Guid ClientId, string? DeviceId, int? OutletId, Guid? OutletClientId,
    VisitResult Result, IReadOnlyList<VisitLineInput>? Lines, int? NoSaleReasonId, string? Note,
    EntryMode EntryMode, DateTime StartedAt, DateTime VisitedAt, DateTime? SentAt,
    double? Latitude, double? Longitude, double? AccuracyMeters, Guid? PhotoId,
    IReadOnlyList<VisitFeedbackInput>? Feedback, bool OwnerConsent, bool Queued);

/// <summary>Created: phiếu mới. Duplicate: gửi lại, trả phiếu đã có. NeedsFix: máy chủ giữ phiếu nhưng chưa tính. Updated: sửa xong. Rejected: không lưu.</summary>
public enum SaveOutcome { Created, Duplicate, NeedsFix, Rejected, Updated }

/// <summary>Kết quả lưu phiếu. Field là tên ô bị lỗi (Lines, NoSaleReasonId, Note, PhotoId, OutletId, VisitedAt) để hiện lỗi dưới ô (BR-97).</summary>
public sealed record VisitSaveResult(SaveOutcome Outcome, int? VisitId, string? Error, VisitFlags Flags, int? DistanceMeters, bool SuggestOutletCoords,
    string? Field = null, string? Message = null)
{
    public static VisitSaveResult Reject(string field, string error) => new(SaveOutcome.Rejected, null, error, VisitFlags.None, null, false, field);
}

/// <summary>
/// Phiếu đơn (BR-29..38, 56, 185, 199–202). Mỗi phiếu một giao dịch: khóa theo chuyên viên (BR-200) → kiểm trùng ClientId (BR-199)
/// → kiểm phạm vi, ngày chốt, tồn (BR-25) → chụp giá (BR-35) → gắn cờ → ghi. Mọi truy vấn đi qua ScopeService.
/// </summary>
public partial class VisitService(AppDbContext db, ScopeService scope, StockService stock, PhotoService photos, SettingService settings,
    DayCloseService dayClose, PlanService plans, LocationPingService pings, UserPreferenceService prefs, IAuditContext audit, IClock clock, IPeriodLock periods, OutletLifecycleService lifecycle)
{
    public const int MaxLineQuantity = 100_000;
    public const string NoOutlet = "Không tìm thấy điểm bán này.";
    public const string NoLines = "Chọn ít nhất một sản phẩm.";
    public const string NoReason = "Chọn lý do không bán.";
    public const string NeedNote = "Ghi rõ lý do không bán.";
    public const string BadPhoto = "Ảnh không hợp lệ, hãy chụp lại.";
    public const string NeedPhoto = "Cần chụp ảnh xác nhận.";
    public const string PendingHandover = "Tài khoản chưa bàn giao xong, chưa lập phiếu được.";
    public const string UnknownProduct = "Có sản phẩm không còn trong danh mục, mở lại phiếu.";
    public const string TooMany = "Mỗi sản phẩm tối đa 100.000 bao.";
    public const string FutureVisit = "Giờ ghé không được sau lúc này.";

    private static readonly CultureInfo Vi = CultureInfo.GetCultureInfo("vi-VN");

    /// <summary>Phiếu đơn trong phạm vi người xem: chuyên viên phiếu của mình, Giám sát theo phân hiệu, Tổng hợp và Trưởng phòng tất cả (BR-50..54).</summary>
    public IQueryable<Visit> Query(UserScope s) => scope.ByRep(s, db.Visits);

    public static string StockError(string name, string unit, int held) =>
        held <= 0 ? $"Hết {name} trên tay." : $"Chỉ còn {held.ToString("N0", Vi)} {unit} {name}.";

    public static string ClosedDayError(DateOnly date) => $"Ngày {date.ToString("dd/MM", CultureInfo.InvariantCulture)} đã chốt, không lập thêm phiếu được.";

    public static string BackfillClosedError(DateOnly date) => $"Ngày {date.ToString("dd/MM", CultureInfo.InvariantCulture)} đã chốt, không nhập bù được.";

    public static string BackfillWindowError(int days) => $"Chỉ nhập bù được cho hôm nay và {days} ngày trước.";

    public static string ClosedDayQueuedMessage(DateOnly date) =>
        $"Ngày {date.ToString("dd/MM", CultureInfo.InvariantCulture)} đã chốt, phiếu được giữ lại chờ văn phòng nhận vào sổ.";

    public const string NotFound = "Không tìm thấy phiếu này.";
    public const string OnlyDataCorrect = "Chỉ Tổng hợp hoặc Trưởng phòng làm được việc này.";
    public const string NeedReason = "Phải ghi lý do.";
    public const string WaitingOffice = "Phiếu thuộc ngày đã chốt, đang chờ văn phòng nhận vào sổ.";
    public const string AlreadySaved = "Phiếu này đã vào sổ.";

    /// <summary>Lưu phiếu đơn của chuyên viên đang đăng nhập. Gửi lại cùng ClientId trả phiếu đã có, không trừ tồn lần hai (BR-199).</summary>
    public async Task<VisitSaveResult> SaveAsync(UserScope s, VisitInput input, CancellationToken ct = default)
    {
        if (!s.IsRep) throw new ForbiddenException("Chỉ chuyên viên bán hàng lập phiếu đơn.");
        var repId = s.UserId;
        if (await db.Users.Where(u => u.Id == repId).Select(u => u.Status).SingleAsync(ct) == AccountStatus.PendingHandover)
            return VisitSaveResult.Reject("", PendingHandover);
        var clientId = input.ClientId == Guid.Empty ? Guid.NewGuid() : input.ClientId;

        await using var tx = await db.Database.BeginTransactionAsync(ct);
        await RepLock.AcquireAsync(db, repId, ct);
        if (await FindByClientAsync(repId, clientId, ct) is { } existing) return Duplicate(existing);

        var now = clock.UtcNow;
        var visitedAt = Utc(input.VisitedAt);
        var startedAt = Utc(input.StartedAt);
        if (startedAt == default || startedAt > visitedAt) startedAt = visitedAt; // BR-122

        var outlet = await FindOutletAsync(s, input, ct);
        if (outlet is null) return VisitSaveResult.Reject("OutletId", NoOutlet);

        var businessDate = clock.BusinessDate(visitedAt); // BR-202: ngày nghiệp vụ theo giờ lập trên máy
        if (input.EntryMode == EntryMode.Backfilled)
        {
            var maxDays = await settings.GetIntAsync("BackfillMaxDays", 2);
            if (visitedAt > now) return VisitSaveResult.Reject("VisitedAt", FutureVisit);
            if (businessDate < clock.BusinessDate(now).AddDays(-maxDays)) return VisitSaveResult.Reject("VisitedAt", BackfillWindowError(maxDays));
        }

        var (lines, lineError) = await ValidateContentAsync(input.Result, input.Lines, input.NoSaleReasonId, input.Note, ct);
        if (lineError is not null) return lineError;
        // BR-136: điểm Ngủ đông thì phiếu tiếp theo phải có lý do, cả khi bán (câu hỏi mở 9); phiếu bán giữ lý do để biết vì sao đã ngừng lấy
        var dormant = OutletLifecycleService.RequiresReason(outlet);
        if (dormant && (input.NoSaleReasonId is not { } dr || !await db.NoSaleReasons.AnyAsync(r => r.Id == dr && r.IsActive, ct)))
            return VisitSaveResult.Reject("NoSaleReasonId", OutletLifecycleService.DormantNeedsReason);

        if (input.PhotoId is { } photoId && !await IsUsablePhotoAsync(repId, photoId, ct)) return VisitSaveResult.Reject("PhotoId", BadPhoto);
        // BR-37, 161, 193: nơi quen không bán thì không cần ảnh, còn lại cần ảnh (ảnh hàng hoặc ảnh mặt tiền)
        var gps = input.EntryMode == EntryMode.OnSite ? PhotoRule.Distance(outlet, input.Latitude, input.Longitude) : null;
        var familiar = PhotoRule.IsFamiliar(outlet.IsVerified, PhotoRule.HasFrontPhoto(outlet), gps, await settings.GetIntAsync("FamiliarPlaceRadiusMeters", 150));
        var (photoWhenSold, photoWhenNotSold) = PhotoRule.Required(await settings.GetBoolAsync("RequireVisitPhoto", true), familiar, input.EntryMode);
        if (input.PhotoId is null && (input.Result == VisitResult.Sold ? photoWhenSold : photoWhenNotSold)) return VisitSaveResult.Reject("PhotoId", NeedPhoto);

        var status = VisitStatus.Saved;
        NeedsFixReason? needsFix = null;
        string? message = null;
        if (await dayClose.IsClosedAsync(repId, businessDate))
        {
            // BR-202, BR-56: online thì từ chối; từ hàng đợi thì giữ phiếu, không tính, chờ văn phòng nhận vào sổ (BR-41)
            if (!input.Queued) return VisitSaveResult.Reject("VisitedAt", input.EntryMode == EntryMode.Backfilled ? BackfillClosedError(businessDate) : ClosedDayError(businessDate));
            (status, needsFix, message) = (VisitStatus.NeedsFix, NeedsFixReason.DayClosed, ClosedDayQueuedMessage(businessDate));
        }
        else if (await CheckStockAsync(repId, lines, null, ct) is { } stockError)
        {
            // BR-25 online: từ chối. BR-185 từ hàng đợi: không từ chối im lặng, giữ phiếu "cần sửa" để chuyên viên sửa số
            if (!input.Queued) return VisitSaveResult.Reject("Lines", stockError);
            (status, needsFix, message) = (VisitStatus.NeedsFix, NeedsFixReason.InsufficientStock, $"{stockError} Mở phiếu để sửa số.");
        }

        var visit = new Visit
        {
            ClientId = clientId, DeviceId = Clean(input.DeviceId, 64), RepId = repId, OutletId = outlet.Id,
            StartedAtUtc = startedAt, VisitedAtUtc = visitedAt, ReceivedAtUtc = now, BusinessDate = businessDate,
            Result = input.Result, NoSaleReasonId = input.Result == VisitResult.NotSold || dormant ? input.NoSaleReasonId : null, Note = Clean(input.Note, 500),
            EntryMode = input.EntryMode, PhotoId = input.PhotoId, Status = status, NeedsFixReason = needsFix,
            Latitude = input.EntryMode == EntryMode.OnSite ? input.Latitude : null,
            Longitude = input.EntryMode == EntryMode.OnSite ? input.Longitude : null,
            AccuracyMeters = input.EntryMode == EntryMode.OnSite ? input.AccuracyMeters : null,
        };
        foreach (var l in lines) visit.Lines.Add(new VisitLine { ProductId = l.Product.Id, Quantity = l.Quantity, UnitPrice = l.Product.Price, Amount = l.Product.Price * l.Quantity });
        visit.TotalAmount = visit.Lines.Sum(l => l.Amount);
        foreach (var f in await ValidFeedbackAsync(input.Feedback, visit, ct)) visit.Feedback.Add(new VisitFeedback { ProductId = f.ProductId, Feedback = f.Feedback });
        var (flags, distance, suggest) = VisitFlagger.Compute(await BuildFlagContextAsync(visit, outlet, input.SentAt is { } sent ? Utc(sent) : null, ct));
        (visit.Flags, visit.DistanceMeters) = (flags, distance);

        // Ảnh mặt tiền: điểm chưa có thì lấy ảnh phiếu đầu tiên chụp ngoài nơi quen (BR-161). Chủ điểm đồng ý ở lần ghé đầu (BR-207). Nhớ lý do không bán (BR-98)
        if (input.PhotoId is { } front && !familiar && input.EntryMode == EntryMode.OnSite && !PhotoRule.HasFrontPhoto(outlet)) outlet.FrontPhotoId = front;
        if (input.OwnerConsent && outlet.OwnerConsentAtUtc is null)
            (outlet.OwnerConsentAtUtc, outlet.OwnerConsentById, outlet.OwnerConsentVersion) = (now, repId, await settings.GetAsync("OutletConsentVersion") ?? "1");
        if (visit.NoSaleReasonId is { } reasonId) await prefs.SetAsync(repId, PrefKeys.LastNoSaleReasonId, reasonId.ToString(CultureInfo.InvariantCulture), save: false);

        db.Visits.Add(visit);
        try
        {
            await db.SaveChangesAsync(ct);
            await TouchOutletAsync(outlet.Id, visitedAt, ct);
            // BR-160: có đơn vào sổ thì giai đoạn lên ngay, không chờ job đêm
            if (visit.Status == VisitStatus.Saved && visit.Result == VisitResult.Sold) await lifecycle.ApplySaleAsync(outlet.Id, repId, visitedAt, ct);
            // BR-120: phiếu tại chỗ có GPS ghi một điểm vị trí, giờ là giờ lập
            if (visit.EntryMode == EntryMode.OnSite && visit.Latitude is { } lat && visit.Longitude is { } lng)
                await pings.RecordAsync(repId, LocationSource.Visit, lat, lng, visit.AccuracyMeters, visitedAt, visit.Id);
            await tx.CommitAsync(ct);
        }
        catch (DbUpdateException e) when (e.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            // Hai lượt gửi cùng ClientId lọt qua khóa: trả phiếu đã lưu
            await tx.RollbackAsync(ct);
            db.ChangeTracker.Clear();
            if (await FindByClientAsync(repId, clientId, ct) is { } saved) return Duplicate(saved);
            throw;
        }
        return new(status == VisitStatus.Saved ? SaveOutcome.Created : SaveOutcome.NeedsFix, visit.Id, null, visit.Flags, visit.DistanceMeters, suggest, Message: message);
    }

    /// <summary>
    /// Chuyên viên sửa phiếu của mình trước khi chốt ngày (BR-56), hoặc sửa số phiếu "cần sửa" vì thiếu tồn (BR-185).
    /// Sửa kết quả, dòng hàng, lý do, ghi chú, phản hồi, ảnh; giờ, GPS và cờ giữ nguyên. Kiểm tồn lại sau khi cộng trả số cũ; hợp lệ thì phiếu vào sổ.
    /// </summary>
    public async Task<VisitSaveResult> UpdateAsync(UserScope s, int visitId, VisitInput input, CancellationToken ct = default)
    {
        if (!s.IsRep) throw new ForbiddenException("Chỉ chuyên viên bán hàng sửa phiếu đơn của mình.");
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        await RepLock.AcquireAsync(db, s.UserId, ct);
        var visit = await Query(s).Include(v => v.Lines).Include(v => v.Feedback).FirstOrDefaultAsync(v => v.Id == visitId && v.RepId == s.UserId && !v.IsCancelled, ct);
        if (visit is null) return VisitSaveResult.Reject("", NotFound);
        if (visit.NeedsFixReason == NeedsFixReason.DayClosed) return VisitSaveResult.Reject("", WaitingOffice);
        if (await dayClose.EnsureRepCanEditAsync(s.UserId, visit.BusinessDate) is { } closed) return VisitSaveResult.Reject("", closed);

        var (lines, error) = await ValidateContentAsync(input.Result, input.Lines, input.NoSaleReasonId, input.Note, ct);
        if (error is not null) return error;
        if (input.PhotoId is { } photoId && photoId != visit.PhotoId)
        {
            if (!await IsUsablePhotoAsync(s.UserId, photoId, ct)) return VisitSaveResult.Reject("PhotoId", BadPhoto);
            visit.PhotoId = photoId;
        }
        var returned = visit.Status == VisitStatus.Saved ? visit.Lines.ToDictionary(l => l.ProductId, l => l.Quantity) : null;
        if (await CheckStockAsync(s.UserId, lines, returned, ct) is { } stockError) return VisitSaveResult.Reject("Lines", stockError);

        ApplyContent(visit, input.Result, lines, input.NoSaleReasonId, input.Note);
        db.VisitFeedback.RemoveRange(visit.Feedback);
        foreach (var f in await ValidFeedbackAsync(input.Feedback, visit, ct)) visit.Feedback.Add(new VisitFeedback { ProductId = f.ProductId, Feedback = f.Feedback });
        (visit.Status, visit.NeedsFixReason) = (VisitStatus.Saved, null);
        await db.SaveChangesAsync(ct);
        await TouchOutletAsync(visit.OutletId, visit.VisitedAtUtc, ct);
        if (visit.Result == VisitResult.Sold) await lifecycle.ApplySaleAsync(visit.OutletId, s.UserId, visit.VisitedAtUtc, ct);
        await tx.CommitAsync(ct);
        return new(SaveOutcome.Updated, visit.Id, null, visit.Flags, visit.DistanceMeters, false);
    }

    public const string NeedCancelReason = "Cần ghi lý do hủy.";

    /// <summary>
    /// Chuyên viên hủy phiếu đơn của mình trước khi chốt ngày (BR-56): không xóa, đánh dấu hủy kèm lý do, có nhật ký (BR-60).
    /// Tồn tự trả lại vì phiếu hủy không tính vào hàng trên tay (BR-21). Trả null khi hủy được, không thì câu báo.
    /// </summary>
    public async Task<string?> CancelAsync(UserScope s, int visitId, string? reason)
    {
        if (!s.IsRep) throw new ForbiddenException("Chỉ chuyên viên bán hàng hủy phiếu đơn của mình.");
        reason = Clean(reason, 500);
        if (reason is null) return NeedCancelReason;
        await using var tx = await db.Database.BeginTransactionAsync();
        await RepLock.AcquireAsync(db, s.UserId);
        var visit = await Query(s).FirstOrDefaultAsync(v => v.Id == visitId && v.RepId == s.UserId && !v.IsCancelled);
        if (visit is null) return NotFound;
        if (await dayClose.EnsureRepCanEditAsync(s.UserId, visit.BusinessDate) is { } closed) return closed;
        (visit.IsCancelled, visit.CancelReason, visit.CancelledAtUtc, visit.CancelledById) = (true, reason, clock.UtcNow, s.UserId);
        audit.Reason = reason;
        await db.SaveChangesAsync();
        await tx.CommitAsync();
        return null;
    }

    /// <summary>
    /// Tổng hợp hoặc Trưởng phòng nhận phiếu "cần sửa" vào sổ (BR-41, BR-202): bắt buộc lý do, kiểm tồn, có nhật ký.
    /// Trả null khi lưu được, không thì câu báo.
    /// </summary>
    public async Task<string?> ResolveNeedsFixAsync(UserScope s, int visitId, string? reason)
    {
        if (!s.Can(Perm.DataCorrect)) return OnlyDataCorrect;
        reason = Clean(reason, 500);
        if (reason is null) return NeedReason;
        var repId = await Query(s).Where(v => v.Id == visitId && !v.IsCancelled).Select(v => (Guid?)v.RepId).FirstOrDefaultAsync();
        if (repId is null) return NotFound;

        await using var tx = await db.Database.BeginTransactionAsync();
        await RepLock.AcquireAsync(db, repId.Value);
        var visit = await db.Visits.Include(v => v.Lines).ThenInclude(l => l.Product).SingleAsync(v => v.Id == visitId);
        if (visit.Status != VisitStatus.NeedsFix) return AlreadySaved;
        var lines = visit.Lines.Select(l => new ValidLine(l.Product, l.Quantity)).ToList();
        if (await CheckStockAsync(visit.RepId, lines, null, default) is { } stockError) return stockError;

        (visit.Status, visit.NeedsFixReason) = (VisitStatus.Saved, null);
        audit.Reason = reason;
        await db.SaveChangesAsync();
        await TouchOutletAsync(visit.OutletId, visit.VisitedAtUtc, default);
        if (visit.Result == VisitResult.Sold) await lifecycle.ApplySaleAsync(visit.OutletId, visit.RepId, visit.VisitedAtUtc);
        await tx.CommitAsync();
        return null;
    }

    /// <summary>
    /// Ghi kết quả, dòng hàng, lý do, ghi chú vào phiếu đang theo dõi. Dòng đã có giữ đơn giá đã chụp (BR-35) và sửa tại chỗ để nhật ký ghi số cũ, số mới;
    /// sản phẩm mới chụp giá hiện tại. Dùng chung cho sửa trước chốt và sửa sau chốt (Task 15).
    /// </summary>
    private void ApplyContent(Visit visit, VisitResult result, IReadOnlyList<ValidLine> lines, int? reasonId, string? note)
    {
        visit.Result = result;
        visit.NoSaleReasonId = result == VisitResult.NotSold ? reasonId : null;
        visit.Note = Clean(note, 500);
        var wanted = lines.ToDictionary(l => l.Product.Id);
        foreach (var old in visit.Lines.Where(l => !wanted.ContainsKey(l.ProductId)).ToList())
        {
            visit.Lines.Remove(old);
            db.VisitLines.Remove(old);
        }
        foreach (var l in lines)
        {
            if (visit.Lines.FirstOrDefault(x => x.ProductId == l.Product.Id) is { } line)
                (line.Quantity, line.Amount) = (l.Quantity, line.UnitPrice * l.Quantity);
            else
                visit.Lines.Add(new VisitLine { ProductId = l.Product.Id, Quantity = l.Quantity, UnitPrice = l.Product.Price, Amount = l.Product.Price * l.Quantity });
        }
        visit.TotalAmount = visit.Lines.Sum(l => l.Amount);
    }

    /// <summary>
    /// Chuyên viên xác nhận lấy vị trí phiếu đơn làm vị trí điểm bán chưa có tọa độ (BR-38). Sửa thẳng điểm bán, có nhật ký.
    /// Trả null khi lưu được, không thì câu báo.
    /// </summary>
    public async Task<string?> ConfirmOutletCoordsAsync(UserScope s, int visitId)
    {
        var v = await Query(s).AsNoTracking().FirstOrDefaultAsync(x => x.Id == visitId && x.RepId == s.UserId && !x.IsCancelled);
        if (v is null) return "Không tìm thấy phiếu này.";
        if (v.EntryMode != EntryMode.OnSite || v.Latitude is not { } lat || v.Longitude is not { } lng) return "Phiếu này không có vị trí.";
        var outlet = await scope.Outlets(s).FirstOrDefaultAsync(o => o.Id == v.OutletId);
        if (outlet is null) return NoOutlet;
        if (outlet.Latitude is not null && outlet.Longitude is not null) return "Điểm bán đã có vị trí.";
        (outlet.Latitude, outlet.Longitude) = (Math.Round(lat, 6), Math.Round(lng, 6));
        audit.Reason = "Lấy vị trí từ phiếu đơn tại điểm bán";
        await db.SaveChangesAsync();
        return null;
    }

    /// <summary>Gom ngữ cảnh gắn cờ (BR-16, 161, 201, 202) từ cấu hình, kế hoạch tuần, các phiếu trước và ảnh.</summary>
    private async Task<FlagContext> BuildFlagContextAsync(Visit v, Outlet outlet, DateTime? sentAt, CancellationToken ct)
    {
        var repId = v.RepId;
        var radius = await settings.GetIntAsync("CheckInRadiusMeters", 200);
        var skew = await settings.GetIntAsync("ClientClockSkewMinutes", 10);
        var speed = await settings.GetIntAsync("ImpossibleSpeedKmh", 120);
        var photoAge = await settings.GetIntAsync("PhotoMaxAgeMinutes", 10);

        // BR-16. Ngày Nhận hàng không có xã nên không gắn cờ (quyết định 2026-12-16); ngày Nghỉ hoặc chưa có kế hoạch thì gắn
        var inPlan = await plans.DayTypeAsync(repId, v.BusinessDate) switch
        {
            PlanDayType.Restock => true,
            PlanDayType.Field => (await plans.PlannedCommuneIdsAsync(repId, v.BusinessDate)).Contains(outlet.CommuneId),
            _ => false,
        };

        var onSite = db.Visits.AsNoTracking().Where(x => x.RepId == repId && x.EntryMode == EntryMode.OnSite && !x.IsCancelled);
        DateTime? lastSameDevice = v.DeviceId is { } device
            ? await onSite.Where(x => x.DeviceId == device).MaxAsync(x => (DateTime?)x.VisitedAtUtc, ct)
            : null;

        (DateTime, double, double)? previous = null;
        var others = 0;
        if (v.EntryMode == EntryMode.OnSite && v.Latitude is { } lat && v.Longitude is { } lng)
        {
            var prev = await onSite.Where(x => x.BusinessDate == v.BusinessDate && x.VisitedAtUtc <= v.VisitedAtUtc && x.Latitude != null && x.Longitude != null)
                .OrderByDescending(x => x.VisitedAtUtc).Select(x => new { x.VisitedAtUtc, Lat = x.Latitude!.Value, Lng = x.Longitude!.Value }).FirstOrDefaultAsync(ct);
            if (prev is not null) previous = (prev.VisitedAtUtc, prev.Lat, prev.Lng);

            const double eps = 0.000001;
            var since = v.VisitedAtUtc.AddDays(-30);
            var near = await onSite.Where(x => x.OutletId != v.OutletId && x.VisitedAtUtc >= since && x.Latitude >= lat - eps && x.Latitude <= lat + eps && x.Longitude >= lng - eps && x.Longitude <= lng + eps)
                .Select(x => new { x.OutletId, Lat = x.Latitude!.Value, Lng = x.Longitude!.Value }).ToListAsync(ct);
            others = near.Where(x => Math.Round(x.Lat, 6) == Math.Round(lat, 6) && Math.Round(x.Lng, 6) == Math.Round(lng, 6)).Select(x => x.OutletId).Distinct().Count();
        }
        var lastTwo = v.EntryMode == EntryMode.OnSite
            ? await onSite.Where(x => x.VisitedAtUtc <= v.VisitedAtUtc).OrderByDescending(x => x.VisitedAtUtc).ThenByDescending(x => x.Id).Take(2).Select(x => x.AccuracyMeters).ToListAsync(ct)
            : [];

        PhotoInfo? photo = null;
        IReadOnlyList<long> hashes = [];
        if (v.PhotoId is { } pid && await db.Photos.AsNoTracking().FirstOrDefaultAsync(p => p.Id == pid, ct) is { } p)
        {
            photo = new PhotoInfo(p.TakenAtUtc ?? p.UploadedAtUtc, p.Lat, p.Lng, p.Hash, p.IsFallback);
            if (p.Hash is not null) hashes = await photos.RecentHashesAsync(repId, 30, exceptPhotoId: pid);
        }

        return new FlagContext(v.EntryMode, v.Latitude, v.Longitude, v.AccuracyMeters, outlet.Latitude, outlet.Longitude, radius, inPlan,
            v.VisitedAtUtc, v.ReceivedAtUtc, sentAt, skew, lastSameDevice, previous, speed, others, lastTwo, photo, photoAge, hashes);
    }

    private Task<Visit?> FindByClientAsync(Guid repId, Guid clientId, CancellationToken ct) =>
        db.Visits.AsNoTracking().FirstOrDefaultAsync(v => v.RepId == repId && v.ClientId == clientId, ct);

    private static VisitSaveResult Duplicate(Visit v) =>
        new(SaveOutcome.Duplicate, v.Id, null, v.Flags, v.DistanceMeters, false, Message: v.Status == VisitStatus.NeedsFix ? "Phiếu đang chờ sửa." : null);

    /// <summary>Điểm bán trong phạm vi chuyên viên (BR-50): theo mã, hoặc theo ClientId của điểm mới lập trên máy (BR-199).</summary>
    private async Task<Outlet?> FindOutletAsync(UserScope s, VisitInput input, CancellationToken ct)
    {
        var q = scope.Outlets(s);
        if (input.OutletId is { } id) return await q.FirstOrDefaultAsync(o => o.Id == id, ct);
        if (input.OutletClientId is { } cid) return await q.FirstOrDefaultAsync(o => o.CreatedById == s.UserId && o.ClientId == cid, ct);
        return null;
    }

    private sealed record ValidLine(Product Product, int Quantity);

    /// <summary>BR-30, BR-31: có bán thì có dòng hàng; không bán thì có lý do, lý do "Khác" phải ghi chú.</summary>
    private async Task<(List<ValidLine> Lines, VisitSaveResult? Error)> ValidateContentAsync(VisitResult result, IReadOnlyList<VisitLineInput>? input, int? reasonId, string? note, CancellationToken ct)
    {
        if (!Enum.IsDefined(result)) return ([], VisitSaveResult.Reject("Result", NoLines));
        if (result == VisitResult.NotSold)
        {
            var reason = reasonId is { } rid ? await db.NoSaleReasons.AsNoTracking().FirstOrDefaultAsync(r => r.Id == rid && r.IsActive, ct) : null;
            if (reason is null) return ([], VisitSaveResult.Reject("NoSaleReasonId", NoReason));
            if (reason.RequiresNote && Clean(note, 500) is null) return ([], VisitSaveResult.Reject("Note", NeedNote));
            return ([], null);
        }
        var grouped = (input ?? []).Where(l => l.Quantity > 0).GroupBy(l => l.ProductId).Select(g => (ProductId: g.Key, Quantity: g.Sum(l => (long)l.Quantity))).ToList();
        if (grouped.Count == 0) return ([], VisitSaveResult.Reject("Lines", NoLines));
        if (grouped.Any(l => l.Quantity > MaxLineQuantity)) return ([], VisitSaveResult.Reject("Lines", TooMany));
        var ids = grouped.Select(l => l.ProductId).ToList();
        var products = await db.Products.AsNoTracking().Where(p => ids.Contains(p.Id) && p.Status != ProductStatus.Draft).ToDictionaryAsync(p => p.Id, ct);
        if (products.Count != ids.Count) return ([], VisitSaveResult.Reject("Lines", UnknownProduct));
        return (grouped.Select(l => new ValidLine(products[l.ProductId], (int)l.Quantity)).OrderBy(l => l.Product.SortOrder).ThenBy(l => l.Product.Name).ToList(), null);
    }

    /// <summary>
    /// Không bán vượt tồn trên tay lúc lưu (BR-25). Đọc tồn trong giao dịch đang giữ khóa theo chuyên viên nên hai phiếu đến cùng lúc không cùng thấy "còn đủ" (BR-200).
    /// returned: số đang tính trong tồn của chính phiếu đang sửa, cộng trả trước khi so.
    /// </summary>
    private async Task<string?> CheckStockAsync(Guid repId, IReadOnlyList<ValidLine> lines, IReadOnlyDictionary<int, int>? returned, CancellationToken ct)
    {
        if (lines.Count == 0) return null;
        var onHand = await stock.GetOnHandAsync(repId);
        foreach (var l in lines)
        {
            var held = onHand.GetValueOrDefault(l.Product.Id) + (returned?.GetValueOrDefault(l.Product.Id) ?? 0);
            if (l.Quantity > held) return StockError(l.Product.Name, l.Product.Unit, held);
        }
        return null;
    }

    /// <summary>Ảnh của chính chuyên viên, là ảnh phiếu đơn hoặc ảnh mặt tiền, chưa gắn chứng từ nào (BR-199).</summary>
    private async Task<bool> IsUsablePhotoAsync(Guid repId, Guid photoId, CancellationToken ct) =>
        await db.Photos.AnyAsync(p => p.Id == photoId && p.RepId == repId && (p.Kind == PhotoKind.VisitCheckIn || p.Kind == PhotoKind.OutletFront), ct)
        && !await photos.IsAttachedAsync(photoId);

    /// <summary>
    /// Phản hồi sản phẩm mới (BR-86), không bắt buộc: chỉ giữ sản phẩm đang MỚI vào ngày của phiếu mà phiếu không bán, mỗi sản phẩm một phản hồi.
    /// Gọi sau khi đã gắn dòng hàng vào phiếu.
    /// </summary>
    private async Task<List<VisitFeedbackInput>> ValidFeedbackAsync(IReadOnlyList<VisitFeedbackInput>? feedback, Visit visit, CancellationToken ct)
    {
        var sold = visit.Lines.Select(l => l.ProductId).ToHashSet();
        var list = (feedback ?? []).Where(f => Enum.IsDefined(f.Feedback) && !sold.Contains(f.ProductId)).GroupBy(f => f.ProductId).Select(g => g.Last()).ToList();
        if (list.Count == 0) return list;
        var ids = list.Select(f => f.ProductId).ToList();
        var days = await settings.GetIntAsync("NewProductDays", 90);
        var products = await db.Products.AsNoTracking().Where(p => ids.Contains(p.Id)).ToListAsync(ct);
        var isNew = products.Where(p => ProductRules.IsNew(p, visit.BusinessDate, days)).Select(p => p.Id).ToHashSet();
        return list.Where(f => isNew.Contains(f.ProductId)).ToList();
    }

    /// <summary>Lần ghé gần nhất của điểm bán. Ghi thẳng, không qua nhật ký: đây là chỉ số, không phải thông tin điểm bán sửa tay.</summary>
    private Task TouchOutletAsync(int outletId, DateTime visitedAt, CancellationToken ct) =>
        db.Outlets.Where(o => o.Id == outletId && (o.LastVisitAtUtc == null || o.LastVisitAtUtc < visitedAt))
            .ExecuteUpdateAsync(x => x.SetProperty(o => o.LastVisitAtUtc, visitedAt), ct);

    private static DateTime Utc(DateTime t) => t.Kind switch
    {
        DateTimeKind.Utc => t,
        DateTimeKind.Local => t.ToUniversalTime(),
        _ => DateTime.SpecifyKind(t, DateTimeKind.Utc),
    };

    private static string? Clean(string? v, int max)
    {
        var t = v?.Trim();
        return string.IsNullOrEmpty(t) ? null : t.Length > max ? t[..max] : t;
    }
}
