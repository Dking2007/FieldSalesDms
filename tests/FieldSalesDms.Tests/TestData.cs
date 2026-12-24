using FieldSalesDms.Web.Data;
using FieldSalesDms.Web.Domain;
using FieldSalesDms.Web.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace FieldSalesDms.Tests;

/// <summary>Dữ liệu cho từng test. Cả bộ test dùng chung một CSDL nên tên luôn kèm hậu tố riêng.</summary>
public static class TestData
{
    private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, byte> _issued = new();

    /// <summary>
    /// 6 ký tự hex chưa từng trả trong lượt chạy này. Chỉ lấy ngẫu nhiên thì vài nghìn mã (điểm bán, xã, sản phẩm…) cũng đủ để
    /// thỉnh thoảng trùng chỉ mục duy nhất trong CSDL dùng chung, làm test hỏng lúc được lúc không.
    /// </summary>
    public static string Unique()
    {
        while (true)
        {
            var u = Guid.NewGuid().ToString("N")[..6];
            if (_issued.TryAdd(u, 0)) return u;
        }
    }

    private static int _phone;

    /// <summary>Số di động hợp lệ chưa ai dùng.</summary>
    public static string Phone() => $"097{Interlocked.Increment(ref _phone):D7}";

    public static Task<AppUser> NewUserAsync(this AppFixture app, string role, int? branchId = null, int? supervises = null) =>
        app.AddUserAsync(Phone(), "Người thử " + Unique(), role, branchId: branchId, supervises: supervises);

    /// <summary>Phân hiệu mới ở tỉnh Lạng Sơn.</summary>
    public static async Task<int> NewBranchAsync(this AppFixture app)
    {
        using var scope = app.Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var b = new Branch { Name = "PH " + Unique(), ProvinceId = await db.Provinces.Where(p => p.Name == "Lạng Sơn").Select(p => p.Id).SingleAsync() };
        db.Branches.Add(b);
        await db.SaveChangesAsync();
        return b.Id;
    }

    /// <summary>Xã riêng ở Lạng Sơn, để không lẫn khu vực của test khác. name có thì tên xã là name kèm hậu tố riêng.</summary>
    public static async Task<int> NewCommuneAsync(this AppFixture app, string? name = null)
    {
        using var scope = app.Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var u = Unique();
        var full = (name ?? "Thử") + " " + u;
        var c = new Commune { Code = "T" + u, Name = full, SearchText = TextSearch.Fold(full), ProvinceId = await db.Provinces.Where(p => p.Name == "Lạng Sơn").Select(p => p.Id).SingleAsync() };
        db.Communes.Add(c);
        await db.SaveChangesAsync();
        return c.Id;
    }

    /// <summary>Điểm bán ghi thẳng vào CSDL, không qua service. commune là tên xã trong dữ liệu mẫu, hoặc để trống và truyền communeId.</summary>
    public static async Task<int> NewOutletAsync(this AppFixture app, string name, string commune = "Vũ Lễ", Guid? rep = null, string? phone = null, int? communeId = null, string? owner = null)
    {
        using var scope = app.Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var o = new Outlet
        {
            Code = "T" + Unique(), Name = name, OwnerName = owner, Phone = phone, AssignedRepId = rep, IsVerified = true,
            CommuneId = communeId ?? await db.Communes.Where(c => c.Name == commune).Select(c => c.Id).FirstAsync(),
        };
        db.Outlets.Add(o);
        await db.SaveChangesAsync();
        return o.Id;
    }

    /// <summary>Khu vực mới gồm đúng một xã mới, có người phụ trách chính nếu truyền rep.</summary>
    public static async Task<(int AreaId, int CommuneId)> NewAreaAsync(this AppFixture app, int branchId, Guid? rep = null)
    {
        var commune = await app.NewCommuneAsync();
        using var scope = app.Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var a = new SalesArea { Name = "KV " + Unique(), BranchId = branchId };
        a.Communes.Add(new SalesAreaCommune { CommuneId = commune });
        if (rep is { } r) a.Assignments.Add(new SalesAreaAssignment { RepId = r, Role = AreaRole.Primary, FromDate = new(2026, 1, 1) });
        db.SalesAreas.Add(a);
        await db.SaveChangesAsync();
        return (a.Id, commune);
    }

