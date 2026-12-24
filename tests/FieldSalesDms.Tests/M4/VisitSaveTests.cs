using System.Net;
using FieldSalesDms.Web.Domain;
using FieldSalesDms.Web.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using static FieldSalesDms.Tests.M4.M4Data;
using VisitInput = FieldSalesDms.Web.Services.VisitInput;

namespace FieldSalesDms.Tests.M4;

[Collection(nameof(AppCollection))]
public class VisitSaveTests(AppFixture app)
{
    /// <summary>Chuyên viên mới, điểm bán tại (21.0, 105.0), Sản phẩm A 15 000 đ đã nhận 30 bao.</summary>
    private async Task<(AppUser Rep, int Outlet, Product ProdA)> Setup(int receive = 30)
    {
        var rep = await app.NewRepAsync();
        var prodA = await app.NewProductAsync("Sản phẩm A");
        var outlet = await app.NewOutletAtAsync(rep.Id);
        if (receive > 0)
            using (app.Clock.Freeze(Now.AddHours(-2))) await app.ReceiveAsync(rep, prodA.Id, receive);
        return (rep, outlet, prodA);
    }

    private Task<int> VisitCount(Guid repId) => app.Db(db => db.Visits.CountAsync(v => v.RepId == repId));

    [Fact]
    public async Task BR25_cannot_sell_more_than_on_hand()
    {
        var (rep, outlet, prodA) = await Setup();
        using var _ = app.Clock.Freeze(Now);
        var r = await app.SaveVisitAsync(rep, Sold(outlet, await app.VisitPhotoAsync(rep.Id), (prodA.Id, 31)));
        Assert.Equal(SaveOutcome.Rejected, r.Outcome);
        Assert.Equal("Chỉ còn 30 bao Sản phẩm A.", r.Error);
        Assert.Equal("Lines", r.Field);
        Assert.Equal(0, await VisitCount(rep.Id));

        var ok = await app.SaveVisitAsync(rep, Sold(outlet, await app.VisitPhotoAsync(rep.Id), (prodA.Id, 30)));
        Assert.Equal(SaveOutcome.Created, ok.Outcome);
        Assert.False((await app.OnHandAsync(rep.Id)).ContainsKey(prodA.Id));
    }

    [Fact]
    public async Task BR25_out_of_stock_message_when_zero()
    {
        var (rep, outlet, prodA) = await Setup(receive: 0);
        using var _ = app.Clock.Freeze(Now);
        var r = await app.SaveVisitAsync(rep, Sold(outlet, await app.VisitPhotoAsync(rep.Id), (prodA.Id, 1)));
        Assert.Equal("Hết Sản phẩm A trên tay.", r.Error);
    }

    [Fact]
    public async Task BR30_sold_requires_lines_not_sold_requires_reason()
    {
        var (rep, outlet, _) = await Setup();
        using var _ = app.Clock.Freeze(Now);
        Assert.Equal(VisitService.NoLines, (await app.SaveVisitAsync(rep, Sold(outlet, await app.VisitPhotoAsync(rep.Id)))).Error);
        Assert.Equal(VisitService.NoReason, (await app.SaveVisitAsync(rep, NotSold(outlet, 0, await app.VisitPhotoAsync(rep.Id)))).Error);
        var other = await app.ReasonIdAsync("Khác");
        var r = await app.SaveVisitAsync(rep, NotSold(outlet, other, await app.VisitPhotoAsync(rep.Id)));
        Assert.Equal((VisitService.NeedNote, "Note"), (r.Error, r.Field));
        Assert.Equal(SaveOutcome.Created, (await app.SaveVisitAsync(rep, NotSold(outlet, other, await app.VisitPhotoAsync(rep.Id), note: "Chủ đi viện"))).Outcome);
        Assert.Equal(SaveOutcome.Created, (await app.SaveVisitAsync(rep, NotSold(outlet, await app.ReasonIdAsync("Chủ vắng"), await app.VisitPhotoAsync(rep.Id)))).Outcome);
    }

