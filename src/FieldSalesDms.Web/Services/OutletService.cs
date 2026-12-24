using FieldSalesDms.Web.Data;
using FieldSalesDms.Web.Domain;
using Microsoft.EntityFrameworkCore;

namespace FieldSalesDms.Web.Services;

/// <summary>Bộ lọc danh sách, trùng tên tham số trên địa chỉ trang. P là số trang.</summary>
public record OutletFilter(string? Q = null, int? BranchId = null, int? SalesAreaId = null, Guid? RepId = null, OutletType? Type = null, bool Unverified = false, bool NoPin = false, int P = 1);

public record OutletRow(int Id, string Code, string Name, string? OwnerName, string? Phone, string Commune, string Province, string? Area, string? Rep, OutletType Type, bool IsVerified, bool HasPin);

public record OutletInput(int? Id, string? Name, string? OwnerName, string? Phone, string? SecondaryPhone, string? Address, int CommuneId, OutletType Type,
    string? Latitude, string? Longitude, string? RetailLicenseNo, DateOnly? RetailLicenseExpiry, Guid? AssignedRepId, Dictionary<string, string?>? CustomFields);

/// <summary>Danh mục điểm bán (BR-50..53, BR-92, BR-179).</summary>
public partial class OutletService(AppDbContext db, ScopeService scope, SalesAreaService areas, CustomFieldService fields, IClock clock,
    PhotoService photos, SettingService settings, PlanService plans, UserPreferenceService prefs)
{
    public const string BadPhone = "Số điện thoại cần 10 số, bắt đầu bằng 0 (máy bàn 11 số, bắt đầu bằng 02).";

    /// <summary>Các điểm khớp bộ lọc, trong phạm vi được thấy.</summary>
    public IQueryable<Outlet> Filter(UserScope s, OutletFilter f)
    {
        var q = scope.Outlets(s).AsNoTracking();
        foreach (var t in TextSearch.Tokens(f.Q)) q = q.Where(o => o.SearchText.Contains(t));
        if (f.BranchId is { } b) q = q.Where(o => db.SalesAreaCommunes.Any(c => c.CommuneId == o.CommuneId && c.SalesArea.IsActive && c.SalesArea.BranchId == b));
        if (f.SalesAreaId is { } a) q = q.Where(o => db.SalesAreaCommunes.Any(c => c.CommuneId == o.CommuneId && c.SalesAreaId == a));
        if (f.RepId is { } r) q = q.Where(o => o.AssignedRepId == r);
        if (f.Type is { } t2) q = q.Where(o => o.Type == t2);
        if (f.Unverified) q = q.Where(o => !o.IsVerified);
        if (f.NoPin) q = q.Where(o => o.Latitude == null);
        return q;
    }

    public Task<PagedList<OutletRow>> SearchAsync(UserScope s, OutletFilter f) => Rows(Filter(s, f)).ToPagedAsync(f.P);

    public IQueryable<OutletRow> Rows(IQueryable<Outlet> q) => q.OrderBy(o => o.Name).ThenBy(o => o.Id).Select(o => new OutletRow(
        o.Id, o.Code, o.Name, o.OwnerName, o.Phone, o.Commune.Name, o.Commune.Province.Name,
        db.SalesAreaCommunes.Where(c => c.CommuneId == o.CommuneId && c.SalesArea.IsActive).Select(c => c.SalesArea.Name).FirstOrDefault(),
        o.AssignedRep!.FullName, o.Type, o.IsVerified, o.Latitude != null));

    /// <summary>Số điểm chưa xác minh và chưa có vị trí, theo các điều kiện lọc còn lại.</summary>
    public async Task<(int Unverified, int NoPin)> CountsAsync(UserScope s, OutletFilter f)
    {
        var q = Filter(s, f with { Unverified = false, NoPin = false });
        return (await q.CountAsync(o => !o.IsVerified), await q.CountAsync(o => o.Latitude == null));
    }

    /// <summary>Null khi không có hoặc ngoài phạm vi (BR-53).</summary>
    public Task<Outlet?> FindAsync(UserScope s, int id) =>
        scope.Outlets(s).AsNoTracking().Include(o => o.Commune).ThenInclude(c => c.Province).Include(o => o.AssignedRep).SingleOrDefaultAsync(o => o.Id == id);

    public async Task<ServiceResult<int>> SaveAsync(UserScope s, OutletInput input)
    {
        s.EnsureCanEditCatalog();
        var outlet = input.Id is { } id ? await scope.Outlets(s).SingleOrDefaultAsync(o => o.Id == id) : new Outlet();
        if (outlet is null) return ServiceResult<int>.Fail("Không tìm thấy điểm bán này.");

        var defs = await fields.ActiveAsync(CustomFieldEntity.Outlet);
        var errors = CustomFieldService.Validate(defs, input.CustomFields);
        if (input.Name?.Trim().Length is not (>= 3 and <= 150)) errors["Name"] = "Nhập tên điểm bán, từ 3 đến 150 ký tự.";
        var (phone, second) = (PhoneNumber.Fix(input.Phone), PhoneNumber.Fix(input.SecondaryPhone));
        if (phone.Kind == PhoneFixKind.Invalid) errors["Phone"] = BadPhone;
        if (second.Kind == PhoneFixKind.Invalid) errors["SecondaryPhone"] = BadPhone;
        if (!await scope.Communes(s).AnyAsync(c => c.Id == input.CommuneId)) errors["CommuneId"] = "Chọn xã, phường.";
        var (lat, lng, pinError) = GeoPoint.Parse(input.Latitude, input.Longitude);
        if (pinError is not null) errors["Latitude"] = pinError;
        if (input.AssignedRepId is { } rep && rep != outlet.AssignedRepId && !await scope.Reps(s).AnyAsync(u => u.Id == rep)) errors["AssignedRepId"] = "Chọn một chuyên viên đang làm việc.";
        if (errors.Count > 0) return ServiceResult<int>.Fail(errors);

        if (outlet.Id == 0)
        {
            outlet.Code = await NextCodeAsync();
            (outlet.CreatedById, outlet.IsVerified, outlet.VerifiedById, outlet.VerifiedAtUtc) = (s.UserId, true, s.UserId, clock.UtcNow);
            db.Outlets.Add(outlet);
        }
        (outlet.Name, outlet.OwnerName, outlet.Phone, outlet.SecondaryPhone) = (input.Name!.Trim(), Clean(input.OwnerName), phone.Value, second.Value);
        (outlet.Address, outlet.CommuneId, outlet.Type, outlet.Latitude, outlet.Longitude) = (Clean(input.Address), input.CommuneId, input.Type, lat, lng);
        (outlet.RetailLicenseNo, outlet.RetailLicenseExpiry) = (Clean(input.RetailLicenseNo), input.RetailLicenseExpiry);
        outlet.AssignedRepId = input.AssignedRepId ?? await areas.PrimaryRepOfCommuneAsync(input.CommuneId, clock.BusinessDate(clock.UtcNow));
        outlet.CustomFields = CustomFieldService.Merge(outlet.CustomFields, defs, input.CustomFields);
        await db.SaveChangesAsync();
        return ServiceResult<int>.Success(outlet.Id);
    }

    public async Task<string> NextCodeAsync() =>
        $"DB{await db.Database.SqlQuery<long>($"SELECT nextval('outlet_code_seq') AS \"Value\"").SingleAsync():D6}";

    private static string? Clean(string? v) => string.IsNullOrWhiteSpace(v) ? null : v.Trim();
}
