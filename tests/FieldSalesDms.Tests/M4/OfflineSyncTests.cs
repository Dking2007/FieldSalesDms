using FieldSalesDms.Web.Domain;
using FieldSalesDms.Web.Services;
using Microsoft.EntityFrameworkCore;
using static FieldSalesDms.Tests.M4.M4Data;
using VisitInput = FieldSalesDms.Web.Services.VisitInput;

namespace FieldSalesDms.Tests.M4;

[Collection(nameof(AppCollection))]
public class OfflineSyncTests(AppFixture app)
{
    private async Task<(AppUser Rep, int Outlet, Product ProdA)> Setup(int receive = 30)
    {
        var rep = await app.NewRepAsync();
        var prodA = await app.NewProductAsync("Sản phẩm A");
        var outlet = await app.NewOutletAtAsync(rep.Id);
        using (app.Clock.Freeze(Vn(10, 8))) await app.ReceiveAsync(rep, prodA.Id, receive);
        return (rep, outlet, prodA);
    }

    /// <summary>Phiếu bán gửi từ hàng đợi, lập lúc visitedAt (ảnh chụp cùng lúc), máy "may-a".</summary>
    private async Task<VisitInput> Queued(AppUser rep, int outlet, int product, int qty, DateTime visitedAt, DateTime sentAt) =>
        Sold(outlet, await app.VisitPhotoAsync(rep.Id, visitedAt), (product, qty)) with
        {
            DeviceId = "may-a", StartedAt = visitedAt.AddMinutes(-3), VisitedAt = visitedAt, SentAt = sentAt, Queued = true,
        };

    private Task<Visit> Load(int id) => app.Db(db => db.Visits.Include(v => v.Lines).SingleAsync(v => v.Id == id));

    [Fact]
    public async Task BR185_queued_ticket_over_stock_saved_as_needs_fix()
    {
        var (rep, outlet, prodA) = await Setup();
        using var _ = app.Clock.Freeze(Now);
        var r = await app.SaveVisitAsync(rep, await Queued(rep, outlet, prodA.Id, 40, Now.AddMinutes(-30), Now));
        Assert.Equal(SaveOutcome.NeedsFix, r.Outcome);
        Assert.Equal("Chỉ còn 30 bao Sản phẩm A. Mở phiếu để sửa số.", r.Message);
        var v = await Load(r.VisitId!.Value);
        Assert.Equal((VisitStatus.NeedsFix, NeedsFixReason.InsufficientStock), (v.Status, v.NeedsFixReason));
        Assert.Equal(30, (await app.OnHandAsync(rep.Id))[prodA.Id]);

        // Online thì vẫn từ chối như BR-25
        Assert.Equal(SaveOutcome.Rejected, (await app.SaveVisitAsync(rep, (await Queued(rep, outlet, prodA.Id, 40, Now, Now)) with { Queued = false })).Outcome);
    }

    [Fact]
    public async Task BR185_rep_fixes_needs_fix_ticket_then_saved()
    {
        var (rep, outlet, prodA) = await Setup();
        using var _ = app.Clock.Freeze(Now);
        var input = await Queued(rep, outlet, prodA.Id, 40, Now.AddMinutes(-30), Now);
        var r = await app.SaveVisitAsync(rep, input);

        var tooMany = await app.AsUser<VisitService, VisitSaveResult>(rep.Id, (v, s) => v.UpdateAsync(s, r.VisitId!.Value, input with { Lines = [new(prodA.Id, 31)] }));
        Assert.Equal("Chỉ còn 30 bao Sản phẩm A.", tooMany.Error);
        var fixedUp = await app.AsUser<VisitService, VisitSaveResult>(rep.Id, (v, s) => v.UpdateAsync(s, r.VisitId!.Value, input with { Lines = [new(prodA.Id, 30)] }));
        Assert.Equal(SaveOutcome.Updated, fixedUp.Outcome);
        var v = await Load(r.VisitId!.Value);
        Assert.Equal((VisitStatus.Saved, (NeedsFixReason?)null, 30, 450_000m), (v.Status, v.NeedsFixReason, v.Lines.Single().Quantity, v.TotalAmount));
        Assert.False((await app.OnHandAsync(rep.Id)).ContainsKey(prodA.Id));
    }