    [Fact]
    public async Task BR35_unit_price_snapshot_at_save()
    {
        var (rep, outlet, prodA) = await Setup();
        using var _ = app.Clock.Freeze(Now);
        var r = await app.SaveVisitAsync(rep, Sold(outlet, await app.VisitPhotoAsync(rep.Id), (prodA.Id, 10)));
        await app.Db(db => db.Products.Where(p => p.Id == prodA.Id).ExecuteUpdateAsync(x => x.SetProperty(p => p.Price, 16_000m)));

        var v = await app.Db(db => db.Visits.Include(x => x.Lines).SingleAsync(x => x.Id == r.VisitId));
        var line = Assert.Single(v.Lines);
        Assert.Equal((15_000m, 150_000m, 150_000m), (line.UnitPrice, line.Amount, v.TotalAmount));
    }

    [Fact]
    public async Task BR199_resend_same_client_id_returns_same_visit_and_deducts_stock_once()
    {
        var (rep, outlet, prodA) = await Setup();
        using var _ = app.Clock.Freeze(Now);
        var input = Sold(outlet, await app.VisitPhotoAsync(rep.Id), (prodA.Id, 10));
        var first = await app.SaveVisitAsync(rep, input);
        var second = await app.SaveVisitAsync(rep, input with { SentAt = Now.AddMinutes(3) });

        Assert.Equal(SaveOutcome.Created, first.Outcome);
        Assert.Equal(SaveOutcome.Duplicate, second.Outcome);
        Assert.Equal(first.VisitId, second.VisitId);
        Assert.Equal(1, await VisitCount(rep.Id));
        Assert.Equal(20, (await app.OnHandAsync(rep.Id))[prodA.Id]);
    }

    [Fact]
    public async Task BR200_parallel_saves_same_rep_never_oversell()
    {
        var (rep, outlet, prodA) = await Setup();
        using var _ = app.Clock.Freeze(Now);
        var (p1, p2) = (await app.VisitPhotoAsync(rep.Id), await app.VisitPhotoAsync(rep.Id));
        var results = await Task.WhenAll(app.SaveVisitAsync(rep, Sold(outlet, p1, (prodA.Id, 20))), app.SaveVisitAsync(rep, Sold(outlet, p2, (prodA.Id, 20))));

        Assert.Single(results, r => r.Outcome == SaveOutcome.Created);
        Assert.Single(results, r => r.Outcome == SaveOutcome.Rejected && r.Error == "Chỉ còn 10 bao Sản phẩm A.");
        Assert.Equal(10, (await app.OnHandAsync(rep.Id))[prodA.Id]);
    }

    [Fact]
    public async Task BR50_rep_cannot_save_visit_at_other_reps_outlet()
    {
        var (a, outletA, prodA) = await Setup();
        var b = await app.NewRepAsync();
        using var _ = app.Clock.Freeze(Now);
        var r = await app.SaveVisitAsync(b, NotSold(outletA, await app.ReasonIdAsync("Chủ vắng"), await app.VisitPhotoAsync(b.Id)));
        Assert.Equal((SaveOutcome.Rejected, VisitService.NoOutlet), (r.Outcome, r.Error));
    }

    [Fact]
    public async Task BR199_visit_photo_must_belong_to_same_rep()
    {
        var (rep, outlet, prodA) = await Setup();
        var other = await app.NewRepAsync();
        using var _ = app.Clock.Freeze(Now);
        Assert.Equal(VisitService.BadPhoto, (await app.SaveVisitAsync(rep, Sold(outlet, await app.VisitPhotoAsync(other.Id), (prodA.Id, 1)))).Error);

        var photo = await app.VisitPhotoAsync(rep.Id);
        Assert.Equal(SaveOutcome.Created, (await app.SaveVisitAsync(rep, Sold(outlet, photo, (prodA.Id, 1)))).Outcome);
        Assert.Equal(VisitService.BadPhoto, (await app.SaveVisitAsync(rep, Sold(outlet, photo, (prodA.Id, 1)))).Error); // đã gắn phiếu khác
        Assert.Equal(VisitService.BadPhoto, (await app.SaveVisitAsync(rep, Sold(outlet, await app.NewPhotoAsync(rep.Id), (prodA.Id, 1)))).Error); // ảnh phiếu nhận
    }

    [Fact]
    public async Task BR209_rep_pending_handover_cannot_save()
    {
        var rep = await app.NewRepAsync(status: AccountStatus.PendingHandover);
        var outlet = await app.NewOutletAtAsync(rep.Id);
        using var _ = app.Clock.Freeze(Now);
        var r = await app.SaveVisitAsync(rep, NotSold(outlet, await app.ReasonIdAsync("Chủ vắng"), await app.VisitPhotoAsync(rep.Id)));
        Assert.Equal((SaveOutcome.Rejected, VisitService.PendingHandover), (r.Outcome, r.Error));
    }

