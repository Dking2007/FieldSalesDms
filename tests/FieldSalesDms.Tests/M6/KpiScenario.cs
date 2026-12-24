using FieldSalesDms.Web.Data;
using FieldSalesDms.Web.Domain;
using FieldSalesDms.Web.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace FieldSalesDms.Tests.M6;

/// <summary>
/// Dữ liệu tính tay cho test KPI (M6 Task 3–5). Bản kế hoạch dùng tháng 11/2026; ở đây dùng **tháng 11/2037**, lịch trùng hệt 11/2026
/// (Chủ nhật 1, 8, 15, 22, 29; 25 ngày làm việc), để sản phẩm MỚI và phiếu của các test khác trong CSDL dùng chung không lọt vào K03.
/// Năm trước là 11/2036. Chuyên viên R vào làm 02/01/2036 (tương đương 02/01/2025), phân hiệu riêng, khu vực riêng một xã,
/// 10 điểm bán giao cho R (Hoạt động) và 1 điểm Đóng cửa. Kế hoạch có ngày Nghỉ 28/11 → 24 ngày làm việc.
/// Năm trước: 28 phiếu bán × 10 bao × 20.000 đ (phiếu đầu ngày 01/11/2036) = 280 bao, 5.600.000 đ.
/// Tháng này (khi full): 48 phiếu, 30 bán × 10 bao × 25.000 đ; xem <see cref="AddMonthAsync"/>.
/// </summary>
public sealed class KpiScenario
{
    public const int Year = 2037, Month = 11;
    public static readonly DateOnly MonthStart = new(Year, Month, 1), MonthEnd = new(Year, Month, 30), OffDay = new(Year, Month, 28);
    public static readonly DateOnly[] RestockDays = [new(Year, Month, 7), new(Year, Month, 14), new(Year, Month, 21), new(Year, Month, 27)];
    /// <summary>Hai ngày Đi bán mà kế hoạch ghi xã khác, nên không tính là đi đúng kế hoạch.</summary>
    public static readonly DateOnly[] OffPlanFieldDays = [new(Year, Month, 3), new(Year, Month, 4)];

    private readonly AppFixture _app;
    public int BranchId { get; private init; }
    public AppUser Rep { get; private init; } = null!;
    public int CommuneId { get; private init; }
    public int OtherCommuneId { get; private init; }
    public int ProductId { get; private init; }
    public IReadOnlyList<int> Outlets { get; private init; } = [];
    public int ClosedOutlet { get; private init; }

    private KpiScenario(AppFixture app) => _app = app;

    /// <summary>baseline: thêm 28 phiếu năm trước; full: thêm dữ liệu tháng 11/2037 và kế hoạch, chốt ngày.</summary>
    public static async Task<KpiScenario> CreateAsync(AppFixture app, bool baseline = true, bool full = true, DateOnly? repStart = null)
    {
        var branch = await app.NewBranchAsync();
        var rep = await app.NewRepAsync(branch);
        var start = repStart ?? new DateOnly(2036, 1, 2);
        await Db(app, db => db.Users.Where(u => u.Id == rep.Id).ExecuteUpdateAsync(x => x.SetProperty(u => u.StartDate, start)));
        var (_, commune) = await app.NewAreaAsync(branch, rep.Id);
        var other = await app.NewCommuneAsync();
        var product = await app.NewProductAsync("Sản phẩm KPI " + TestData.Unique(), price: 25_000);

        var ids = new List<int>();
        int closed = 0;
        await Db(app, async db =>
        {
            var list = Enumerable.Range(0, 11).Select(i => new Outlet
            {
                Code = "K" + TestData.Unique(), Name = $"Điểm KPI {i}", CommuneId = commune, AssignedRepId = rep.Id, IsVerified = true,
                LifecycleStage = i == 10 ? LifecycleStage.Closed : LifecycleStage.Active,
            }).ToList();
            db.Outlets.AddRange(list);
            await db.SaveChangesAsync();
            ids.AddRange(list.Take(10).Select(o => o.Id));
            closed = list[10].Id;
            return 0;
        });

        var s = new KpiScenario(app) { BranchId = branch, Rep = rep, CommuneId = commune, OtherCommuneId = other, ProductId = product.Id, Outlets = ids, ClosedOutlet = closed };
        if (baseline) await s.AddLastYearAsync();
        if (full) await s.AddMonthAsync();
        return s;
    }

    /// <summary>28 phiếu bán × 10 bao × 20.000 đ trong 11/2036, phiếu đầu ngày 01/11/2036.</summary>
    public Task AddLastYearAsync() => AddVisitsAsync(Enumerable.Range(0, 28).Select(i => new V(Outlets[i % 10], new DateOnly(2036, 11, 1 + i), 10, 20_000)));

    public record V(int OutletId, DateOnly Date, int Qty, decimal Price, VisitFlags Flags = VisitFlags.None, EntryMode Mode = EntryMode.OnSite,
        bool Cancelled = false, Guid? RepId = null, DateTime? AtUtc = null);