    [Fact]
    public async Task BR56_rep_edits_saved_visit_before_close_with_returned_stock_and_kept_price()
    {
        var (rep, outlet, prodA) = await Setup();
        using var _ = app.Clock.Freeze(Now);
        var input = Sold(outlet, await app.VisitPhotoAsync(rep.Id), (prodA.Id, 20));
        var r = await app.SaveVisitAsync(rep, input);
        await app.Db(db => db.Products.Where(p => p.Id == prodA.Id).ExecuteUpdateAsync(x => x.SetProperty(p => p.Price, 20_000m)));

        // còn 10 trên tay, cộng trả 20 của chính phiếu này thì sửa thành 30 được
        var up = await app.AsUser<VisitService, VisitSaveResult>(rep.Id, (v, s) => v.UpdateAsync(s, r.VisitId!.Value, input with { Lines = [new(prodA.Id, 30)] }));
        Assert.Equal(SaveOutcome.Updated, up.Outcome);
        var v = await Load(r.VisitId!.Value);
        Assert.Equal((15_000m, 450_000m), (v.Lines.Single().UnitPrice, v.TotalAmount));
        var key = $"{v.ClientId:N}/{prodA.Id}";
        var log = await app.Db(db => db.AuditLogs.Where(l => l.Entity == "VisitLine" && l.Key == key && l.Action == AuditAction.Update).SingleAsync());
        Assert.Equal(20, System.Text.Json.JsonDocument.Parse(log.OldValues!).RootElement.GetProperty("Quantity").GetInt32());

        await app.CloseDayAsync(rep.Id, Today);
        var closed = await app.AsUser<VisitService, VisitSaveResult>(rep.Id, (v, s) => v.UpdateAsync(s, r.VisitId!.Value, input with { Lines = [new(prodA.Id, 5)] }));
        Assert.Equal(DayCloseService.ClosedMessage(Today), closed.Error);
        var other = await app.NewRepAsync();
        Assert.Equal(VisitService.NotFound, (await app.AsUser<VisitService, VisitSaveResult>(other.Id, (v, s) => v.UpdateAsync(s, r.VisitId!.Value, input))).Error);
    }

    [Fact]
    public async Task BR202_business_date_from_device_time_2358_sent_0005()
    {
        var (rep, outlet, prodA) = await Setup();
        var sent = new DateTime(2026, 12, 16, 17, 5, 0, DateTimeKind.Utc);
        using var _ = app.Clock.Freeze(sent);
        var r = await app.SaveVisitAsync(rep, await Queued(rep, outlet, prodA.Id, 1, new DateTime(2026, 12, 16, 16, 58, 0, DateTimeKind.Utc), sent));
        var v = await Load(r.VisitId!.Value);
        Assert.Equal(new DateOnly(2026, 12, 16), v.BusinessDate);
        Assert.False(v.Flags.HasFlag(VisitFlags.ClockSkew));
        Assert.Equal(sent, v.ReceivedAtUtc);
    }

    [Fact]
    public async Task BR202_device_clock_off_by_20_minutes_flagged_clock_skew()
    {
        var (rep, outlet, prodA) = await Setup();
        using var _ = app.Clock.Freeze(Now);
        var r = await app.SaveVisitAsync(rep, (await Queued(rep, outlet, prodA.Id, 1, Now.AddMinutes(-25), Now.AddMinutes(-20))) with { Queued = false });
        Assert.True(r.Flags.HasFlag(VisitFlags.ClockSkew));
    }

    [Fact]
    public async Task BR202_offline_fifo_queue_not_flagged_clock_skew()
    {
        var (rep, outlet, prodA) = await Setup();
        var sent = new DateTime(2026, 12, 16, 2, 50, 0, DateTimeKind.Utc);
        using var _ = app.Clock.Freeze(sent);
        var a = await app.SaveVisitAsync(rep, await Queued(rep, outlet, prodA.Id, 1, new DateTime(2026, 12, 16, 2, 20, 0, DateTimeKind.Utc), sent));
        var b = await app.SaveVisitAsync(rep, await Queued(rep, outlet, prodA.Id, 1, new DateTime(2026, 12, 16, 2, 30, 0, DateTimeKind.Utc), sent));
        Assert.False(a.Flags.HasFlag(VisitFlags.ClockSkew));
        Assert.False(b.Flags.HasFlag(VisitFlags.ClockSkew));
    }

