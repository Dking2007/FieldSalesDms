using FieldSalesDms.Web.Data;
using FieldSalesDms.Web.Domain;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace FieldSalesDms.Web.Services;

public record DemoResult(int Created, string Message);

/// <summary>
/// Dữ liệu mẫu, chỉ cho máy phát triển và máy chạy thử (BR-182). Tên, số điện thoại, hình ảnh đều bịa. 6 phân hiệu ở 6 tỉnh như bản mẫu, hơn 1 năm chứng từ.
/// Danh mục xã chưa có thì tạo vài xã mã DEMO01… (tên có chữ "(demo)"), không bịa danh mục xã thật. Phần chứng từ ở DemoDataService.Documents.cs.
/// </summary>
public partial class DemoDataService(AppDbContext db, IHostEnvironment env, IConfiguration config, UserManager<AppUser> users, IClock clock, IOptions<StorageOptions> storage)
{
    private const string Marker = "D-SPA";
    private const string PhotoFolder = "photos/demo";
    public const int CommunesPerSite = 4, OutletsPerSite = 40, HistoryDays = 400;

    /// <summary>Địa bàn mẫu: tỉnh, phân hiệu, nhà phân phối, tâm các điểm bán, sản lượng năm nay so cùng kỳ (khác nhau để bản đồ có đủ xanh, cam, đỏ).
    /// Tỉnh không có trong danh mục thì bỏ qua địa bàn đó.</summary>
    private static readonly (string Province, string Branch, string Distributor, double Lat, double Lng, double Growth)[] Sites =
    [
        ("Lạng Sơn", "Lạng Sơn", "NPP Hoàng Long", 21.85, 106.62, 1.04),
        ("Cao Bằng", "Cao Bằng", "NPP Thanh Sơn", 22.67, 106.25, 1.02),
        ("Thái Nguyên", "Thái Nguyên", "NPP Gia Phú", 21.62, 105.84, 0.90),
        ("Bắc Ninh", "Bắc Giang", "NPP Đức Thịnh", 21.30, 106.20, 1.08),
        ("Quảng Ninh", "Quảng Ninh", "NPP Thành Đạt", 21.12, 107.05, 0.93),
        ("Ninh Bình", "Ninh Bình", "NPP Bảo Châu", 20.26, 105.95, 0.80),
    ];

    private static readonly string[] RepNames =
    [
        "Trần Minh Khang", "Lê Hoàng Nam", "Ngô Gia Bảo", "Đặng Thu Trang", "Bùi Quang Huy", "Phan Anh Tuấn",
        "Hồ Ngọc Mai", "Võ Đức Thịnh", "Dương Minh Quân", "Lý Thanh Hương", "Mạc Văn Lộc", "Tạ Quốc Bảo",
    ];

    private static readonly string[] ShopFirst = ["Hùng", "Minh", "Thanh", "Ngọc", "Kim", "Bảo", "Phúc", "Tuấn", "Thu", "Hải", "Bích", "Hồng", "Quang", "Đức", "Mai", "Lan", "Sơn", "Tiến", "Hoa", "Yến"];
    private static readonly string[] ShopSecond = ["Cường", "Ngọc", "Hà", "Phát", "Lộc", "Thủy", "An", "Bình", "Tâm", "Hưng", "Liên", "Thịnh", "Oanh"];
    private static readonly string[] ShopKinds = ["Đại lý", "Tạp hóa", "Cửa hàng", "Tạp hóa", "Quán"];

    public bool IsAllowed => (env.IsDevelopment() || env.IsStaging()) && config.GetValue("Demo:Enabled", false);

    /// <summary>Gọi trước mọi thao tác với CSDL.</summary>
    public void EnsureAllowed()
    {
        if (!IsAllowed) throw new InvalidOperationException("Dữ liệu demo chỉ nạp ở máy phát triển hoặc máy chạy thử, không nạp vào bản vận hành.");
    }

