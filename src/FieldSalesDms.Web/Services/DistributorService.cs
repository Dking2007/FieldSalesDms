using FieldSalesDms.Web.Data;
using FieldSalesDms.Web.Domain;
using Microsoft.EntityFrameworkCore;

namespace FieldSalesDms.Web.Services;

public record DistributorInput(int? Id, string? Name, int BranchId, string? Address, string? ContactName, string? Phone, string? Latitude, string? Longitude, string? LicenseNo, DateOnly? LicenseExpiresOn, string? Note);

/// <summary>Sổ nhà phân phối (BR-187) và tồn đầu (BR-184).</summary>
public class DistributorService(AppDbContext db, ScopeService scope, UploadService uploads, IClock clock, IAuditContext audit)
{
    private const string NotFound = "Không tìm thấy nhà phân phối này.";
    private const int LicenseWarnDays = 30;

    private static readonly HashSet<(DistributorStatus From, DistributorStatus To)> Moves =
    [
        (DistributorStatus.Registering, DistributorStatus.Active), (DistributorStatus.Active, DistributorStatus.Suspended), (DistributorStatus.Suspended, DistributorStatus.Active),
        (DistributorStatus.Active, DistributorStatus.Stopped), (DistributorStatus.Suspended, DistributorStatus.Stopped),
    ];

    public static IEnumerable<DistributorStatus> NextOf(DistributorStatus from) => Moves.Where(m => m.From == from).Select(m => m.To);

    public Task<List<Distributor>> ListAsync(UserScope s) =>
        scope.Distributors(s).AsNoTracking().Include(d => d.Province).OrderBy(d => d.Status).ThenBy(d => d.Name).ToListAsync();

    public Task<Distributor?> FindAsync(UserScope s, int id) =>
        scope.Distributors(s).AsNoTracking().Include(d => d.Province).Include(d => d.Branch).Include(d => d.Warehouses).SingleOrDefaultAsync(d => d.Id == id);

    /// <summary>Hồ sơ mới luôn ở Đang đăng ký, kèm kho đầu tiên ở chính địa chỉ đó.</summary>
    public async Task<ServiceResult<int>> SaveAsync(UserScope s, DistributorInput input)
    {
        s.EnsureCanEditCatalog();
        var d = input.Id is { } id ? await scope.Distributors(s).SingleOrDefaultAsync(x => x.Id == id) : new Distributor();
        if (d is null) return ServiceResult<int>.Fail(NotFound);

        var errors = new Dictionary<string, string>();
        var name = input.Name?.Trim() ?? "";
        if (name.Length is 0 or > 100) errors["Name"] = "Nhập tên nhà phân phối, tối đa 100 ký tự.";
        else if (await db.Distributors.AnyAsync(x => x.Id != d.Id && x.Name.ToLower() == name.ToLower())) errors["Name"] = "Đã có nhà phân phối tên này.";
        var branch = await scope.Branches(s).SingleOrDefaultAsync(b => b.Id == input.BranchId);
        if (branch is null) errors["BranchId"] = "Chọn phân hiệu.";
        var phone = PhoneNumber.Fix(input.Phone);
        if (phone.Kind == PhoneFixKind.Invalid) errors["Phone"] = OutletService.BadPhone;
        var (lat, lng, pinError) = GeoPoint.Parse(input.Latitude, input.Longitude);
        if (pinError is not null) errors["Latitude"] = pinError;
        if (errors.Count > 0) return ServiceResult<int>.Fail(errors);

        (d.Name, d.BranchId, d.ProvinceId, d.Phone, d.Lat, d.Lng) = (name, branch!.Id, branch.ProvinceId, phone.Value, lat, lng);
        (d.Address, d.ContactName, d.LicenseNo, d.LicenseExpiresOn, d.Note) = (Clean(input.Address), Clean(input.ContactName), Clean(input.LicenseNo), input.LicenseExpiresOn, Clean(input.Note));
        if (d.Id == 0)
        {
            d.Warehouses.Add(new DistributorWarehouse { Name = "Kho chính", Address = d.Address, Lat = lat, Lng = lng });
            db.Distributors.Add(d);
        }
        await db.SaveChangesAsync();
        return ServiceResult<int>.Success(d.Id);
    }

    public async Task<string?> SetLicensePhotoAsync(UserScope s, int id, Stream content)
    {
        s.EnsureCanEditCatalog();
        if (await scope.Distributors(s).SingleOrDefaultAsync(x => x.Id == id) is not { } d) return NotFound;
        try { d.LicensePhotoPath = await uploads.SaveImageAsync(content, "licenses"); }
        catch (ArgumentException e) { return e.Message; }
        await db.SaveChangesAsync();
        return null;
    }

