using FieldSalesDms.Web.Domain;
using FieldSalesDms.Web.Services;
using Microsoft.EntityFrameworkCore;
using static FieldSalesDms.Tests.M4.M4Data;

namespace FieldSalesDms.Tests.M4;

[Collection(nameof(AppCollection))]
public class SmartEntryTests(AppFixture app)
{
    private Task<T> Smart<T>(AppUser rep, Func<SmartEntryService, UserScope, Task<T>> act) => app.AsUser(rep.Id, act);

    private async Task<(AppUser Rep, Product ProdA)> RepWithStock(int qty = 100)
    {
        var rep = await app.NewRepAsync();
        var prodA = await app.NewProductAsync("Sản phẩm A");
        using (app.Clock.Freeze(Now.AddDays(-60))) await app.ReceiveAsync(rep, prodA.Id, qty);
        return (rep, prodA);
    }

    [Fact]
    public async Task BR91_today_outlets_planned_first_then_planned_commune_by_staleness_then_nearby()
    {
        var rep = await app.NewRepAsync();
        var (x, z) = (await app.NewCommuneAsync(), await app.NewCommuneAsync());
        var a = await app.NewOutletAtAsync(rep.Id, communeId: x, name: "A", lat: 21.05);
        var b = await app.NewOutletAtAsync(rep.Id, communeId: x, name: "B", lat: 21.06, lastVisitAtUtc: Now.AddDays(-20));
        var c = await app.NewOutletAtAsync(rep.Id, communeId: x, name: "C", lat: 21.07, lastVisitAtUtc: Now.AddDays(-5));
        var near = new List<int>();
        for (var k = 12; k >= 1; k--) near.Add(await app.NewOutletAtAsync(rep.Id, communeId: z, name: $"Gần {k}", lat: 21 + k * 0.0006));
        await app.PlanAsync(rep.Id, Today, [x], [a]);

        using var _ = app.Clock.Freeze(Now);
        var list = await Smart(rep, (svc, s) => svc.GetTodayOutletsAsync(s, Today, 21.0, 105.0));
        Assert.Equal(13, list.Count);
        Assert.Equal([a, b, c], list.Take(3).Select(t => t.OutletId));
        Assert.Equal([TodaySource.Planned, TodaySource.PlannedCommune, TodaySource.PlannedCommune], list.Take(3).Select(t => t.Source));
        Assert.Equal((int?)20, list[1].DaysSinceVisit);
        var nearby = list.Skip(3).ToList();
        Assert.All(nearby, t => Assert.Equal(TodaySource.Nearby, t.Source));
        Assert.Equal(nearby.Select(t => t.DistanceMeters).Order(), nearby.Select(t => t.DistanceMeters));
        Assert.Equal("Gần 1", nearby[0].Name);
        Assert.DoesNotContain(nearby, t => t.Name is "Gần 11" or "Gần 12");
    }

    [Fact]
    public async Task BR91_today_status_reflects_visits()
    {
        var (rep, prodA) = await RepWithStock();
        var x = await app.NewCommuneAsync();
        var (a, b, c) = (await app.NewOutletAtAsync(rep.Id, communeId: x, name: "A"), await app.NewOutletAtAsync(rep.Id, communeId: x, name: "B"), await app.NewOutletAtAsync(rep.Id, communeId: x, name: "C"));
        await app.PlanAsync(rep.Id, Today, [x], [a, b, c]);
        await app.InsertVisitAsync(rep.Id, a, lines: [(prodA.Id, 2)]);
        await app.InsertVisitAsync(rep.Id, b);
        await app.InsertVisitAsync(rep.Id, c, lines: [(prodA.Id, 2)], cancelled: true);

        using var _ = app.Clock.Freeze(Now);
        var list = await Smart(rep, (svc, s) => svc.GetTodayOutletsAsync(s, Today, null, null));
        Assert.Equal([TodayStatus.Sold, TodayStatus.NotSold, TodayStatus.NotVisited], list.Select(t => t.Status));
        Assert.All(list, t => Assert.Null(t.DistanceMeters));
    }