    public async Task<DemoResult> LoadAsync()
    {
        EnsureAllowed();
        if (await db.Products.AnyAsync(p => p.Code == Marker)) return new(0, "Đã có dữ liệu demo.");
        if (await db.Branches.AnyAsync() || await db.Products.AnyAsync()) return new(0, "Cơ sở dữ liệu đã có phân hiệu hoặc sản phẩm, không nạp đè dữ liệu demo.");
        await using var tx = await db.Database.BeginTransactionAsync();
        // Nhật ký nối chuỗi băm đọc dòng cuối ở mỗi lần thêm; bảng còn trống thì PostgreSQL chọn quét cả bảng và nạp mất 6 phút
        await db.Database.ExecuteSqlRawAsync("SET LOCAL enable_seqscan = off");
        var names = Sites.Select(x => x.Province).ToList();
        var provinces = await db.Provinces.Where(p => names.Contains(p.Name)).ToDictionaryAsync(p => p.Name, p => p.Id);
        if (!provinces.ContainsKey("Lạng Sơn")) return new(0, "Chưa có tỉnh Lạng Sơn trong danh mục địa bàn.");
        var sites = Sites.Where(x => provinces.ContainsKey(x.Province)).ToArray();

        var communes = new List<Commune[]>();
        var demoNo = 0;
        foreach (var site in sites)
        {
            var pid = provinces[site.Province];
            var mine = await db.Communes.Where(c => c.ProvinceId == pid).OrderBy(c => c.Id).Take(CommunesPerSite).ToArrayAsync();
            if (mine.Length < CommunesPerSite)
            {
                // Danh mục xã thật chưa có (data/seed/communes.csv đang chờ): tạo vài xã demo cho riêng bộ dữ liệu mẫu, không phải danh mục thật
                mine = [.. Enumerable.Range(0, CommunesPerSite).Select(_ =>
                {
                    var name = $"Xã số {++demoNo} (demo)";
                    return new Commune { Code = $"DEMO{demoNo:D2}", Name = name, SearchText = TextSearch.Fold(name), ProvinceId = pid };
                })];
                db.Communes.AddRange(mine);
            }
            communes.Add(mine);
        }
        await db.SaveChangesAsync();

        var now = clock.UtcNow;
        var today = clock.BusinessDate(now);
        var first = today.AddDays(-HistoryDays);
        var start = new DateOnly(first.Year, first.Month, 1); // đầu tháng, để tháng trước đó là sổ cũ trọn tháng
        Branch[] branches = [.. sites.Select(x => new Branch { Name = x.Branch, ProvinceId = provinces[x.Province] })];
        // Mỗi phân hiệu 2 khu vực, đặt tên theo xã đầu tiên, mỗi khu vực 1 chuyên viên phụ trách
        SalesArea[] areas = [.. branches.SelectMany((b, i) => Enumerable.Range(0, 2).Select(k => new SalesArea { Name = AreaName(communes[i][k].Name), Branch = b, SortOrder = 2 * i + k + 1 }))];
        for (var i = 0; i < sites.Length; i++)
            for (var c = 0; c < CommunesPerSite; c++) areas[2 * i + c % 2].Communes.Add(new SalesAreaCommune { CommuneId = communes[i][c].Id });
        var launch = today.AddDays(-38);
        Product[] products = [.. new[] { (Marker, "Sản phẩm A", 12000m), ("D-SPB", "Sản phẩm B", 15000m), ("D-SPC", "Sản phẩm C", 9000m), ("D-SPD", "Sản phẩm D", 10000m) }
            .Select((p, i) => new Product { Code = p.Item1, Name = p.Item2, ShortName = p.Item2, Price = p.Item3, SortOrder = i + 1 })];
        (products[1].LaunchDate, products[1].Status, products[1].SellingPoints) = (launch, ProductStatus.New, "Điếu mảnh, vị nhẹ, hợp điểm bán gần chợ, quán cà phê.");
        Distributor[] distributors = [.. branches.Select((b, i) => new Distributor
        {
            Name = sites[i].Distributor, Branch = b, ProvinceId = b.ProvinceId, Phone = $"09000001{i:D2}", LicenseNo = $"DEMO-{i + 1}", LicenseExpiresOn = today.AddYears(2), Status = DistributorStatus.Active, ActivatedAtUtc = now,
            Warehouses = { new DistributorWarehouse { Name = "Kho chính" } },
        })];
        db.AddRange([.. branches, .. areas, .. products, .. distributors]);
        await db.SaveChangesAsync();

        WritePicture("chu-ky.svg", DemoPictures.Signature);
        WritePicture("phieu-cu.svg", DemoPictures.Receipt("Nhà phân phối", "minh họa", start, "Chuyên viên", []));
        var reps = await AddRepsAsync(branches, areas, start);
        var outlets = await AddOutletsAsync([.. sites.Select(x => (x.Lat, x.Lng, x.Growth))], communes, reps, start, today, now);
        var documents = await AddDocumentsAsync([.. sites.Select(x => x.Growth)], distributors, products, reps, outlets, launch, start, today, now);
        // Ngưỡng hạng chưa đặt thì mọi điểm đều chưa có hạng; đặt mức mẫu để bản đồ có đủ bốn hạng
        await db.Settings.Where(x => x.Key == "OutletTierThresholds" && (x.Value == null || x.Value == "")).ExecuteUpdateAsync(u => u.SetProperty(x => x.Value, "1500000,2000000,2600000,5500000"));
        await tx.CommitAsync();
        await db.Database.ExecuteSqlRawAsync("ANALYZE"); // vừa nạp vài chục nghìn dòng, chưa có thống kê thì các bảng tổng hợp ngay sau đây chạy rất lâu
        var created = branches.Length + areas.Length + products.Length + distributors.Length + reps.Count + sites.Length * OutletsPerSite + documents;
        return new(created, $"Đã nạp {created} mục demo.");
    }

