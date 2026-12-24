using FieldSalesDms.Web.Domain;
using Microsoft.EntityFrameworkCore;
using static FieldSalesDms.Tests.M6.KpiScenario;

namespace FieldSalesDms.Tests.M6;

/// <summary>
/// Dữ liệu hành trình cho test M6 Task 9–10, 13 (giờ Việt Nam). Mỗi lần dựng một phân hiệu, một chuyên viên, một xã, 3 điểm bán riêng.
/// Ngày 10/11/2026: 07:30 mở app (21,0000; 105,8000); V1 mở 08:05, lưu 08:10 tại (21,0100; 105,8000), bán 20 bao, kèm điểm vị trí của phiếu;
/// V2 nhập bù 08:30, không GPS; V3 mở 10:30, lưu 10:40 tại (21,0200; 105,8000), không bán; điểm vị trí nhận hàng 11:00 tại (21,0200; 105,8000).
/// </summary>
public sealed class TravelKit
{
    public static readonly DateOnly Day = new(2026, 11, 10);
    public int BranchId { get; private init; }
    public AppUser Rep { get; private init; } = null!;
    public int CommuneId { get; private init; }
    public int ProductId { get; private init; }
    public int[] Outlets { get; private init; } = [];
    public int V1 { get; private set; }
    public int V3 { get; private set; }
    private AppFixture _app = null!;

    public static async Task<TravelKit> CreateAsync(AppFixture app, bool day = true)
    {
        var branch = await app.NewBranchAsync();
        var rep = await app.NewRepAsync(branch);
        await Db(app, db => db.Users.Where(u => u.Id == rep.Id).ExecuteUpdateAsync(x => x.SetProperty(u => u.StartDate, new DateOnly(2025, 1, 2))));
        var (_, commune) = await app.NewAreaAsync(branch, rep.Id);
        var product = await app.NewProductAsync("Hành trình " + TestData.Unique(), price: 25_000);
        var outlets = await Db(app, async db =>
        {
            var list = Enumerable.Range(0, 3).Select(i => new Outlet
            {
                Code = "T" + TestData.Unique(), Name = $"Điểm hành trình {i + 1}", CommuneId = commune, AssignedRepId = rep.Id, IsVerified = true, LifecycleStage = LifecycleStage.Active,
                Latitude = 21.0 + 0.01 * (i + 1), Longitude = 105.8,
            }).ToList();
            db.Outlets.AddRange(list);
            await db.SaveChangesAsync();
            return list.Select(o => o.Id).ToArray();
        });
        var kit = new TravelKit { BranchId = branch, Rep = rep, CommuneId = commune, ProductId = product.Id, Outlets = outlets, _app = app };
        if (day) await kit.AddDayAsync();
        return kit;
    }

    private async Task AddDayAsync()
    {
        await PingAsync(Vn(Day, 7, 30), 21.0, 105.8, LocationSource.AppOpen);
        V1 = await VisitAsync(Outlets[0], Vn(Day, 8, 10), 20, startedMinutes: 5, lat: 21.01, lng: 105.8);
        await PingAsync(Vn(Day, 8, 10), 21.01, 105.8, LocationSource.Visit, V1);
        await VisitAsync(Outlets[1], Vn(Day, 8, 30), 10, mode: EntryMode.Backfilled);
        V3 = await VisitAsync(Outlets[2], Vn(Day, 10, 40), 0, startedMinutes: 10, lat: 21.02, lng: 105.8);
        await PingAsync(Vn(Day, 11, 0), 21.02, 105.8, LocationSource.Receipt);
    }

    public Task PingAsync(DateTime atUtc, double lat, double lng, LocationSource source, int? refId = null) => Db(_app, async db =>
    {
        db.LocationPings.Add(new LocationPing { RepId = Rep.Id, AtUtc = atUtc, BusinessDate = DateOnly.FromDateTime(atUtc.AddHours(7)), Latitude = lat, Longitude = lng, Source = source, RefId = refId });
        await db.SaveChangesAsync();
        return 0;
    });

    public Task<int> VisitAsync(int outletId, DateTime atUtc, int qty, int startedMinutes = 5, double? lat = null, double? lng = null, EntryMode mode = EntryMode.OnSite,
        VisitFlags flags = VisitFlags.None, decimal price = 25_000, Guid? photoId = null, bool cancelled = false) => Db(_app, async db =>
    {
        var reason = await db.NoSaleReasons.OrderBy(r => r.SortOrder).Select(r => r.Id).FirstAsync();
        var v = new Visit
        {
            ClientId = Guid.NewGuid(), RepId = Rep.Id, OutletId = outletId, StartedAtUtc = atUtc.AddMinutes(-startedMinutes), VisitedAtUtc = atUtc, ReceivedAtUtc = atUtc,
            BusinessDate = DateOnly.FromDateTime(atUtc.AddHours(7)), Result = qty > 0 ? VisitResult.Sold : VisitResult.NotSold, NoSaleReasonId = qty > 0 ? null : reason,
            EntryMode = mode, Flags = flags, Status = VisitStatus.Saved, Latitude = lat, Longitude = lng, PhotoId = photoId, IsCancelled = cancelled, CancelReason = cancelled ? "Nhầm" : null,
        };
        if (qty > 0) v.Lines.Add(new VisitLine { ProductId = ProductId, Quantity = qty, UnitPrice = price, Amount = price * qty });
        v.TotalAmount = v.Lines.Sum(l => l.Amount);
        db.Visits.Add(v);
        await db.SaveChangesAsync();
        return v.Id;
    });

    /// <summary>Kế hoạch tuần có ngày Nghỉ, Nhận hàng, Đi bán (xã của khu vực).</summary>
    public Task PlanAsync(DateOnly weekStart, params (DateOnly Date, PlanDayType Type)[] days) => Db(_app, async db =>
    {
        var plan = new WeeklyPlan { RepId = Rep.Id, WeekStart = weekStart, Status = PlanStatus.Submitted, SubmittedAtUtc = weekStart.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc).AddDays(-1) };
        foreach (var (d, t) in days)
        {
            var day = new PlanDay { Date = d, DayType = t };
            if (t == PlanDayType.Field) day.Communes.Add(new PlanDayCommune { CommuneId = CommuneId });
            plan.Days.Add(day);
        }
        db.WeeklyPlans.Add(plan);
        await db.SaveChangesAsync();
        return 0;
    });

    public Task CloseAsync(DateOnly d) => Db(_app, async db =>
    {
        db.DayCloses.Add(new DayClose { RepId = Rep.Id, BusinessDate = d, ClosedAtUtc = Vn(d, 18) });
        await db.SaveChangesAsync();
        return 0;
    });
}