    [Fact]
    public async Task BR92_search_without_diacritics_within_scope()
    {
        var (mine, other) = (await app.NewRepAsync(), await app.NewRepAsync());
        var id = await app.NewOutletAtAsync(mine.Id, name: "Tạp hóa Hòa " + TestData.Unique());
        var name = await app.Db(db => db.Outlets.Where(o => o.Id == id).Select(o => o.Name).SingleAsync());
        await app.NewOutletAtAsync(other.Id, name: name);

        var hits = await Smart(mine, (svc, s) => svc.SearchAsync(s, TextSearch.Fold(name)));
        Assert.Equal(id, Assert.Single(hits).Id);
        Assert.Empty(await Smart(mine, (svc, s) => svc.SearchAsync(s, " ")));
    }

    [Fact]
    public async Task BR93_product_order_new_then_outlet_habit_then_rep_habit_then_rest_and_dimmed_when_out()
    {
        var rep = await app.NewRepAsync();
        var p1 = await app.NewProductAsync("P1 mới", launchDate: Today.AddDays(-30));
        var p2 = await app.NewProductAsync("P2 điểm hay mua");
        var p3 = await app.NewProductAsync("P3 chuyên viên hay bán");
        var p4 = await app.NewProductAsync("P4 còn lại");
        var outlet = await app.NewOutletAtAsync(rep.Id);
        var elsewhere = await app.NewOutletAtAsync(rep.Id);
        using (app.Clock.Freeze(Now.AddDays(-20)))
        {
            foreach (var p in new[] { p1, p2, p3, p4 }) await app.ReceiveAsync(rep, p.Id, 50);
        }
        for (var i = 0; i < 3; i++) await app.InsertVisitAsync(rep.Id, outlet, lines: [(p2.Id, 2)], visitedAtUtc: Now.AddDays(-10 + i));
        await app.InsertVisitAsync(rep.Id, elsewhere, lines: [(p3.Id, 50)], visitedAtUtc: Now.AddDays(-5));

        using var _ = app.Clock.Freeze(Now);
        var mine = new[] { p1.Id, p2.Id, p3.Id, p4.Id };
        var list = (await Smart(rep, (svc, s) => svc.GetProductChoicesAsync(s, outlet))).Where(c => mine.Contains(c.ProductId)).ToList();
        Assert.Equal(mine, list.Select(c => c.ProductId));
        Assert.Equal([1, 2, 3, 4], list.Select(c => c.Rank));
        Assert.True(list[0].IsNew);
        Assert.True(list[2].Dimmed);
        Assert.Equal((44, false), (list[1].OnHand, list[1].Dimmed));
        Assert.Equal(15_000m, list[0].Price);
    }

    [Fact]
    public async Task BR36_usual_quantities_from_last_sold_visit()
    {
        var (rep, prodA) = await RepWithStock();
        var prodB = await app.NewProductAsync("Sản phẩm B");
        var outlet = await app.NewOutletAtAsync(rep.Id);
        await app.InsertVisitAsync(rep.Id, outlet, lines: [(prodA.Id, 5)], visitedAtUtc: Now.AddDays(-9));
        await app.InsertVisitAsync(rep.Id, outlet, lines: [(prodA.Id, 20), (prodB.Id, 10)], visitedAtUtc: Now.AddDays(-7));
        await app.InsertVisitAsync(rep.Id, outlet, visitedAtUtc: Now.AddDays(-3));
        await app.InsertVisitAsync(rep.Id, outlet, lines: [(prodA.Id, 99)], visitedAtUtc: Now.AddDays(-2), cancelled: true);

        var usual = await Smart(rep, (svc, s) => svc.GetUsualQuantitiesAsync(s, outlet));
        Assert.Equal(new Dictionary<int, int> { [prodA.Id] = 20, [prodB.Id] = 10 }, usual);
    }

    [Fact]
    public async Task BR94_quantity_chips_from_setting()
    {
        var rep = await app.NewRepAsync();
        var outlet = await app.NewOutletAtAsync(rep.Id);
        var form = await Smart(rep, (svc, s) => svc.BuildFormAsync(s, outlet, null, null));
        Assert.Equal(new[] { 5, 10, 20, 50 }, form!.QuantityChips);
    }