    [Fact]
    public async Task BR122_started_at_stored_and_clamped()
    {
        var (rep, outlet, prodA) = await Setup();
        using var _ = app.Clock.Freeze(Now);
        var a = await app.SaveVisitAsync(rep, Sold(outlet, await app.VisitPhotoAsync(rep.Id), (prodA.Id, 1)) with { StartedAt = Now.AddMinutes(-5) });
        var b = await app.SaveVisitAsync(rep, Sold(outlet, await app.VisitPhotoAsync(rep.Id), (prodA.Id, 1)) with { StartedAt = Now.AddMinutes(5) });
        var va = await app.Db(db => db.Visits.SingleAsync(v => v.Id == a.VisitId));
        var vb = await app.Db(db => db.Visits.SingleAsync(v => v.Id == b.VisitId));
        Assert.Equal((Now.AddMinutes(-5), Now), (va.StartedAtUtc, va.VisitedAtUtc));
        Assert.Equal(Now, vb.StartedAtUtc);
        Assert.Equal(Now, va.ReceivedAtUtc);
    }

    [Fact]
    public async Task BR86_new_product_feedback_saved_with_visit()
    {
        var (rep, outlet, _) = await Setup();
        var p1 = await app.NewProductAsync("Sản phẩm Mới", launchDate: Today.AddDays(-10));
        using var _ = app.Clock.Freeze(Now);
        var input = NotSold(outlet, await app.ReasonIdAsync("Chê giá"), await app.VisitPhotoAsync(rep.Id)) with { Feedback = [new(p1.Id, ProductFeedback.TooExpensive)] };
        var r = await app.SaveVisitAsync(rep, input);
        var fb = Assert.Single(await app.Db(db => db.VisitFeedback.Where(f => f.VisitId == r.VisitId).ToListAsync()));
        Assert.Equal((p1.Id, ProductFeedback.TooExpensive), (fb.ProductId, fb.Feedback));

        Assert.Equal(SaveOutcome.Created, (await app.SaveVisitAsync(rep, NotSold(outlet, await app.ReasonIdAsync("Chủ vắng"), await app.VisitPhotoAsync(rep.Id)))).Outcome);
    }

    [Fact]
    public async Task BR56_new_visit_on_closed_day_online_is_rejected()
    {
        var (rep, outlet, prodA) = await Setup();
        await app.CloseDayAsync(rep.Id, Today);
        using var _ = app.Clock.Freeze(Now);
        var r = await app.SaveVisitAsync(rep, Sold(outlet, await app.VisitPhotoAsync(rep.Id), (prodA.Id, 5)));
        Assert.Equal((SaveOutcome.Rejected, "Ngày 16/12 đã chốt, không lập thêm phiếu được."), (r.Outcome, r.Error));
        Assert.Equal(0, await VisitCount(rep.Id));
    }

    [Fact]
    public async Task BR34_backfill_only_today_and_backfill_max_days_before()
    {
        var (rep, outlet, prodA) = await Setup();
        using var _ = app.Clock.Freeze(Now);
        VisitInput Backfill(DateTime at) => Sold(outlet, null, (prodA.Id, 1)) with { EntryMode = EntryMode.Backfilled, VisitedAt = at, StartedAt = at, Latitude = null, Longitude = null };

        Assert.Equal(VisitService.BackfillWindowError(2), (await app.SaveVisitAsync(rep, Backfill(Vn(13, 15)))).Error);
        Assert.Equal(VisitService.FutureVisit, (await app.SaveVisitAsync(rep, Backfill(Now.AddHours(1)))).Error);
        var ok = await app.SaveVisitAsync(rep, Backfill(Vn(14, 15)));
        Assert.Equal(SaveOutcome.Created, ok.Outcome);
        var v = await app.Db(db => db.Visits.SingleAsync(x => x.Id == ok.VisitId));
        Assert.Equal((new DateOnly(2026, 12, 14), EntryMode.Backfilled, (double?)null), (v.BusinessDate, v.EntryMode, v.Latitude));
    }

    [Fact]
    public async Task Visit_save_updates_outlet_last_visit_without_audit_noise()
    {
        var (rep, outlet, prodA) = await Setup();
        using var _ = app.Clock.Freeze(Now);
        await app.SaveVisitAsync(rep, Sold(outlet, await app.VisitPhotoAsync(rep.Id), (prodA.Id, 1)));
        Assert.Equal(Now, await app.Db(db => db.Outlets.Where(o => o.Id == outlet).Select(o => o.LastVisitAtUtc).SingleAsync()));
    }