    [Fact]
    public async Task BR202_creation_time_going_backwards_flagged_clock_skew()
    {
        var (rep, outlet, prodA) = await Setup();
        using var _ = app.Clock.Freeze(Now);
        var a = await app.SaveVisitAsync(rep, await Queued(rep, outlet, prodA.Id, 1, Now, Now));
        var b = await app.SaveVisitAsync(rep, await Queued(rep, outlet, prodA.Id, 1, Now.AddDays(-1), Now));
        Assert.False(a.Flags.HasFlag(VisitFlags.ClockSkew));
        Assert.True(b.Flags.HasFlag(VisitFlags.ClockSkew));
        // máy khác thì không so
        var c = await app.SaveVisitAsync(rep, (await Queued(rep, outlet, prodA.Id, 1, Now.AddDays(-1), Now)) with { DeviceId = "may-b" });
        Assert.False(c.Flags.HasFlag(VisitFlags.ClockSkew));
    }

    [Fact]
    public async Task BR202_ticket_for_closed_day_saved_as_needs_fix_not_counted_in_stock()
    {
        var (rep, outlet, prodA) = await Setup();
        const string summary = "{\"onHand\": 30}";
        await app.CloseDayAsync(rep.Id, Today, summary);
        using var _ = app.Clock.Freeze(Now);
        var r = await app.SaveVisitAsync(rep, await Queued(rep, outlet, prodA.Id, 5, Now.AddMinutes(-60), Now));
        Assert.Equal(SaveOutcome.NeedsFix, r.Outcome);
        Assert.Equal(VisitService.ClosedDayQueuedMessage(Today), r.Message);
        Assert.Equal(NeedsFixReason.DayClosed, (await Load(r.VisitId!.Value)).NeedsFixReason);
        Assert.Equal(30, (await app.OnHandAsync(rep.Id))[prodA.Id]);
        Assert.Equal(summary, await app.Db(db => db.DayCloses.Where(d => d.RepId == rep.Id && d.BusinessDate == Today).Select(d => d.Summary).SingleAsync()));

        // Chuyên viên không tự sửa được phiếu này
        var up = await app.AsUser<VisitService, VisitSaveResult>(rep.Id, (v, s) => v.UpdateAsync(s, r.VisitId!.Value, M4Data.Sold(outlet, null, (prodA.Id, 1))));
        Assert.Equal(VisitService.WaitingOffice, up.Error);
    }

    [Fact]
    public async Task BR41_analyst_resolves_needs_fix_with_reason()
    {
        var (rep, outlet, prodA) = await Setup();
        await app.CloseDayAsync(rep.Id, Today);
        using var _ = app.Clock.Freeze(Now);
        var r = await app.SaveVisitAsync(rep, await Queued(rep, outlet, prodA.Id, 5, Now.AddMinutes(-60), Now));
        var id = r.VisitId!.Value;
        var analyst = await app.UserIdAsync("0912000003");

        Assert.Equal(VisitService.NeedReason, await app.AsUser<VisitService, string?>(analyst, (v, s) => v.ResolveNeedsFixAsync(s, id, " ")));
        Assert.Equal(VisitService.OnlyDataCorrect, await app.AsUser<VisitService, string?>(rep.Id, (v, s) => v.ResolveNeedsFixAsync(s, id, "Tự nhận")));
        Assert.Equal(VisitService.OnlyDataCorrect, await app.AsUser<VisitService, string?>(await app.UserIdAsync("0912000002"), (v, s) => v.ResolveNeedsFixAsync(s, id, "Giám sát")));
        Assert.Null(await app.AsUser<VisitService, string?>(analyst, (v, s) => v.ResolveNeedsFixAsync(s, id, "Phiếu gửi muộn do mất sóng")));

        Assert.Equal(VisitStatus.Saved, (await Load(id)).Status);
        Assert.Equal(25, (await app.OnHandAsync(rep.Id))[prodA.Id]);
        var key = Visit.Key((await Load(id)).ClientId);
        Assert.True(await app.Db(db => db.AuditLogs.AnyAsync(l => l.Entity == "Visit" && l.Key == key && l.Action == AuditAction.Update && l.Reason == "Phiếu gửi muộn do mất sóng")));
        Assert.Equal(VisitService.AlreadySaved, await app.AsUser<VisitService, string?>(analyst, (v, s) => v.ResolveNeedsFixAsync(s, id, "Lần hai")));
    }