    [Fact]
    public async Task BR95_note_chips_quick_notes_plus_last_five_own_notes()
    {
        var (rep, other) = (await app.NewRepAsync(), await app.NewRepAsync());
        var outlet = await app.NewOutletAtAsync(rep.Id);
        var u = TestData.Unique();
        string[] notes = [$"n1 {u}", $"n2 {u}", $"n3 {u}", $"n4 {u}", $"n5 {u}", $"n6 {u}", $"n6 {u}"];
        for (var i = 0; i < notes.Length; i++) await app.InsertVisitAsync(rep.Id, outlet, visitedAtUtc: Now.AddMinutes(i), note: notes[i]);
        await app.InsertVisitAsync(other.Id, await app.NewOutletAtAsync(other.Id), note: $"của người khác {u}");
        var quick = await app.Db(db => db.QuickNotes.Where(q => q.IsActive).OrderBy(q => q.SortOrder).ThenBy(q => q.Text).Select(q => q.Text).ToListAsync());

        var chips = await Smart(rep, (svc, s) => svc.GetNoteChipsAsync(s));
        Assert.Equal(quick.Concat([$"n6 {u}", $"n5 {u}", $"n4 {u}", $"n3 {u}", $"n2 {u}"]), chips);
    }

    [Fact]
    public async Task BR98_last_no_sale_reason_remembered()
    {
        var rep = await app.NewRepAsync();
        var outlet = await app.NewOutletAtAsync(rep.Id);
        var reason = await app.ReasonIdAsync("Chủ vắng");
        using var _ = app.Clock.Freeze(Now);
        Assert.Equal(SaveOutcome.Created, (await app.SaveVisitAsync(rep, NotSold(outlet, reason, await app.VisitPhotoAsync(rep.Id)))).Outcome);

        Assert.Equal(reason, await app.AsUser<UserPreferenceService, int?>(rep.Id, (p, s) => p.GetIntAsync(s.UserId, PrefKeys.LastNoSaleReasonId)));
        Assert.Equal(reason, (await Smart(rep, (svc, s) => svc.BuildFormAsync(s, outlet, null, null)))!.DefaultNoSaleReasonId);
    }

    [Fact]
    public async Task BR90_form_prefills_outlet_rep_branch_and_prices()
    {
        var (rep, prodA) = await RepWithStock();
        var outlet = await app.NewOutletAtAsync(rep.Id, phone: "0912334512");
        using var _ = app.Clock.Freeze(Now);
        var f = (await Smart(rep, (svc, s) => svc.BuildFormAsync(s, outlet, 21.0, 105.0)))!;
        Assert.Equal(("Tạp hóa Hòa", "0912334512", rep.FullName, "Phân hiệu Lạng Sơn Thử", true), (f.OutletName, f.Phone, f.RepName, f.BranchName, f.HasCoords));
        Assert.Equal(15_000m, f.Products.Single(p => p.ProductId == prodA.Id).Price);
        Assert.Equal((int?)0, f.DistanceMeters);
        Assert.Null(await Smart(await app.NewRepAsync(), (svc, s) => svc.BuildFormAsync(s, outlet, null, null)));
    }

    [Fact]
    public async Task BR193_familiar_place_not_sold_needs_no_photo()
    {
        var (rep, prodA) = await RepWithStock();
        var outlet = await app.NewOutletAtAsync(rep.Id, verified: true, frontPhoto: true);
        using var _ = app.Clock.Freeze(Now);
        var near = (await Smart(rep, (svc, s) => svc.BuildFormAsync(s, outlet, 21.0009, 105.0)))!;
        Assert.Equal((true, false, true), (near.PhotoRequiredWhenSold, near.PhotoRequiredWhenNotSold, near.IsFamiliarPlace));
        var far = (await Smart(rep, (svc, s) => svc.BuildFormAsync(s, outlet, 21.0027, 105.0)))!;
        Assert.Equal((true, true, false), (far.PhotoRequiredWhenSold, far.PhotoRequiredWhenNotSold, far.IsFamiliarPlace));

        var sold = await app.SaveVisitAsync(rep, Sold(outlet, null, (prodA.Id, 1)) with { Latitude = 21.0009 });
        Assert.Equal((SaveOutcome.Rejected, VisitService.NeedPhoto, "PhotoId"), (sold.Outcome, sold.Error, sold.Field));
        Assert.Equal(SaveOutcome.Created, (await app.SaveVisitAsync(rep, NotSold(outlet, await app.ReasonIdAsync("Còn hàng")) with { Latitude = 21.0009 })).Outcome);
        Assert.Equal(VisitService.NeedPhoto, (await app.SaveVisitAsync(rep, NotSold(outlet, await app.ReasonIdAsync("Còn hàng")) with { Latitude = 21.0027 })).Error);
        Assert.Equal(VisitService.NeedPhoto, (await app.SaveVisitAsync(rep, NotSold(outlet, await app.ReasonIdAsync("Còn hàng")) with { Latitude = null, Longitude = null })).Error);
    }