    [Fact]
    public async Task Field_api_saves_visit_as_json_and_requires_antiforgery_token()
    {
        var (rep, outlet, prodA) = await Setup();
        using var _ = app.Clock.Freeze(Now);
        var api = await FieldApiClient.LoginAsync(app, rep.UserName!);
        var input = Sold(outlet, await app.VisitPhotoAsync(rep.Id), (prodA.Id, 2));

        Assert.Equal(HttpStatusCode.BadRequest, (await api.PostJsonAsync("/field/api/visits", input, withToken: false)).StatusCode);
        var ok = await api.PostJsonAsync("/field/api/visits", input);
        Assert.Equal(HttpStatusCode.OK, ok.StatusCode);
        var json = await FieldApiClient.ReadAsync(ok);
        Assert.Equal("Created", json.GetProperty("outcome").GetString());
        Assert.True(json.GetProperty("visitId").GetInt32() > 0);

        var bad = await api.PostJsonAsync("/field/api/visits", Sold(outlet, await app.VisitPhotoAsync(rep.Id), (prodA.Id, 99)));
        Assert.Equal(HttpStatusCode.UnprocessableEntity, bad.StatusCode);
        Assert.Equal("Chỉ còn 28 bao Sản phẩm A.", (await FieldApiClient.ReadAsync(bad)).GetProperty("error").GetString());
    }

    [Fact]
    public async Task BR55_field_api_forbidden_for_office_roles()
    {
        var c = await app.ClientAsync("0912000003");
        var r = await c.PostAsync("/field/api/visits", new StringContent("{}", System.Text.Encoding.UTF8, "application/json"));
        Assert.Equal(HttpStatusCode.Forbidden, r.StatusCode);
        var anon = await app.Client().PostAsync("/field/api/visits", new StringContent("{}", System.Text.Encoding.UTF8, "application/json"));
        Assert.Equal(HttpStatusCode.Unauthorized, anon.StatusCode);
    }
}

[Collection(nameof(AppCollection))]
public class VisitFlagIntegrationTests(AppFixture app)
{
    private async Task<(AppUser Rep, Product ProdA)> Rep()
    {
        var rep = await app.NewRepAsync();
        var prodA = await app.NewProductAsync("Sản phẩm A");
        using (app.Clock.Freeze(M4Data.Now.AddHours(-2))) await app.ReceiveAsync(rep, prodA.Id, 100);
        return (rep, prodA);
    }

    [Fact]
    public async Task BR38_confirm_coords_sets_outlet_location_with_audit()
    {
        var (rep, prodA) = await Rep();
        var outlet = await app.NewOutletAtAsync(rep.Id, lat: null, lng: null);
        using var _ = app.Clock.Freeze(M4Data.Now);
        var r = await app.SaveVisitAsync(rep, M4Data.Sold(outlet, await app.VisitPhotoAsync(rep.Id), (prodA.Id, 1)) with { Latitude = 21.01, Longitude = 105.02 });
        Assert.True(r.SuggestOutletCoords);
        Assert.False(r.Flags.HasFlag(VisitFlags.FarFromOutlet));

        Assert.Null(await app.AsUser<VisitService, string?>(rep.Id, (v, s) => v.ConfirmOutletCoordsAsync(s, r.VisitId!.Value)));
        var o = await app.Db(db => db.Outlets.SingleAsync(x => x.Id == outlet));
        Assert.Equal((21.01, 105.02), (o.Latitude, o.Longitude));
        Assert.True(await app.Db(db => db.AuditLogs.AnyAsync(l => l.Entity == "Outlet" && l.Key == o.Code && l.Action == AuditAction.Update)));
        Assert.Equal("Điểm bán đã có vị trí.", await app.AsUser<VisitService, string?>(rep.Id, (v, s) => v.ConfirmOutletCoordsAsync(s, r.VisitId!.Value)));

        var other = await app.NewRepAsync();
        Assert.Equal("Không tìm thấy phiếu này.", await app.AsUser<VisitService, string?>(other.Id, (v, s) => v.ConfirmOutletCoordsAsync(s, r.VisitId!.Value)));
    }

