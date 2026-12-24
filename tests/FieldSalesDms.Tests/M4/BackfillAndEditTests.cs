using System.Net;
using FieldSalesDms.Web.Domain;
using FieldSalesDms.Web.Services;
using Microsoft.EntityFrameworkCore;
using static FieldSalesDms.Tests.M4.M4Data;

namespace FieldSalesDms.Tests.M4;

/// <summary>Nhập bù (F4, BR-34), Lịch sử (F9), sửa và hủy trước khi chốt ngày (BR-28, BR-41, BR-56). Giờ: thứ Tư 16/12 10:00, BackfillMaxDays = 2.</summary>
[Collection(nameof(AppCollection))]
public class BackfillAndEditTests(AppFixture app)
{
    private async Task<(AppUser Rep, int Outlet, Product ProdA)> Setup(int receive = 30)
    {
        var rep = await app.NewRepAsync();
        var prodA = await app.NewProductAsync("Sản phẩm A");
        var outlet = await app.NewOutletAtAsync(rep.Id);
        using (app.Clock.Freeze(Vn(10, 8))) await app.ReceiveAsync(rep, prodA.Id, receive);
        return (rep, outlet, prodA);
    }

    private static VisitInput Backfill(int outlet, DateTime at, int product) =>
        Sold(outlet, null, (product, 2)) with { EntryMode = EntryMode.Backfilled, StartedAt = at, VisitedAt = at };

    private Task<string?> Cancel(AppUser rep, int id, string reason) => app.AsUser<VisitService, string?>(rep.Id, (v, s) => v.CancelAsync(s, id, reason));

    [Fact]
    public async Task BR34_backfill_allowed_for_today_and_two_days_back()
    {
        var (rep, outlet, prodA) = await Setup();
        using var _ = app.Clock.Freeze(Now);
        var r = await app.SaveVisitAsync(rep, Backfill(outlet, Vn(14, 15, 30), prodA.Id));
        Assert.Equal(SaveOutcome.Created, r.Outcome);
        var v = await app.Db(db => db.Visits.SingleAsync(x => x.Id == r.VisitId));
        Assert.Equal((EntryMode.Backfilled, new DateOnly(2026, 12, 14), (double?)null), (v.EntryMode, v.BusinessDate, v.Latitude));
        Assert.False(v.Flags.HasFlag(VisitFlags.NoGps));
    }

    [Fact]
    public async Task BR34_backfill_rejected_three_days_back()
    {
        var (rep, outlet, prodA) = await Setup();
        using var _ = app.Clock.Freeze(Now);
        var r = await app.SaveVisitAsync(rep, Backfill(outlet, Vn(13, 15), prodA.Id));
        Assert.Equal("Chỉ nhập bù được cho hôm nay và 2 ngày trước.", r.Error);
    }

    [Fact]
    public async Task BR34_backfill_rejected_for_closed_day()
    {
        var (rep, outlet, prodA) = await Setup();
        await app.CloseDayAsync(rep.Id, Today.AddDays(-1));
        using var _ = app.Clock.Freeze(Now);
        var r = await app.SaveVisitAsync(rep, Backfill(outlet, Vn(15, 15), prodA.Id));
        Assert.Equal("Ngày 15/12 đã chốt, không nhập bù được.", r.Error);
    }

    [Fact]
    public async Task BR34_backfill_time_cannot_be_in_future()
    {
        var (rep, outlet, prodA) = await Setup();
        using var _ = app.Clock.Freeze(Now);
        var r = await app.SaveVisitAsync(rep, Backfill(outlet, Vn(16, 11), prodA.Id));
        Assert.Equal(VisitService.FutureVisit, r.Error);
    }

    [Fact]
    public async Task BR56_rep_cancels_with_reason_and_stock_returns()
    {
        var (rep, outlet, prodA) = await Setup(20);
        using var _ = app.Clock.Freeze(Now);
        var r = await app.SaveVisitAsync(rep, Sold(outlet, await app.VisitPhotoAsync(rep.Id), (prodA.Id, 10)));
        Assert.Equal(10, (await app.OnHandAsync(rep.Id))[prodA.Id]);
        Assert.Equal("Cần ghi lý do hủy.", await Cancel(rep, r.VisitId!.Value, " "));
        Assert.Null(await Cancel(rep, r.VisitId!.Value, "Lập nhầm điểm"));
        Assert.Equal(20, (await app.OnHandAsync(rep.Id))[prodA.Id]);
        var v = await app.Db(db => db.Visits.SingleAsync(x => x.Id == r.VisitId));
        Assert.Equal((true, "Lập nhầm điểm", rep.Id, Now), (v.IsCancelled, v.CancelReason, v.CancelledById!.Value, v.CancelledAtUtc!.Value));
        var key = Visit.Key(v.ClientId);
        Assert.Equal("Lập nhầm điểm", await app.Db(db => db.AuditLogs.Where(l => l.Entity == "Visit" && l.Key == key && l.Action == AuditAction.Update).Select(l => l.Reason).SingleAsync()));
        Assert.Equal(VisitService.NotFound, await Cancel(rep, r.VisitId!.Value, "lần hai"));
    }