    [Fact]
    public async Task BR161_first_photo_at_outlet_without_front_becomes_front_photo()
    {
        var (rep, prodA) = await RepWithStock();
        var outlet = await app.NewOutletAtAsync(rep.Id);
        using var _ = app.Clock.Freeze(Now);
        var photo = await app.VisitPhotoAsync(rep.Id);
        await app.SaveVisitAsync(rep, Sold(outlet, photo, (prodA.Id, 1)));
        await app.SaveVisitAsync(rep, Sold(outlet, await app.VisitPhotoAsync(rep.Id), (prodA.Id, 1)));
        Assert.Equal(photo, await app.Db(db => db.Outlets.Where(o => o.Id == outlet).Select(o => o.FrontPhotoId).SingleAsync()));
    }

    [Fact]
    public async Task BR207_legacy_outlet_without_consent_asks_on_first_visit()
    {
        var rep = await app.NewRepAsync();
        var outlet = await app.NewOutletAtAsync(rep.Id, consent: false);
        Assert.True((await Smart(rep, (svc, s) => svc.BuildFormAsync(s, outlet, null, null)))!.NeedsOwnerConsent);

        using var _ = app.Clock.Freeze(Now);
        var input = NotSold(outlet, await app.ReasonIdAsync("Chủ vắng"), await app.VisitPhotoAsync(rep.Id)) with { OwnerConsent = true };
        Assert.Equal(SaveOutcome.Created, (await app.SaveVisitAsync(rep, input)).Outcome);
        var o = await app.Db(db => db.Outlets.SingleAsync(x => x.Id == outlet));
        Assert.Equal(((DateTime?)Now, (Guid?)rep.Id, "1"), (o.OwnerConsentAtUtc, o.OwnerConsentById, o.OwnerConsentVersion));
        Assert.False((await Smart(rep, (svc, s) => svc.BuildFormAsync(s, outlet, null, null)))!.NeedsOwnerConsent);
    }

    [Fact]
    public async Task BR212_uses_default_cycle_when_no_habit()
    {
        var (rep, prodA) = await RepWithStock();
        var outlet = await app.NewOutletAtAsync(rep.Id);
        var habit = await app.NewOutletAtAsync(rep.Id, orderCycleDays: 10);
        Assert.Null(await Smart(rep, (svc, s) => svc.EstimateShopStockAsync(s, outlet)));
        await app.InsertVisitAsync(rep.Id, outlet, lines: [(prodA.Id, 50)], visitedAtUtc: Vn(9, 10));
        await app.InsertVisitAsync(rep.Id, habit, lines: [(prodA.Id, 50)], visitedAtUtc: Vn(9, 10));

        using var _ = app.Clock.Freeze(Now);
        var e = (await Smart(rep, (svc, s) => svc.EstimateShopStockAsync(s, outlet)))!;
        Assert.Equal((14, (int?)25), (e.CycleDays, e.LeftApprox));
        Assert.Equal(10, (await Smart(rep, (svc, s) => svc.EstimateShopStockAsync(s, habit)))!.CycleDays);
        Assert.Equal((int?)25, (await Smart(rep, (svc, s) => svc.BuildFormAsync(s, outlet, null, null)))!.Estimate!.LeftApprox);
    }
}
