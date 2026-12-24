using FieldSalesDms.Web.Data;
using FieldSalesDms.Web.Domain;
using FieldSalesDms.Web.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace FieldSalesDms.Tests.M4;

/// <summary>
/// Dữ liệu cho test M4 (phiếu đơn, chốt ngày). Mỗi test tự tạo chuyên viên, điểm bán, sản phẩm riêng để tồn không lẫn nhau.
/// Giờ mặc định của test: <see cref="Now"/> = 10:00 thứ Tư 16/12/2026 giờ Việt Nam.
/// </summary>
public static class M4Data
{
    public static readonly DateTime Now = new(2026, 12, 16, 3, 0, 0, DateTimeKind.Utc);
    public static readonly DateOnly Today = new(2026, 12, 16);

    /// <summary>Giờ Việt Nam ngày d/12/2026 đổi ra UTC.</summary>
    public static DateTime Vn(int day, int hour, int minute = 0, int month = 12) => new DateTime(2026, month, day, hour, minute, 0, DateTimeKind.Utc).AddHours(-7);

    /// <summary>Chuyên viên đang hoạt động ở phân hiệu A (mặc định), tồn bắt đầu từ 0.</summary>
    public static Task<AppUser> NewRepAsync(this AppFixture app, int? branchId = null, AccountStatus status = AccountStatus.Active) =>
        status == AccountStatus.Active ? TestData.NewRepAsync(app, branchId) : NewRepWithStatusAsync(app, branchId, status);

    private static async Task<AppUser> NewRepWithStatusAsync(AppFixture app, int? branchId, AccountStatus status)
    {
        var rep = await TestData.NewRepAsync(app, branchId);
        using var scope = app.Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        await db.Users.Where(u => u.Id == rep.Id).ExecuteUpdateAsync(x => x.SetProperty(u => u.Status, status));
        rep.Status = status;
        return rep;
    }

    /// <summary>Sản phẩm giá 15 000 đ (mặc định), đang bán.</summary>
    public static Task<Product> NewProductAsync(this AppFixture app, string name, decimal price = 15_000, DateOnly? launchDate = null, ProductStatus status = ProductStatus.Regular) =>
        TestData.NewProductAsync(app, name, status, price, launchDate);

    /// <summary>Điểm bán của rep ghi thẳng vào CSDL tại (lat, lng), mặc định (21.0, 105.0), chưa xác minh, chưa có ảnh mặt tiền.</summary>
    public static async Task<int> NewOutletAtAsync(this AppFixture app, Guid repId, int? communeId = null, double? lat = 21.0, double? lng = 105.0, string name = "Tạp hóa Hòa",
        string? phone = null, bool verified = false, bool frontPhoto = false, int? orderCycleDays = null, DateTime? lastVisitAtUtc = null, bool consent = true)
    {
        var commune = communeId ?? await app.NewCommuneAsync();
        using var scope = app.Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var o = new Outlet
        {
            Code = "T" + TestData.Unique(), Name = name, Phone = phone, AssignedRepId = repId, CommuneId = commune, Latitude = lat, Longitude = lng,
            IsVerified = verified, OrderCycleDays = orderCycleDays, LastVisitAtUtc = lastVisitAtUtc,
            FrontPhotoId = frontPhoto ? await app.NewPhotoAsync(repId, PhotoKind.OutletFront) : null,
            OwnerConsentAtUtc = consent ? Now.AddDays(-30) : null, OwnerConsentVersion = consent ? "1" : null,
        };
        db.Outlets.Add(o);
        await db.SaveChangesAsync();
        return o.Id;
    }

    /// <summary>Nhận qty bao qua StockService (phiếu nhận thật), nhà phân phối mới cùng phân hiệu.</summary>
    public static Task<int> ReceiveAsync(this AppFixture app, AppUser rep, int productId, int qty) => TestData.ReceiveAsync(app, rep, (productId, qty));

    /// <summary>Kế hoạch một ngày ghi thẳng vào CSDL (ngày đã qua hay hôm nay vẫn ghi được, không qua quy tắc sửa của PlanService).</summary>
    public static async Task PlanAsync(this AppFixture app, Guid repId, DateOnly day, int[] communeIds, int[] outletIds, PlanDayType type = PlanDayType.Field)
    {
        using var scope = app.Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var week = WeekMath.WeekStartOf(day);
        var plan = await db.WeeklyPlans.Include(p => p.Days).FirstOrDefaultAsync(p => p.RepId == repId && p.WeekStart == week);
        if (plan is null)
        {
            plan = new WeeklyPlan { RepId = repId, WeekStart = week, Status = PlanStatus.Submitted, SubmittedAtUtc = Now.AddDays(-5) };
            db.WeeklyPlans.Add(plan);
        }
        var d = new PlanDay { Date = day, DayType = type };
        foreach (var c in communeIds) d.Communes.Add(new PlanDayCommune { CommuneId = c });
        for (var i = 0; i < outletIds.Length; i++) d.Outlets.Add(new PlanDayOutlet { OutletId = outletIds[i], Sequence = i + 1 });
        plan.Days.Add(d);
        await db.SaveChangesAsync();
    }