    [Fact]
    public async Task BR56_rep_edits_quantity_before_close()
    {
        var (rep, outlet, prodA) = await Setup();
        using var _ = app.Clock.Freeze(Now);
        var input = Sold(outlet, await app.VisitPhotoAsync(rep.Id), (prodA.Id, 10));
        var r = await app.SaveVisitAsync(rep, input);
        var up = await app.AsUser<VisitService, VisitSaveResult>(rep.Id, (v, s) => v.UpdateAsync(s, r.VisitId!.Value, input with { Lines = [new(prodA.Id, 12)] }));
        Assert.Equal(SaveOutcome.Updated, up.Outcome);
        Assert.Equal(18, (await app.OnHandAsync(rep.Id))[prodA.Id]);
        Assert.Equal(180_000m, await app.Db(db => db.Visits.Where(x => x.Id == r.VisitId).Select(x => x.TotalAmount).SingleAsync()));
    }

    [Fact]
    public async Task BR41_rep_cannot_edit_or_cancel_after_close()
    {
        var (rep, outlet, prodA) = await Setup();
        using var _ = app.Clock.Freeze(Now);
        var input = Sold(outlet, await app.VisitPhotoAsync(rep.Id), (prodA.Id, 10));
        var r = await app.SaveVisitAsync(rep, input);
        await app.CloseDayAsync(rep.Id, Today);
        const string closed = "Ngày 16/12 đã chốt, không sửa hay hủy được.";
        Assert.Equal(closed, (await app.AsUser<VisitService, VisitSaveResult>(rep.Id, (v, s) => v.UpdateAsync(s, r.VisitId!.Value, input with { Lines = [new(prodA.Id, 1)] }))).Error);
        Assert.Equal(closed, await Cancel(rep, r.VisitId!.Value, "Lập nhầm"));
        var html = await (await app.ClientAsync(rep.UserName!)).GetStringAsync($"/field/lich-su/{r.VisitId}");
        Assert.Contains(closed, html);
        Assert.DoesNotContain("Hủy phiếu này", html);
    }

    [Fact]
    public async Task BR28_rep_cancels_receipt_before_close()
    {
        var rep = await app.NewRepAsync();
        var prodA = await app.NewProductAsync("Sản phẩm A");
        var outlet = await app.NewOutletAtAsync(rep.Id);
        using var _ = app.Clock.Freeze(Now.AddHours(-1));
        async Task<ServiceResult<StockReceipt>> CancelReceipt(int id, string reason) =>
            await app.AsUser<StockService, ServiceResult<StockReceipt>>(rep.Id, (st, s) => st.CancelReceiptAsync(s, id, reason));

        var first = await app.ReceiveAsync(rep, prodA.Id, 100);
        Assert.Equal("Cần ghi lý do hủy.", (await CancelReceipt(first, "")).Error);
        Assert.True((await CancelReceipt(first, "Nhập nhầm nhà phân phối")).Ok);
        Assert.False((await app.OnHandAsync(rep.Id)).ContainsKey(prodA.Id));
        Assert.True(await app.Db(db => db.StockReceipts.Where(x => x.Id == first).Select(x => x.IsDeleted).SingleAsync()));
        var key = await app.Db(db => db.StockReceipts.Where(x => x.Id == first).Select(x => x.ClientId).SingleAsync());
        Assert.Equal("Nhập nhầm nhà phân phối", await app.Db(db => db.AuditLogs.Where(l => l.Entity == "StockReceipt" && l.Key == StockReceipt.Key(key) && l.Action == AuditAction.Update).Select(l => l.Reason).SingleAsync()));

        var second = await app.ReceiveAsync(rep, prodA.Id, 100);
        await app.SaveVisitAsync(rep, Sold(outlet, await app.VisitPhotoAsync(rep.Id), (prodA.Id, 30)) with { VisitedAt = Now.AddHours(-1), StartedAt = Now.AddHours(-1), SentAt = Now.AddHours(-1) });
        Assert.Equal("Hàng của phiếu này đã bán, không hủy được. Chỉ còn 70 bao Sản phẩm A.", (await CancelReceipt(second, "Nhầm")).Error);
        var less = await app.AsUser<StockService, ServiceResult<StockReceipt>>(rep.Id, (st, s) => st.UpdateReceiptAsync(s, second, [new(prodA.Id, 20)]));
        Assert.Equal("Hàng của phiếu này đã bán, không giảm được. Chỉ còn 70 bao Sản phẩm A.", less.Error);
        Assert.True((await app.AsUser<StockService, ServiceResult<StockReceipt>>(rep.Id, (st, s) => st.UpdateReceiptAsync(s, second, [new(prodA.Id, 40)]))).Ok);
        Assert.Equal(10, (await app.OnHandAsync(rep.Id))[prodA.Id]);

        await app.CloseDayAsync(rep.Id, Today);
        Assert.Equal("Ngày 16/12 đã chốt, không sửa hay hủy được.", (await CancelReceipt(second, "Nhầm")).Error);
    }