    public async Task<string?> ChangeStatusAsync(UserScope s, int id, DistributorStatus to, string? reason)
    {
        s.EnsureCanEditCatalog();
        if (await scope.Distributors(s).SingleOrDefaultAsync(x => x.Id == id) is not { } d) return NotFound;
        if (!Moves.Contains((d.Status, to))) return $"Không chuyển được từ {Labels.Of(d.Status)} sang {Labels.Of(to)}.";
        if (to == DistributorStatus.Active)
        {
            var today = clock.BusinessDate(clock.UtcNow);
            string[] missing = [.. d.Phone is null ? ["điện thoại"] : Array.Empty<string>(), .. d.LicenseNo is null ? ["số giấy phép"] : Array.Empty<string>(), .. d.LicenseExpiresOn is null ? ["ngày hết hạn giấy phép"] : Array.Empty<string>()];
            if (missing.Length > 0) return $"Chưa đủ giấy tờ: thiếu {string.Join(", ", missing)}.";
            if (d.LicenseExpiresOn < today) return "Giấy phép đã hết hạn.";
            d.ActivatedAtUtc ??= clock.UtcNow;
        }
        else if (string.IsNullOrWhiteSpace(reason)) return "Hãy ghi lý do.";
        d.Status = to;
        audit.Reason = Clean(reason);
        await db.SaveChangesAsync();
        return null;
    }

    /// <summary>Thiếu ngày hết hạn cũng phải nhắc.</summary>
    public static bool LicenseExpiringSoon(DateOnly? expiresOn, DateOnly today) => expiresOn is not { } d || d < today.AddDays(LicenseWarnDays);

    public async Task<string?> SaveWarehouseAsync(UserScope s, int distributorId, int? id, string? name, string? address, bool isActive)
    {
        s.EnsureCanEditCatalog();
        var d = await scope.Distributors(s).Include(x => x.Warehouses).SingleOrDefaultAsync(x => x.Id == distributorId);
        if (d is null) return NotFound;
        var w = id is null ? new DistributorWarehouse() : d.Warehouses.SingleOrDefault(x => x.Id == id);
        if (w is null) return "Không tìm thấy kho này.";
        name = name?.Trim() ?? "";
        if (name.Length is 0 or > 100) return "Nhập tên kho, tối đa 100 ký tự.";
        if (d.Warehouses.Any(x => x != w && x.Name.Equals(name, StringComparison.OrdinalIgnoreCase))) return "Nhà phân phối này đã có kho tên đó.";
        if (!isActive && !d.Warehouses.Any(x => x != w && x.IsActive)) return "Cần ít nhất một kho đang dùng.";
        (w.Name, w.Address, w.IsActive) = (name, Clean(address), isActive);
        if (id is null) d.Warehouses.Add(w);
        await db.SaveChangesAsync();
        return null;
    }

    /// <summary>Số bao còn cuối ngày asOf. Sản phẩm không có trong quantities thì giữ nguyên.</summary>
    public async Task<string?> SetOpeningStockAsync(UserScope s, int distributorId, DateOnly? asOf, IReadOnlyDictionary<int, int> quantities)
    {
        s.EnsureCanEditCatalog();
        if (await scope.Distributors(s).SingleOrDefaultAsync(x => x.Id == distributorId) is not { } d) return NotFound;
        if (asOf is not { } day) return "Chọn ngày kiểm.";
        if (day > clock.BusinessDate(clock.UtcNow)) return "Ngày kiểm không được sau hôm nay.";
        if (quantities.Count == 0) return "Hãy nhập ít nhất một sản phẩm.";
        if (quantities.Values.Any(q => q < 0)) return "Số bao không được âm.";
        var products = await db.Products.Where(p => quantities.Keys.Contains(p.Id)).ToListAsync();
        var old = await db.DistributorOpeningStocks.Where(x => x.DistributorId == distributorId && x.AsOf == day).ToListAsync();
        foreach (var p in products)
        {
            var row = old.SingleOrDefault(x => x.ProductId == p.Id);
            if (row is null) db.DistributorOpeningStocks.Add(row = new DistributorOpeningStock { Distributor = d, Product = p, AsOf = day });
            row.Quantity = quantities[p.Id];
        }
        await db.SaveChangesAsync();
        return null;
    }

    private static string? Clean(string? v) => string.IsNullOrWhiteSpace(v) ? null : v.Trim();
}
