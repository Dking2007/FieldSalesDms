using FieldSalesDms.Tests.M4;
using FieldSalesDms.Web.Domain;
using FieldSalesDms.Web.Services;
using FieldSalesDms.Web.Services.Insights;
using Microsoft.EntityFrameworkCore;

namespace FieldSalesDms.Tests.Insights;

/// <summary>Cơ hội theo xã, áp lực cạnh tranh, sản phẩm mới, mua kèm (M7b Task 7, market-intelligence §2.5–2.7, BR-196). Năm 2037.</summary>
[Collection(nameof(AppCollection))]
public class OpportunityTests(AppFixture app)
{
    private static readonly DateOnly AsOf = new(2037, 6, 30);

    private Task<int> ProvinceAsync() => app.Db(async db =>
    {
        var u = Guid.NewGuid().ToString("N")[..8];
        var p = new Province { Code = "P" + u, Name = "Tỉnh thử " + u };
        p.Communes.Add(new Commune { Code = "C" + u, Name = "Xã thử " + u, SearchText = "xa thu " + u });
        db.Provinces.Add(p);
        await db.SaveChangesAsync();
        return p.Communes[0].Id;
    });

    private Task StageAsync(int outletId, LifecycleStage stage) =>
        app.Db(db => db.Outlets.Where(o => o.Id == outletId).ExecuteUpdateAsync(u => u.SetProperty(o => o.LifecycleStage, stage)));

    [Fact]
    public async Task MI_gap_ranks_commune_with_most_untapped_potential_first()
    {
        var rep = await app.NewRepAsync();
        var p = (await app.NewProductAsync()).Id;
        var (a, b) = (await app.NewCommuneAsync("Nhiều điểm chưa mua"), await app.NewCommuneAsync("Đã phủ"));
        // Xã a: 1 điểm mua 30 bao/tháng, 4 điểm tiềm năng; xã b: 2 điểm mua 30 bao/tháng, 1 điểm đã mất
        async Task Buyer(int commune)
        {
            var o = await app.OutletAsync(rep.Id, communeId: commune);
            await StageAsync(o, LifecycleStage.Active);
            for (var m = 4; m <= 6; m++) await app.SellAsync(rep.Id, o, new DateOnly(2037, m, 10), (p, 30));
        }
        await Buyer(a);
        await Buyer(b);
        await Buyer(b);
        for (var i = 0; i < 4; i++) await StageAsync(await app.OutletAsync(rep.Id, communeId: a), LifecycleStage.Prospect);
        await StageAsync(await app.OutletAsync(rep.Id, communeId: b), LifecycleStage.Lost);

        var gaps = (await app.Svc<OpportunityService, IReadOnlyList<CommuneGap>>(s => s.GetCommuneGapsAsync(UserScope.System, 10_000, AsOf)))
            .Where(g => g.CommuneId == a || g.CommuneId == b).ToList();

        Assert.Equal([a, b], gaps.Select(g => g.CommuneId));
        var first = gaps[0];
        Assert.Equal((1, 4, 30, 150, 120, OpportunityService.OpenOutlets), (first.ActiveOutlets, first.ProspectOrLost, first.MonthlyQty, first.Potential, first.Gap, first.SuggestedAction));
        Assert.Equal((30, OpportunityService.VisitMore), (gaps[1].Gap, gaps[1].SuggestedAction));
    }