    /// <summary>Nhà phân phối ghi thẳng vào CSDL, đủ giấy tờ, kèm kho chính.</summary>
    public static async Task<int> NewDistributorAsync(this AppFixture app, int? branchId = null, DistributorStatus status = DistributorStatus.Active, string? name = null, DateOnly? activatedOn = null,
        double? lat = null, double? lng = null)
    {
        using var scope = app.Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var branch = branchId ?? app.BranchAId;
        var d = new Distributor
        {
            Name = name ?? "Đại lý " + Unique(), BranchId = branch, ProvinceId = await db.Branches.Where(b => b.Id == branch).Select(b => b.ProvinceId).SingleAsync(), Phone = Phone(),
            LicenseNo = "GP-1", LicenseExpiresOn = new(2030, 1, 1), Status = status, ActivatedAtUtc = activatedOn?.ToDateTime(new(5, 0), DateTimeKind.Utc), Lat = lat, Lng = lng,
        };
        d.Warehouses.Add(new DistributorWarehouse { Name = "Kho chính", Lat = lat, Lng = lng });
        db.Distributors.Add(d);
        await db.SaveChangesAsync();
        return d.Id;
    }

    /// <summary>Kho chính của nhà phân phối do NewDistributorAsync tạo.</summary>
    public static async Task<int> MainWarehouseAsync(this AppFixture app, int distributorId)
    {
        using var scope = app.Factory.Services.CreateScope();
        return await scope.ServiceProvider.GetRequiredService<AppDbContext>().DistributorWarehouses.Where(w => w.DistributorId == distributorId).OrderBy(w => w.Id).Select(w => w.Id).FirstAsync();
    }

    /// <summary>Chuyên viên mới (tồn bắt đầu từ 0) ở phân hiệu branchId, mặc định phân hiệu A.</summary>
    public static Task<AppUser> NewRepAsync(this AppFixture app, int? branchId = null) => app.NewUserAsync(AppRoles.Rep, branchId ?? app.BranchAId);

    /// <summary>Giám sát chỉ phụ trách phân hiệu branchId.</summary>
    public static Task<AppUser> NewSupervisorAsync(this AppFixture app, int branchId) => app.NewUserAsync(AppRoles.Supervisor, supervises: branchId);

    public static async Task<Product> NewProductAsync(this AppFixture app, string? name = null, ProductStatus status = ProductStatus.Regular, decimal price = 0, DateOnly? launchDate = null)
    {
        using var scope = app.Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var u = Unique();
        var p = new Product { Code = "P" + u, Name = name ?? "Hàng " + u, ShortName = "T" + u, Status = status, Price = price, LaunchDate = launchDate };
        db.Products.Add(p);
        await db.SaveChangesAsync();
        return p;
    }

    /// <summary>Dòng ảnh ghi thẳng vào CSDL (không có file), đủ để gắn vào phiếu khi gọi thẳng service.</summary>
    public static async Task<Guid> NewPhotoAsync(this AppFixture app, Guid repId, PhotoKind kind = PhotoKind.ReceiptDocument)
    {
        using var scope = app.Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var p = new Photo { Id = Guid.NewGuid(), RepId = repId, Kind = kind, RelativePath = $"photos/test/{Guid.NewGuid():N}.jpg", ContentType = "image/jpeg", BusinessDate = new(2026, 12, 15), UploadedAtUtc = DateTime.UtcNow };
        db.Photos.Add(p);
        await db.SaveChangesAsync();
        return p.Id;
    }

    /// <summary>Chuyên viên lập phiếu nhận qua service (ảnh giả, nhà phân phối mới cùng phân hiệu nếu không truyền). Trả mã phiếu.</summary>
    public static async Task<int> ReceiveAsync(this AppFixture app, AppUser rep, params (int Product, int Qty)[] lines) => await app.ReceiveAtAsync(rep, null, lines);

    public static async Task<int> ReceiveAtAsync(this AppFixture app, AppUser rep, int? distributorId, params (int Product, int Qty)[] lines)
    {
        var d = distributorId ?? await app.NewDistributorAsync(rep.BranchId);
        var wh = await app.MainWarehouseAsync(d);
        var photo = await app.NewPhotoAsync(rep.Id);
        await using var scope = app.ScopeAs(rep.Id, AppRoles.Rep);
        var sp = scope.ServiceProvider;
        var r = await sp.GetRequiredService<StockService>().CreateReceiptAsync(await sp.GetRequiredService<ScopeService>().CurrentAsync(),
            new NewReceipt(Guid.NewGuid(), d, wh, photo, null, null, lines.Select(l => new ReceiptLineInput(l.Product, l.Qty)).ToList()));
        return r.Ok ? r.Value!.Id : throw new InvalidOperationException(r.Error);
    }
}