    [Fact]
    public async Task BR50_rep_cannot_open_other_reps_visit()
    {
        var (a, outlet, prodA) = await Setup();
        var b = await app.NewRepAsync();
        using var _ = app.Clock.Freeze(Now);
        var r = await app.SaveVisitAsync(a, Sold(outlet, await app.VisitPhotoAsync(a.Id), (prodA.Id, 1)));
        var c = await app.ClientAsync(b.UserName!);
        Assert.Equal(HttpStatusCode.NotFound, (await c.GetAsync($"/field/lich-su/{r.VisitId}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await c.GetAsync($"/field/phieu-don/{outlet}?sua={r.VisitId}")).StatusCode);
        var api = await FieldApiClient.LoginAsync(app, b.UserName!);
        Assert.Equal(HttpStatusCode.NotFound, (await api.PostJsonAsync($"/field/api/visits/{r.VisitId}/cancel", new { reason = "thử" })).StatusCode);
        Assert.False(await app.Db(db => db.Visits.Where(x => x.Id == r.VisitId).Select(x => x.IsCancelled).SingleAsync()));
    }

    [Fact]
    public async Task F9_history_lists_last_seven_days_with_labels()
    {
        var (rep, outlet, prodA) = await Setup();
        var other = await app.NewOutletAtAsync(rep.Id, name: "Quán Tám Ngày");
        await app.InsertVisitAsync(rep.Id, outlet, lines: [(prodA.Id, 2)], visitedAtUtc: Vn(16, 8), cancelled: true);
        await app.InsertVisitAsync(rep.Id, outlet, visitedAtUtc: Vn(15, 9));
        await app.InsertVisitAsync(rep.Id, other, visitedAtUtc: Vn(8, 9));
        using var _ = app.Clock.Freeze(Now);
        await app.SaveVisitAsync(rep, Backfill(outlet, Vn(14, 15), prodA.Id));
        var html = await (await app.ClientAsync(rep.UserName!)).GetStringAsync("/field/lich-su");
        foreach (var s in new[] { "Nhập bù", "Đã hủy", "Không bán", "Có bán", "Hôm nay", "Hôm qua, 15/12", "Hôm kia, 14/12", "data-outbox-list" }) Assert.Contains(s, html);
        Assert.DoesNotContain("Quán Tám Ngày", html);
        Assert.Contains("Nhận hàng, 30 bao", html); // phiếu nhận 10/12 là ngày thứ 7
    }

    [Fact]
    public async Task F9_detail_shows_location_text_and_cancel_form_before_close()
    {
        var (rep, outlet, prodA) = await Setup();
        using var _ = app.Clock.Freeze(Now);
        var r = await app.SaveVisitAsync(rep, Sold(outlet, await app.VisitPhotoAsync(rep.Id), (prodA.Id, 3)) with { Latitude = 21.0003, Longitude = 105.0 });
        var c = await app.ClientAsync(rep.UserName!);
        var html = await c.GetStringAsync($"/field/lich-su/{r.VisitId}");
        Assert.Contains("Đúng chỗ, cách 33 m", html);
        Assert.Contains("Hủy phiếu này", html);
        Assert.Contains($"href=\"/field/phieu-don/{outlet}?sua={r.VisitId}\"", html);
        var post = await TestHttp.PostFormAsync(c, $"/field/lich-su/{r.VisitId}?handler=Cancel", new() { ["reason"] = "Lập nhầm điểm" });
        Assert.Equal(HttpStatusCode.Redirect, post.StatusCode);
        Assert.Equal(30, (await app.OnHandAsync(rep.Id))[prodA.Id]);
        Assert.Equal(HttpStatusCode.NotFound, (await c.GetAsync($"/field/phieu-don/{outlet}?sua={r.VisitId}")).StatusCode);
    }

    [Fact]
    public async Task F4_backfill_page_offers_today_and_two_previous_days()
    {
        var (rep, outlet, _) = await Setup();
        await app.CloseDayAsync(rep.Id, Today.AddDays(-2));
        using var _ = app.Clock.Freeze(Now);
        var c = await app.ClientAsync(rep.UserName!);
        var html = await c.GetStringAsync("/field/nhap-bu?q=tap+hoa");
        foreach (var s in new[] { "Hôm nay", "Hôm qua, 15/12", "Hôm kia, 14/12 (đã chốt)", "type=\"time\"" }) Assert.Contains(s, html);
        Assert.DoesNotContain("13/12", html);
        Assert.Contains($"href=\"/field/phieu-don/{outlet}?bu=2026-12-16T09:30\"", html);

        var form = await c.GetStringAsync($"/field/phieu-don/{outlet}?bu=2026-12-15T15:30");
        Assert.Contains("data-mode=\"Backfilled\"", form);
        Assert.Contains("Ghé lúc 15:30, 15/12", form);
        Assert.Contains("Ngày 14/12 đã chốt, không nhập bù được.", await c.GetStringAsync($"/field/phieu-don/{outlet}?bu=2026-12-14T15:30"));
    }
}