    [Fact]
    public async Task BR185_needs_fix_ticket_fixed_through_field_api()
    {
        var (rep, outlet, prodA) = await Setup();
        using var _ = app.Clock.Freeze(Now);
        var api = await FieldApiClient.LoginAsync(app, rep.UserName!);
        var input = await Queued(rep, outlet, prodA.Id, 40, Now.AddMinutes(-30), Now);
        var saved = await FieldApiClient.ReadAsync(await api.PostJsonAsync("/field/api/visits", input));
        Assert.Equal("NeedsFix", saved.GetProperty("outcome").GetString());
        var id = saved.GetProperty("visitId").GetInt32();

        var r = await api.PostJsonAsync($"/field/api/visits/{id}", input with { Lines = [new(prodA.Id, 25)] });
        Assert.Equal("Updated", (await FieldApiClient.ReadAsync(r)).GetProperty("outcome").GetString());
        Assert.Equal(5, (await app.OnHandAsync(rep.Id))[prodA.Id]);
    }

    [Fact]
    public async Task BR199_http_resend_returns_200_with_same_visit_id()
    {
        var (rep, outlet, prodA) = await Setup();
        using var _ = app.Clock.Freeze(Now);
        var api = await FieldApiClient.LoginAsync(app, rep.UserName!);
        var input = Sold(outlet, await app.VisitPhotoAsync(rep.Id), (prodA.Id, 5));
        var first = await FieldApiClient.ReadAsync(await api.PostJsonAsync("/field/api/visits", input));
        var again = await api.PostJsonAsync("/field/api/visits", input with { Queued = true });
        Assert.Equal(System.Net.HttpStatusCode.OK, again.StatusCode);
        var second = await FieldApiClient.ReadAsync(again);
        Assert.Equal(first.GetProperty("visitId").GetInt32(), second.GetProperty("visitId").GetInt32());
        Assert.Equal("Duplicate", second.GetProperty("outcome").GetString());
        Assert.Equal(25, (await app.OnHandAsync(rep.Id))[prodA.Id]);
    }

    private async Task<object> ReceiptBody(AppUser rep, int product, int qty, Guid clientId, DateTime? createdAtDevice = null)
    {
        var d = await app.NewDistributorAsync(rep.BranchId);
        return new
        {
            clientId, distributorId = d, warehouseId = await app.MainWarehouseAsync(d), photoId = await app.NewPhotoAsync(rep.Id),
            lines = new[] { new { productId = product, quantity = qty } }, deviceId = "may-a", createdAtDevice, queued = true, label = "Nhận hàng",
        };
    }

    [Fact]
    public async Task BR199_receipt_resend_is_idempotent()
    {
        var rep = await app.NewRepAsync();
        var prodA = await app.NewProductAsync("Sản phẩm A");
        using var _ = app.Clock.Freeze(Now);
        var api = await FieldApiClient.LoginAsync(app, rep.UserName!);
        var body = await ReceiptBody(rep, prodA.Id, 100, Guid.NewGuid());
        var a = await FieldApiClient.ReadAsync(await api.PostJsonAsync("/field/api/receipts", body));
        var b = await FieldApiClient.ReadAsync(await api.PostJsonAsync("/field/api/receipts", body));
        Assert.Equal(a.GetProperty("receiptId").GetInt32(), b.GetProperty("receiptId").GetInt32());
        Assert.Equal(1, await app.Db(db => db.StockReceipts.CountAsync(r => r.RepId == rep.Id)));
        Assert.Equal(100, (await app.OnHandAsync(rep.Id))[prodA.Id]);

        var bad = await api.PostJsonAsync("/field/api/receipts", new { clientId = Guid.NewGuid(), distributorId = 0, warehouseId = 0, photoId = Guid.Empty, lines = Array.Empty<object>() });
        Assert.Equal(System.Net.HttpStatusCode.UnprocessableEntity, bad.StatusCode);
    }