    [Fact]
    public async Task MI_competition_pressure_uses_configured_reason_names()
    {
        var rep = await app.NewRepAsync();
        var commune = await ProvinceAsync();
        var o = await app.OutletAsync(rep.Id, communeId: commune);
        var reasons = await app.Db(db => db.NoSaleReasons.ToDictionaryAsync(r => r.Name, r => r.Id));
        var ids = new List<int>();
        for (var i = 0; i < 30; i++) ids.Add(await app.InsertVisitAsync(rep.Id, o, visitedAtUtc: AsOf.AddDays(-i).ToDateTime(new TimeOnly(3, 0), DateTimeKind.Utc)));
        var now = DateTime.UtcNow; // giờ nhận theo giờ thật, để bảng tin trực tiếp của test khác không thấy phiếu năm 2037
        await app.Db(db => db.Visits.Where(v => ids.Contains(v.Id)).ExecuteUpdateAsync(u => u.SetProperty(v => v.ReceivedAtUtc, now)));
        await app.Db(async db =>
        {
            for (var i = 0; i < 30; i++)
            {
                var (id, reason) = (ids[i], i < 4 ? reasons["Dùng hàng đối thủ"] : i < 6 ? reasons["Chê giá"] : reasons["Còn hàng"]);
                await db.Visits.Where(v => v.Id == id).ExecuteUpdateAsync(u => u.SetProperty(v => v.NoSaleReasonId, reason));
            }
            return 0;
        });
        var province = await app.Db(db => db.Communes.Where(c => c.Id == commune).Select(c => c.ProvinceId).SingleAsync());

        var row = (await app.Svc<OpportunityService, IReadOnlyList<CompetitionPressure>>(s => s.GetCompetitionPressureAsync(UserScope.System, AsOf)))
            .Single(r => r.ProvinceId == province);
        Assert.Equal((30, 6, 20m), (row.Visits, row.CompetitionVisits, row.Percent));
    }

    private static List<(List<DateOnly>, int)> Tried(DateOnly launch, int tried, int repeated) =>
        Enumerable.Range(0, tried).Select(i => (i < repeated ? [launch.AddDays(i % 30), launch.AddDays(40)] : new List<DateOnly> { launch.AddDays(i % 30) }, 10)).ToList();

    [Fact]
    public void MI_adoption_flags_low_repurchase_after_45_days()
    {
        var launch = new DateOnly(2037, 1, 1);
        var v = AdoptionService.Evaluate(1, "Mới", launch, launch.AddDays(50), 400, Tried(launch, 100, 25), 20);
        Assert.Equal((100, 25, 0.25, AdoptionService.TriedThenLeft), (v.Tried, v.Repeated, v.RepurchaseRate, v.Verdict));
        Assert.NotNull(v.Coverage90);

        var good = AdoptionService.Evaluate(1, "Mới", launch, launch.AddDays(50), 400, Tried(launch, 40, 30), 20);
        Assert.Equal(AdoptionService.GoodNeedsReach, good.Verdict);
    }

    [Fact]
    public void BR196_groups_under_min_outlets_marked_insufficient()
    {
        var launch = new DateOnly(2037, 1, 1);
        var v = AdoptionService.Evaluate(1, "Mới", launch, launch.AddDays(60), 400, Tried(launch, 19, 1), 20);
        Assert.True(v.Insufficient);
        Assert.Null(v.Verdict);
        Assert.Null(v.Coverage90);
    }

    [Fact]
    public void MI_affinity_lift_threshold_and_min_support()
    {
        // Dựng sao cho lift = 1,5: P(A) = P(B) = 1/2, P(A∩B) = 3/8
        static List<IReadOnlySet<int>> Baskets(int both)
        {
            // both = 3k điểm có cả hai; k điểm chỉ A; k điểm chỉ B; 3k điểm không có cả hai (có sản phẩm 9): n = 8k
            var k = both / 3;
            var list = new List<IReadOnlySet<int>>();
            for (var i = 0; i < 3 * k; i++) list.Add(new HashSet<int> { 1, 2 });
            for (var i = 0; i < k; i++) list.Add(new HashSet<int> { 1 });
            for (var i = 0; i < k; i++) list.Add(new HashSet<int> { 2 });
            for (var i = 0; i < 3 * k; i++) list.Add(new HashSet<int> { 9 });
            return list;
        }
        Assert.DoesNotContain(AffinityService.Pairs(Baskets(18), 20), p => p.ProductA == 1 && p.ProductB == 2);
        var pair = Assert.Single(AffinityService.Pairs(Baskets(24), 20), p => p.ProductA == 1 && p.ProductB == 2);
        Assert.Equal((24, 1.5), (pair.Both, pair.Lift));
    }
}