    [Fact]
    public async Task BR16_visit_outside_planned_communes_flagged_off_plan()
    {
        var (rep, prodA) = await Rep();
        var (x, y) = (await app.NewCommuneAsync(), await app.NewCommuneAsync());
        var inX = await app.NewOutletAtAsync(rep.Id, communeId: x);
        var inY = await app.NewOutletAtAsync(rep.Id, communeId: y);
        await app.PlanAsync(rep.Id, M4Data.Today, [x], []);
        using var _ = app.Clock.Freeze(M4Data.Now);
        Assert.True((await app.SaveVisitAsync(rep, M4Data.Sold(inY, await app.VisitPhotoAsync(rep.Id), (prodA.Id, 1)))).Flags.HasFlag(VisitFlags.OffPlan));
        Assert.False((await app.SaveVisitAsync(rep, M4Data.Sold(inX, await app.VisitPhotoAsync(rep.Id), (prodA.Id, 1)))).Flags.HasFlag(VisitFlags.OffPlan));
    }

    [Fact]
    public async Task BR16_restock_day_not_off_plan_but_off_day_and_no_plan_are()
    {
        var (rep, prodA) = await Rep();
        var outlet = await app.NewOutletAtAsync(rep.Id);
        await app.PlanAsync(rep.Id, M4Data.Today, [], [], PlanDayType.Restock);
        await app.PlanAsync(rep.Id, M4Data.Today.AddDays(-1), [], [], PlanDayType.Off);
        using var _ = app.Clock.Freeze(M4Data.Now);
        Assert.False((await app.SaveVisitAsync(rep, M4Data.Sold(outlet, await app.VisitPhotoAsync(rep.Id), (prodA.Id, 1)))).Flags.HasFlag(VisitFlags.OffPlan));

        VisitInput At(DateTime t) => M4Data.Sold(outlet, null, (prodA.Id, 1)) with { EntryMode = EntryMode.Backfilled, VisitedAt = t, StartedAt = t, Latitude = null, Longitude = null };
        Assert.True((await app.SaveVisitAsync(rep, At(M4Data.Vn(15, 9)))).Flags.HasFlag(VisitFlags.OffPlan)); // ngày Nghỉ
        Assert.True((await app.SaveVisitAsync(rep, At(M4Data.Vn(14, 9)))).Flags.HasFlag(VisitFlags.OffPlan)); // chưa có kế hoạch
    }

    [Fact]
    public async Task BR201_flags_collected_from_previous_visits_and_photos()
    {
        var (rep, prodA) = await Rep();
        var (o1, o2, o3) = (await app.NewOutletAtAsync(rep.Id), await app.NewOutletAtAsync(rep.Id), await app.NewOutletAtAsync(rep.Id, lat: 21.2));
        using var _ = app.Clock.Freeze(M4Data.Now);
        var hashPhoto = await app.VisitPhotoAsync(rep.Id, M4Data.Now.AddMinutes(-1), hash: 0x0F0F0F0F0F0F0F0F);
        var first = await app.SaveVisitAsync(rep, M4Data.Sold(o1, hashPhoto, (prodA.Id, 1)) with { VisitedAt = M4Data.Now.AddMinutes(-30) });
        var second = await app.SaveVisitAsync(rep, M4Data.Sold(o2, await app.VisitPhotoAsync(rep.Id, M4Data.Now.AddMinutes(-1), hash: 0x0F0F0F0F0F0F0F1F), (prodA.Id, 1)) with { VisitedAt = M4Data.Now.AddMinutes(-20) });
        Assert.True(second.Flags.HasFlag(VisitFlags.PhotoDuplicate));
        Assert.False(second.Flags.HasFlag(VisitFlags.SameCoords)); // mới 1 điểm khác cùng tọa độ

        var third = await app.SaveVisitAsync(rep, M4Data.Sold(o3, await app.VisitPhotoAsync(rep.Id, M4Data.Now.AddMinutes(-1)), (prodA.Id, 1)));
        Assert.True(third.Flags.HasFlag(VisitFlags.SameCoords)); // GPS (21,105) trùng phiếu ở o1, o2
        Assert.True(third.Flags.HasFlag(VisitFlags.FarFromOutlet));
        Assert.True(third.Flags.HasFlag(VisitFlags.OddAccuracy)); // 10, 10, 10
        Assert.False(first.Flags.HasFlag(VisitFlags.OddAccuracy));
    }
}