    /// <summary>Phiếu đơn ghi thẳng vào CSDL, không qua VisitService (không kiểm tồn, không gắn cờ). Có dòng hàng thì là phiếu có bán.</summary>
    public static async Task<int> InsertVisitAsync(this AppFixture app, Guid repId, int outletId, Guid? clientId = null, (int ProductId, int Qty)[]? lines = null,
        DateTime? visitedAtUtc = null, VisitStatus status = VisitStatus.Saved, bool cancelled = false, string? note = null)
    {
        using var scope = app.Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var at = visitedAtUtc ?? Now;
        var v = new Visit
        {
            ClientId = clientId ?? Guid.NewGuid(), RepId = repId, OutletId = outletId, StartedAtUtc = at, VisitedAtUtc = at, ReceivedAtUtc = at,
            BusinessDate = DateOnly.FromDateTime(at.AddHours(7)), Result = lines is { Length: > 0 } ? VisitResult.Sold : VisitResult.NotSold,
            NoSaleReasonId = lines is { Length: > 0 } ? null : await db.NoSaleReasons.OrderBy(r => r.SortOrder).Select(r => (int?)r.Id).FirstAsync(),
            EntryMode = EntryMode.OnSite, Status = status, NeedsFixReason = status == VisitStatus.NeedsFix ? NeedsFixReason.InsufficientStock : null,
            IsCancelled = cancelled, CancelReason = cancelled ? "Lập nhầm" : null, Note = note,
        };
        foreach (var (p, q) in lines ?? []) v.Lines.Add(new VisitLine { ProductId = p, Quantity = q, UnitPrice = 15_000, Amount = 15_000m * q });
        v.TotalAmount = v.Lines.Sum(l => l.Amount);
        db.Visits.Add(v);
        await db.SaveChangesAsync();
        return v.Id;
    }

    /// <summary>Ngày đã chốt, ghi thẳng DayClose (dùng cho test cần "ngày đã chốt").</summary>
    public static async Task CloseDayAsync(this AppFixture app, Guid repId, DateOnly day, string summary = "{}")
    {
        using var scope = app.Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        db.DayCloses.Add(new DayClose { RepId = repId, BusinessDate = day, ClosedAtUtc = Now, Summary = summary });
        await db.SaveChangesAsync();
    }

    /// <summary>Ảnh phiếu đơn của rep ghi thẳng vào CSDL (chưa gắn phiếu nào). meta: giờ chụp, GPS, mã băm.</summary>
    public static async Task<Guid> VisitPhotoAsync(this AppFixture app, Guid repId, DateTime? takenAtUtc = null, double? lat = null, double? lng = null, long? hash = null, bool fallback = false)
    {
        using var scope = app.Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var p = new Photo
        {
            Id = Guid.NewGuid(), RepId = repId, Kind = PhotoKind.VisitCheckIn, RelativePath = $"photos/test/{Guid.NewGuid():N}.jpg", ContentType = "image/jpeg",
            BusinessDate = Today, UploadedAtUtc = takenAtUtc ?? Now, TakenAtUtc = takenAtUtc, Lat = lat, Lng = lng, Hash = hash, IsFallback = fallback,
        };
        db.Photos.Add(p);
        await db.SaveChangesAsync();
        return p.Id;
    }

    /// <summary>Phiếu có bán tại chỗ, lập lúc <see cref="Now"/>, GPS (21.0, 105.0) độ chính xác 10 m, mở phiếu 5 phút trước.</summary>
    public static VisitInput Sold(int outletId, Guid? photoId, params (int ProductId, int Qty)[] lines) =>
        new(Guid.NewGuid(), "may-thu", outletId, null, VisitResult.Sold, lines.Select(l => new VisitLineInput(l.ProductId, l.Qty)).ToList(), null, null,
            EntryMode.OnSite, Now.AddMinutes(-5), Now, Now, 21.0, 105.0, 10, photoId, null, false, false);

    public static VisitInput NotSold(int outletId, int reasonId, Guid? photoId = null, string? note = null) =>
        new(Guid.NewGuid(), "may-thu", outletId, null, VisitResult.NotSold, [], reasonId, note,
            EntryMode.OnSite, Now.AddMinutes(-5), Now, Now, 21.0, 105.0, 10, photoId, null, false, false);

    public static Task<int> ReasonIdAsync(this AppFixture app, string name) => app.Db(db => db.NoSaleReasons.Where(r => r.Name == name).Select(r => r.Id).SingleAsync());

    /// <summary>Gọi VisitService.SaveAsync như thể rep đang đăng nhập.</summary>
    public static async Task<VisitSaveResult> SaveVisitAsync(this AppFixture app, AppUser rep, VisitInput input)
    {
        await using var scope = app.ScopeAs(rep.Id, AppRoles.Rep);
        var sp = scope.ServiceProvider;
        return await sp.GetRequiredService<VisitService>().SaveAsync(await sp.GetRequiredService<ScopeService>().CurrentAsync(), input);
    }

    /// <summary>Gọi một service bất kỳ như thể user đang đăng nhập.</summary>
    public static async Task<T> AsUser<TService, T>(this AppFixture app, Guid userId, Func<TService, UserScope, Task<T>> act) where TService : notnull
    {
        await using var scope = app.ScopeAs(userId);
        var sp = scope.ServiceProvider;
        return await act(sp.GetRequiredService<TService>(), await sp.GetRequiredService<ScopeService>().CurrentAsync());
    }

    public static async Task<IReadOnlyDictionary<int, int>> OnHandAsync(this AppFixture app, Guid repId)
    {
        using var scope = app.Factory.Services.CreateScope();
        return await scope.ServiceProvider.GetRequiredService<StockService>().GetOnHandAsync(repId);
    }

    public static async Task<T> Db<T>(this AppFixture app, Func<AppDbContext, Task<T>> read)
    {
        using var scope = app.Factory.Services.CreateScope();
        return await read(scope.ServiceProvider.GetRequiredService<AppDbContext>());
    }
}