    private static string AreaName(string commune) => new[] { "Xã ", "Phường ", "Thị trấn " }.FirstOrDefault(commune.StartsWith) is { } p ? commune[p.Length..] : commune;

    private async Task<List<AppUser>> AddRepsAsync(Branch[] branches, SalesArea[] areas, DateOnly start)
    {
        // Tài khoản chuyên viên đã tạo sẵn để chạy thử mà chưa có phân hiệu thì nhận khu vực đầu tiên, để khu điện thoại cũng có số
        var repRole = await db.Roles.Where(r => r.Name == AppRoles.Rep).Select(r => r.Id).SingleAsync();
        var existing = await db.Users.Where(u => u.BranchId == null && db.UserRoles.Any(ur => ur.UserId == u.Id && ur.RoleId == repRole)).OrderBy(u => u.UserName).FirstOrDefaultAsync();
        List<AppUser> reps = [];
        for (var i = 0; i < areas.Length; i++)
        {
            var u = i == 0 ? existing : null;
            if (u is null)
            {
                // Không có mật khẩu, muốn đăng nhập thử thì cấp mật khẩu tạm ở trang Người dùng
                u = new AppUser { UserName = $"09000002{i:D2}", PhoneNumber = $"09000002{i:D2}", FullName = RepNames[i], Status = AccountStatus.Active };
                var r = await users.CreateAsync(u);
                if (!r.Succeeded) throw new InvalidOperationException(string.Join("; ", r.Errors.Select(e => e.Description)));
                await users.AddToRoleAsync(u, AppRoles.Rep);
            }
            (u.BranchId, u.StartDate) = (branches[i / 2].Id, start.AddDays(-30));
            reps.Add(u);
            db.SalesAreaAssignments.Add(new SalesAreaAssignment { SalesArea = areas[i], RepId = u.Id, Role = AreaRole.Primary, FromDate = start });
        }
        await db.SaveChangesAsync();
        return reps;
    }

