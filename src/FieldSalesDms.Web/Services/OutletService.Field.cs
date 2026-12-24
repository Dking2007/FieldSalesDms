using System.Globalization;
using System.Text.Json;
using FieldSalesDms.Web.Domain;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace FieldSalesDms.Web.Services;

/// <summary>
/// Điểm bán chuyên viên thêm trên điện thoại (F8). ClientId sinh trên máy (BR-199); tọa độ là GPS lúc lưu; FrontPhotoId là ảnh mặt tiền đã gửi trước.
/// </summary>
public sealed record NewOutletInput(Guid ClientId, string? Phone, string? Name, string? OwnerName, string? Address,
    int CommuneId, OutletType Type, double? Latitude, double? Longitude, double? AccuracyMeters, Guid? FrontPhotoId, bool OwnerConsent);

/// <summary>Kết quả thêm điểm: OutletId khi lưu được (Duplicate: gửi lại, trả điểm đã có); Error kèm ExistingOutletId khi trùng số điện thoại với điểm của mình.</summary>
public sealed record OutletCreateResult(int? OutletId, bool Duplicate, string? Error, int? ExistingOutletId, string? Field = null);

/// <summary>Số điện thoại đã có ở đâu: điểm của chính chuyên viên (hiện tên), hay điểm ngoài phạm vi (không lộ tên, BR-50).</summary>
public sealed record PhoneLookup(int? OwnOutletId, string? OwnOutletName, bool ExistsOutsideScope);

/// <summary>Phần điểm bán chuyên viên làm trên điện thoại: thêm điểm (BR-96, 97, 199, 207), đề xuất sửa (BR-57).</summary>
public partial class OutletService
{
    public const string NeedConsent = "Cần chủ điểm đồng ý trước khi lưu";
    public const string PhoneElsewhere = "Số điện thoại đã có ở một điểm bán khác, báo Giám sát";
    public static string PhoneTaken(string name) => $"Số điện thoại đã có ở điểm bán {name}";

    /// <summary>Tìm số điện thoại trong các điểm chưa gộp (số chính và số phụ), chuẩn hóa trước (BR-96).</summary>
    public async Task<PhoneLookup> FindByPhoneAsync(UserScope s, string? phone)
    {
        var p = PhoneNumber.Normalize(phone);
        if (p is null) return new(null, null, false);
        var own = await scope.Outlets(s).AsNoTracking().Where(o => o.Phone == p || o.SecondaryPhone == p).OrderBy(o => o.Id).Select(o => new { o.Id, o.Name }).FirstOrDefaultAsync();
        if (own is not null) return new(own.Id, own.Name, false);
        return new(null, null, await db.Outlets.AnyAsync(o => o.MergedIntoId == null && (o.Phone == p || o.SecondaryPhone == p)));
    }

    /// <summary>Chọn sẵn cho F8 (BR-96, BR-98): xã đầu tiên trong kế hoạch ngày date, không có thì xã lần trước; loại điểm lần trước.</summary>
    public async Task<(int? CommuneId, OutletType? Type)> GetNewOutletDefaultsAsync(UserScope s, DateOnly date)
    {
        var planned = await plans.PlannedCommuneIdsAsync(s.UserId, date);
        int? commune = planned.Count > 0 ? planned.First() : await prefs.GetIntAsync(s.UserId, PrefKeys.LastCommuneId);
        if (commune is { } c && !await scope.Communes(s).AnyAsync(x => x.Id == c)) commune = null;
        OutletType? type = Enum.TryParse<OutletType>(await prefs.GetAsync(s.UserId, PrefKeys.LastOutletType), out var t) && Enum.IsDefined(t) ? t : null;
        return (commune, type);
    }