    /// <summary>
    /// Tháng 11/2037: 24 ngày làm việc (trừ Nghỉ 28/11), mỗi ngày 2 phiếu lúc 10:00 giờ Việt Nam → 48 phiếu.
    /// Phiếu 0–29 bán 10 bao × 25.000 đ ở điểm 0, 1, 4–8; phiếu 30–47 không bán ở điểm 2, 3, 0, 1, 4–8. Điểm 9 không ghé (độ phủ 9/10).
    /// Phiếu 30–33 xa điểm bán, 34–35 không có GPS, 36–37 nhập bù, còn lại 40 phiếu tại chỗ sạch.
    /// Điểm 0–3 do R tạo trong tháng (2 điểm có đơn). Kế hoạch 5 tuần (2, 9, 16, 23, 30/11), tuần 9/11 trình muộn;
    /// 20 ngày Đi bán, 4 ngày Nhận hàng (7, 14, 21, 27), 2 ngày Đi bán ghi xã khác (3, 4/11). Chốt ngày 22 ngày đầu: 20 đúng hạn, 2 ngày cuối chốt 00:30 hôm sau.
    /// </summary>
    public async Task AddMonthAsync()
    {
        var days = WorkCalendar.Days(MonthStart, MonthEnd).Where(d => d != OffDay).ToList();
        int[] soldAt = [0, 1, 4, 5, 6, 7, 8], unsoldAt = [2, 3, 0, 1, 4, 5, 6, 7, 8];
        var visits = Enumerable.Range(0, 48).Select(i =>
        {
            var sold = i < 30;
            var outlet = Outlets[sold ? soldAt[i % 7] : unsoldAt[(i - 30) % 9]];
            var flags = i is >= 30 and <= 33 ? VisitFlags.FarFromOutlet : i is 34 or 35 ? VisitFlags.NoGps : VisitFlags.None;
            var mode = i is 36 or 37 ? EntryMode.Backfilled : EntryMode.OnSite;
            return new V(outlet, days[i / 2], sold ? 10 : 0, 25_000, flags, mode);
        });
        await AddVisitsAsync(visits);

        await Db(_app, db => db.Outlets.Where(o => Outlets.Take(4).Contains(o.Id))
            .ExecuteUpdateAsync(x => x.SetProperty(o => o.CreatedById, Rep.Id).SetProperty(o => o.CreatedAtUtc, new DateTime(Year, Month, 5, 3, 0, 0, DateTimeKind.Utc))));

        await Db(_app, async db =>
        {
            foreach (var week in new[] { 2, 9, 16, 23, 30 }.Select(d => new DateOnly(Year, Month, d)))
            {
                var plan = new WeeklyPlan { RepId = Rep.Id, WeekStart = week, Status = PlanStatus.Submitted, IsLate = week.Day == 9, SubmittedAtUtc = week.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc).AddDays(-1) };
                foreach (var d in Enumerable.Range(0, 6).Select(week.AddDays).Where(d => d <= MonthEnd))
                {
                    var type = d == OffDay ? PlanDayType.Off : RestockDays.Contains(d) ? PlanDayType.Restock : PlanDayType.Field;
                    var day = new PlanDay { Date = d, DayType = type };
                    if (type == PlanDayType.Field) day.Communes.Add(new PlanDayCommune { CommuneId = OffPlanFieldDays.Contains(d) ? OtherCommuneId : CommuneId });
                    plan.Days.Add(day);
                }
                db.WeeklyPlans.Add(plan);
            }
            for (var i = 0; i < 22; i++)
            {
                var d = days[i];
                var at = i < 20 ? Vn(d, 18) : Vn(d.AddDays(1), 0, 30);
                db.DayCloses.Add(new DayClose { RepId = Rep.Id, BusinessDate = d, ClosedAtUtc = at, IsLate = i >= 20 });
            }
            await db.SaveChangesAsync();
            return 0;
        });
    }

    public Task AddVisitsAsync(IEnumerable<V> visits) => Db(_app, async db =>
    {
        var reason = await db.NoSaleReasons.OrderBy(r => r.SortOrder).Select(r => r.Id).FirstAsync();
        foreach (var x in visits)
        {
            var at = x.AtUtc ?? Vn(x.Date, 10);
            var v = new Visit
            {
                ClientId = Guid.NewGuid(), RepId = x.RepId ?? Rep.Id, OutletId = x.OutletId, StartedAtUtc = at.AddMinutes(-5), VisitedAtUtc = at, ReceivedAtUtc = at,
                BusinessDate = x.Date, Result = x.Qty > 0 ? VisitResult.Sold : VisitResult.NotSold, NoSaleReasonId = x.Qty > 0 ? null : reason,
                EntryMode = x.Mode, Flags = x.Flags, Status = VisitStatus.Saved, IsCancelled = x.Cancelled, CancelReason = x.Cancelled ? "Lập nhầm" : null,
                Latitude = x.Mode == EntryMode.OnSite && !x.Flags.HasFlag(VisitFlags.NoGps) ? 21.0 : null, Longitude = x.Mode == EntryMode.OnSite && !x.Flags.HasFlag(VisitFlags.NoGps) ? 105.0 : null,
            };
            if (x.Qty > 0) v.Lines.Add(new VisitLine { ProductId = ProductId, Quantity = x.Qty, UnitPrice = x.Price, Amount = x.Price * x.Qty });
            v.TotalAmount = v.Lines.Sum(l => l.Amount);
            db.Visits.Add(v);
        }
        await db.SaveChangesAsync();
        return 0;
    });

    /// <summary>Giờ Việt Nam đổi ra UTC.</summary>
    public static DateTime Vn(DateOnly d, int hour, int minute = 0) => d.ToDateTime(new TimeOnly(hour, minute), DateTimeKind.Utc).AddHours(-7);

    public static async Task<T> Db<T>(AppFixture app, Func<AppDbContext, Task<T>> act)
    {
        using var scope = app.Factory.Services.CreateScope();
        return await act(scope.ServiceProvider.GetRequiredService<AppDbContext>());
    }

    public async Task<T> Use<TService, T>(Func<TService, Task<T>> act) where TService : notnull
    {
        using var scope = _app.Factory.Services.CreateScope();
        return await act(scope.ServiceProvider.GetRequiredService<TService>());
    }
}