    /// <summary>Điểm bán kèm ảnh mặt tiền. Trả các điểm đang được ghé, theo chuyên viên phụ trách.</summary>
    private async Task<Dictionary<Guid, List<DemoOutlet>>> AddOutletsAsync((double Lat, double Lng, double Growth)[] sites, List<Commune[]> communes, List<AppUser> reps, DateOnly start, DateOnly today, DateTime now)
    {
        var random = new Random(1); // cố định để lần nào nạp cũng giống nhau
        List<(Outlet Outlet, DateOnly? StoppedOn, bool IsFresh)> all = [];
        for (var i = 0; i < sites.Length; i++)
            for (var k = 0; k < OutletsPerSite; k++)
            {
                var n = all.Count;
                var rep = reps[2 * i + k % 2];
                // Điểm cuối của mỗi địa bàn vừa được thêm, chờ xác minh; điểm đó ở địa bàn đầu trùng số điện thoại với một điểm cũ cách vài chục mét
                var fresh = k == OutletsPerSite - 1;
                var twin = fresh && i == 0 ? all[k - 4].Outlet : null;
                var licensed = k % 9 != 4 && !fresh;
                var outlet = new Outlet
                {
                    Code = $"DEMO{n + 1:D3}", Name = twin is null ? $"{ShopKinds[k % ShopKinds.Length]} {ShopFirst[n % 20]} {ShopSecond[(n * 3 + n / 20) % 13]}" : twin.Name + " 2",
                    Type = (k % ShopKinds.Length) switch { 0 => OutletType.Wholesaler2, 2 => OutletType.Store, _ => OutletType.Grocery },
                    OwnerName = $"{(k % 2 == 0 ? "Chị" : "Anh")} {ShopFirst[(n * 7 + 3) % 20]}", Phone = twin?.Phone ?? $"0900{30000 + n}0",
                    CommuneId = twin?.CommuneId ?? communes[i][k % CommunesPerSite].Id, AssignedRepId = rep.Id, CreatedById = rep.Id,
                    Latitude = (twin?.Latitude + 0.0006) ?? sites[i].Lat + (random.NextDouble() - 0.5) * 0.36, Longitude = (twin?.Longitude + 0.0004) ?? sites[i].Lng + (random.NextDouble() - 0.5) * 0.44,
                    IsVerified = !fresh, RetailLicenseNo = licensed ? $"GP-{n + 1:D4}" : null, RetailLicenseExpiry = licensed ? today.AddDays(200 + random.Next(900)) : null,
                };
                // Vài điểm đã ngừng mua 3 đến 7 tuần; địa bàn giảm mạnh có nhiều hơn
                var lapsed = !fresh && (k is 5 or 12 || (sites[i].Growth < 0.95 && k is 19 or 26) || (sites[i].Growth < 0.85 && k is 2 or 9 or 33));
                all.Add((outlet, lapsed ? today.AddDays(-random.Next(20, 50)) : null, fresh));
                db.Outlets.Add(outlet);
            }
        await db.SaveChangesAsync();

        for (var n = 0; n < all.Count; n++)
        {
            var o = all[n].Outlet;
            WritePicture(ShopFile(n), DemoPictures.Shop(o.Name, n + 7));
            var front = NewPhoto(o.AssignedRepId!.Value, PhotoKind.OutletFront, ShopFile(n), start, now);
            db.Photos.Add(front);
            o.FrontPhotoId = front.Id;
        }
        db.OutletChangeRequests.AddRange(new[] { 8, 47 }.Select(n => all[n].Outlet).Select((o, i) => new OutletChangeRequest
        {
            OutletId = o.Id, RequestedById = o.AssignedRepId!.Value, RequestedAtUtc = now.AddHours(-20 - 70 * i), Kind = ChangeRequestKind.Edit, Status = ChangeRequestStatus.Pending,
            Changes = $$$"""{"OwnerName":{"Old":"{{{o.OwnerName}}}","New":"Chị Thắm"}}""",
        }));
        await db.SaveChangesAsync();
        // Ngày tạo do AuditInterceptor đặt là lúc nạp; đưa về đúng câu chuyện: điểm cũ có từ trước, điểm chờ xác minh mới thêm mấy hôm nay
        var created = clock.StartOfDayUtc(start.AddDays(-30));
        await db.Outlets.Where(o => o.IsVerified).ExecuteUpdateAsync(x => x.SetProperty(o => o.CreatedAtUtc, created));
        var freshIds = all.Where(x => x.IsFresh).Select(x => x.Outlet.Id).ToList();
        for (var i = 0; i < freshIds.Count; i++)
        {
            var (id, at) = (freshIds[i], now.AddDays(-1 - i % 4));
            await db.Outlets.Where(o => o.Id == id).ExecuteUpdateAsync(x => x.SetProperty(o => o.CreatedAtUtc, at));
        }

        return all.Select((x, n) => (x, n)).Where(x => !x.x.IsFresh).GroupBy(x => x.x.Outlet.AssignedRepId!.Value, x =>
            new DemoOutlet(x.x.Outlet.Id, x.x.Outlet.CommuneId, x.x.Outlet.Latitude!.Value, x.x.Outlet.Longitude!.Value, x.n, x.x.StoppedOn)).ToDictionary(g => g.Key, g => g.ToList());
    }

    private static string ShopFile(int index) => $"cua-hang-{index}.svg";

    private void WritePicture(string file, string svg)
    {
        var dir = Path.Combine(storage.Value.Root(env.ContentRootPath), PhotoFolder);
        Directory.CreateDirectory(dir);
        File.WriteAllText(Path.Combine(dir, file), svg);
    }

    private static Photo NewPhoto(Guid rep, PhotoKind kind, string file, DateOnly day, DateTime atUtc, double? lat = null, double? lng = null) => new()
    {
        Id = Guid.NewGuid(), RepId = rep, Kind = kind, RelativePath = $"{PhotoFolder}/{file}", ContentType = "image/svg+xml", Width = 720, Height = 480, BusinessDate = day, UploadedAtUtc = atUtc, TakenAtUtc = atUtc, Lat = lat, Lng = lng,
    };
}