    /// <summary>
    /// Chuyên viên thêm điểm bán (F8): dùng được ngay, chờ Giám sát xác minh (BR-57); phải có chủ điểm đồng ý (BR-207);
    /// số điện thoại 10 số và chưa có ở điểm khác (BR-96, BR-97); gửi lại cùng ClientId trả điểm đã có (BR-199).
    /// </summary>
    public async Task<OutletCreateResult> CreateByRepAsync(UserScope s, NewOutletInput input)
    {
        if (!s.IsRep) throw new ForbiddenException("Chỉ chuyên viên bán hàng thêm điểm bán trên điện thoại.");
        var clientId = input.ClientId == Guid.Empty ? Guid.NewGuid() : input.ClientId;
        await using var tx = await db.Database.BeginTransactionAsync();
        await RepLock.AcquireAsync(db, s.UserId);
        if (await FindOwnByClientAsync(s.UserId, clientId) is { } existing) return new(existing, true, null, null);

        if (!input.OwnerConsent) return new(null, false, NeedConsent, null, "OwnerConsent");
        var phone = PhoneNumber.Normalize(input.Phone);
        if (phone is null) return new(null, false, RepBadPhone, null, "Phone");
        var dup = await FindByPhoneAsync(s, phone);
        if (dup.OwnOutletId is { } own) return new(null, false, PhoneTaken(dup.OwnOutletName!), own, "Phone");
        if (dup.ExistsOutsideScope) return new(null, false, PhoneElsewhere, null, "Phone");
        var name = Clean(input.Name);
        if (name is not { Length: >= 3 and <= 150 }) return new(null, false, "Nhập tên điểm bán, từ 3 đến 150 ký tự.", null, "Name");
        if (!await scope.Communes(s).AnyAsync(c => c.Id == input.CommuneId)) return new(null, false, "Chọn xã, phường.", null, "CommuneId");
        if (!Enum.IsDefined(input.Type)) return new(null, false, "Chọn loại điểm bán.", null, "Type");
        var (lat, lng) = input.Latitude is >= -90 and <= 90 && input.Longitude is >= -180 and <= 180
            ? (Math.Round(input.Latitude.Value, 6), Math.Round(input.Longitude.Value, 6)) : ((double?)null, (double?)null);
        if (input.FrontPhotoId is { } pid && !(await db.Photos.AnyAsync(p => p.Id == pid && p.RepId == s.UserId && (p.Kind == PhotoKind.OutletFront || p.Kind == PhotoKind.VisitCheckIn)) && !await photos.IsAttachedAsync(pid)))
            return new(null, false, VisitService.BadPhoto, null, "FrontPhotoId");

        var now = clock.UtcNow;
        var outlet = new Outlet
        {
            Code = await NextCodeAsync(), Name = name, OwnerName = Clean(input.OwnerName), Phone = phone, Address = Clean(input.Address), CommuneId = input.CommuneId,
            Type = input.Type, Latitude = lat, Longitude = lng, FrontPhotoId = input.FrontPhotoId, AssignedRepId = s.UserId, CreatedById = s.UserId, ClientId = clientId,
            IsVerified = false, OwnerConsentAtUtc = now, OwnerConsentById = s.UserId, OwnerConsentVersion = await settings.GetAsync("OutletConsentVersion") ?? "1",
        };
        db.Outlets.Add(outlet);
        await prefs.SetAsync(s.UserId, PrefKeys.LastCommuneId, input.CommuneId.ToString(CultureInfo.InvariantCulture), save: false);
        await prefs.SetAsync(s.UserId, PrefKeys.LastOutletType, input.Type.ToString(), save: false);
        try
        {
            await db.SaveChangesAsync();
            await tx.CommitAsync();
        }
        catch (DbUpdateException e) when (e.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            await tx.RollbackAsync();
            db.ChangeTracker.Clear();
            if (await FindOwnByClientAsync(s.UserId, clientId) is { } saved) return new(saved, true, null, null);
            throw;
        }
        return new(outlet.Id, false, null, null);
    }

    private Task<int?> FindOwnByClientAsync(Guid repId, Guid clientId) =>
        db.Outlets.Where(o => o.CreatedById == repId && o.ClientId == clientId).Select(o => (int?)o.Id).FirstOrDefaultAsync();

    public const string RepBadPhone = "Số điện thoại phải có 10 số, bắt đầu bằng 0";
    public const string NothingChanged = "Chưa sửa ô nào.";

    /// <summary>Các ô chuyên viên được đề xuất sửa (BR-57).</summary>
    public static readonly string[] ProposableFields = ["Name", "OwnerName", "Phone", "Address"];

    /// <summary>
    /// Chuyên viên đề xuất sửa thông tin điểm bán: tạo OutletChangeRequest chờ duyệt, thông tin cũ giữ nguyên tới khi Giám sát duyệt (BR-57).
    /// Trả null khi đã ghi đề xuất, không thì câu báo.
    /// </summary>
    public async Task<string?> ProposeChangeAsync(UserScope s, int outletId, IReadOnlyDictionary<string, string?> changes)
    {
        var o = await scope.Outlets(s).AsNoTracking().FirstOrDefaultAsync(x => x.Id == outletId);
        if (o is null) return "Không tìm thấy điểm bán này.";
        var diff = new Dictionary<string, Dictionary<string, string?>>();
        foreach (var (key, raw) in changes)
        {
            var field = ProposableFields.FirstOrDefault(f => string.Equals(f, key, StringComparison.OrdinalIgnoreCase));
            if (field is null) continue;
            var value = Clean(raw);
            if (field == "Phone" && value is not null)
            {
                value = PhoneNumber.Normalize(value);
                if (value is null) return RepBadPhone;
            }
            if (field == "Name" && value is not { Length: >= 3 and <= 150 }) return "Nhập tên điểm bán, từ 3 đến 150 ký tự.";
            var old = field switch { "Name" => o.Name, "OwnerName" => o.OwnerName, "Phone" => o.Phone, _ => o.Address };
            if (value != old) diff[field] = new() { ["Old"] = old, ["New"] = value };
        }
        if (diff.Count == 0) return NothingChanged;
        db.OutletChangeRequests.Add(new OutletChangeRequest
        {
            OutletId = o.Id, RequestedById = s.UserId, RequestedAtUtc = clock.UtcNow, Status = ChangeRequestStatus.Pending,
            Changes = JsonSerializer.Serialize(diff),
        });
        await db.SaveChangesAsync();
        return null;
    }
}