    [Fact]
    public async Task BR185_queued_receipt_keeps_device_time()
    {
        var rep = await app.NewRepAsync();
        var prodA = await app.NewProductAsync("Sản phẩm A");
        var outlet = await app.NewOutletAtAsync(rep.Id);
        using var _ = app.Clock.Freeze(Vn(16, 10));
        var api = await FieldApiClient.LoginAsync(app, rep.UserName!);
        var r = await api.PostJsonAsync("/field/api/receipts", await ReceiptBody(rep, prodA.Id, 100, Guid.NewGuid(), Vn(16, 7, 30)));
        var id = (await FieldApiClient.ReadAsync(r)).GetProperty("receiptId").GetInt32();
        var saved = await app.Db(db => db.StockReceipts.SingleAsync(x => x.Id == id));
        Assert.Equal((Vn(16, 7, 30), Today), (saved.ReceivedAtUtc, saved.BusinessDate));

        // Phiếu đơn lập 08:00 (gửi cùng lúc) bán từ lô này: tồn lúc 08:00 đã có 100
        var visit = Sold(outlet, await app.VisitPhotoAsync(rep.Id, Vn(16, 8)), (prodA.Id, 30)) with
        {
            StartedAt = Vn(16, 7, 55), VisitedAt = Vn(16, 8), SentAt = Vn(16, 10), Queued = true,
        };
        Assert.Equal(SaveOutcome.Created, (await app.SaveVisitAsync(rep, visit)).Outcome);
        Assert.Equal(70, (await app.OnHandAsync(rep.Id))[prodA.Id]);

        // Giờ máy ở tương lai hoặc rơi vào ngày đã chốt: lấy giờ máy chủ nhận
        var future = await api.PostJsonAsync("/field/api/receipts", await ReceiptBody(rep, prodA.Id, 1, Guid.NewGuid(), Vn(16, 12)));
        var fid = (await FieldApiClient.ReadAsync(future)).GetProperty("receiptId").GetInt32();
        Assert.Equal(Vn(16, 10), await app.Db(db => db.StockReceipts.Where(x => x.Id == fid).Select(x => x.ReceivedAtUtc).SingleAsync()));
        await app.CloseDayAsync(rep.Id, Today.AddDays(-1));
        var closed = await api.PostJsonAsync("/field/api/receipts", await ReceiptBody(rep, prodA.Id, 1, Guid.NewGuid(), Vn(15, 16)));
        var cid = (await FieldApiClient.ReadAsync(closed)).GetProperty("receiptId").GetInt32();
        Assert.Equal(Today, await app.Db(db => db.StockReceipts.Where(x => x.Id == cid).Select(x => x.BusinessDate).SingleAsync()));
    }

    [Fact]
    public async Task BR185_queued_visit_keeps_device_time_and_location()
    {
        var (rep, outlet, prodA) = await Setup();
        using var _ = app.Clock.Freeze(Vn(16, 10));
        var api = await FieldApiClient.LoginAsync(app, rep.UserName!);
        var input = Sold(outlet, await app.VisitPhotoAsync(rep.Id, Vn(16, 8, 12)), (prodA.Id, 3)) with
        {
            StartedAt = Vn(16, 8, 10), VisitedAt = Vn(16, 8, 12), SentAt = Vn(16, 10), Latitude = 21.01, Longitude = 105.02, Queued = true,
        };
        var r = await FieldApiClient.ReadAsync(await api.PostJsonAsync("/field/api/visits", input));
        var v = await Load(r.GetProperty("visitId").GetInt32());
        Assert.Equal((Vn(16, 8, 12), 21.01, 105.02, Vn(16, 10)), (v.VisitedAtUtc, v.Latitude!.Value, v.Longitude!.Value, v.ReceivedAtUtc));
    }

    [Fact]
    public async Task BR203_field_pages_load_outbox_and_server_time()
    {
        var rep = await app.NewRepAsync();
        using var _ = app.Clock.Freeze(Now);
        var c = await app.ClientAsync(rep.UserName!);
        var html = await c.GetStringAsync("/field/toi");
        Assert.Matches("src=\"/js/outbox[.a-z0-9]*\\.js\"", html);
        Assert.Contains("name=\"server-time\" content=\"2026-12-16T03:00:00", html);
        Assert.Contains("data-logout", html);
        var js = await c.GetStringAsync("/js/outbox.js");
        Assert.Contains("indexedDB", js);
        Assert.DoesNotContain("watchPosition", js);
        Assert.Equal(System.Net.HttpStatusCode.OK, (await c.GetAsync("/js/tests/outbox.test.html")).StatusCode);
    }
}
