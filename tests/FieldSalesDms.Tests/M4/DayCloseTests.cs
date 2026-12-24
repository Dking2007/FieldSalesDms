using System.Net;
using System.Text.Json;
using FieldSalesDms.Web.Domain;
using FieldSalesDms.Web.Services;
using Microsoft.EntityFrameworkCore;
using static FieldSalesDms.Tests.M4.M4Data;

namespace FieldSalesDms.Tests.M4;

/// <summary>Chốt ngày (F5, BR-40, BR-120, BR-185). Mặc định 16/12 17:30: nhận 100 Sản phẩm A 15 000 đ; phiếu bán 10, không bán, bán 5 (và một phiếu đã hủy).</summary>
[Collection(nameof(AppCollection))]
public class DayCloseTests(AppFixture app)
{
    private static readonly DateTime Evening = Vn(16, 17, 30);
    private static string Signature => "data:image/png;base64," + Convert.ToBase64String(TestImages.Png(300, 100));

    private async Task<(AppUser Rep, int Outlet, Product ProdA)> Day()
    {
        var rep = await app.NewRepAsync();
        var prodA = await app.NewProductAsync("Sản phẩm A");
        var outlet = await app.NewOutletAtAsync(rep.Id);
        using (app.Clock.Freeze(Vn(16, 8))) await app.ReceiveAsync(rep, prodA.Id, 100);
        await app.InsertVisitAsync(rep.Id, outlet, lines: [(prodA.Id, 10)], visitedAtUtc: Vn(16, 9));
        await app.InsertVisitAsync(rep.Id, outlet, visitedAtUtc: Vn(16, 10));
        await app.InsertVisitAsync(rep.Id, outlet, lines: [(prodA.Id, 5)], visitedAtUtc: Vn(16, 11));
        await app.InsertVisitAsync(rep.Id, outlet, lines: [(prodA.Id, 7)], visitedAtUtc: Vn(16, 12), cancelled: true);
        return (rep, outlet, prodA);
    }

    private Task<string?> Close(AppUser rep, DayCloseInput input) => app.AsUser<DayCloseService, string?>(rep.Id, (d, s) => d.CloseAsync(s, input));
    private static DayCloseInput Input(DateOnly? date = null, string? sign = null, int pending = 0, double? lat = null, double? lng = null) =>
        new(date ?? Today, sign ?? Signature, pending, lat, lng, lat is null ? null : 10);

    [Fact]
    public async Task BR40_summary_counts_visits_received_sold_revenue_and_closing_stock()
    {
        var (rep, _, prodA) = await Day();
        using var _ = app.Clock.Freeze(Evening);
        var s = await app.AsUser<DayCloseService, DayCloseSummary>(rep.Id, (d, _) => d.GetSummaryAsync(rep.Id, Today));
        Assert.Equal((3, 2, 1, 100, 15, 225_000m, 0, false), (s.VisitCount, s.SoldCount, s.NotSoldCount, s.ReceivedQty, s.SoldQty, s.Revenue, s.NeedsFixCount, s.IsClosed));
        Assert.Equal(85, s.ClosingStock.Single(l => l.ProductId == prodA.Id).Quantity);
    }

    [Fact]
    public async Task BR40_close_requires_signature()
    {
        var (rep, _, _) = await Day();
        using var _ = app.Clock.Freeze(Evening);
        Assert.Equal("Cần ký tay trước khi chốt ngày", await Close(rep, Input(sign: "")));
        Assert.Equal("Cần ký tay trước khi chốt ngày", await Close(rep, Input(sign: "data:image/png;base64,###")));
        Assert.False(await app.Db(db => db.DayCloses.AnyAsync(d => d.RepId == rep.Id)));
    }

    [Fact]
    public async Task BR40_close_saves_signature_and_summary()
    {
        var (rep, _, _) = await Day();
        using var _ = app.Clock.Freeze(Evening);
        Assert.Null(await Close(rep, Input()));
        var close = await app.Db(db => db.DayCloses.SingleAsync(d => d.RepId == rep.Id));
        Assert.Equal((Evening, false), (close.ClosedAtUtc, close.IsLate));
        var photo = await app.Db(db => db.Photos.SingleAsync(p => p.Id == close.SignaturePhotoId));
        Assert.Equal(PhotoKind.Signature, photo.Kind);
        Assert.True(File.Exists(Path.Combine(app.UploadsPath, photo.RelativePath)));
        Assert.Equal(225_000m, JsonDocument.Parse(close.Summary).RootElement.GetProperty("Revenue").GetDecimal());
        Assert.Equal("Ngày 16/12 đã chốt lúc 17:30", await Close(rep, Input()));
    }

    [Fact]
    public async Task BR40_closing_yesterday_after_midnight_is_late()
    {
        var (rep, _, _) = await Day();
        using var _ = app.Clock.Freeze(Vn(17, 8));
        Assert.Null(await Close(rep, Input(Today)));
        Assert.True(await app.Db(db => db.DayCloses.Where(d => d.RepId == rep.Id).Select(d => d.IsLate).SingleAsync()));
        Assert.Equal("Chỉ chốt được hôm nay và 2 ngày trước.", await Close(rep, Input(new DateOnly(2026, 12, 14))));
    }

    [Fact]
    public async Task BR185_close_blocked_while_client_has_pending_tickets()
    {
        var (rep, _, _) = await Day();
        using var _ = app.Clock.Freeze(Evening);
        Assert.Equal("Còn 2 phiếu chờ gửi. Có mạng để gửi xong rồi mới chốt được.", await Close(rep, Input(pending: 2)));
        Assert.False(await app.Db(db => db.DayCloses.AnyAsync(d => d.RepId == rep.Id)));
    }

    [Fact]
    public async Task BR185_close_blocked_by_needs_fix_ticket()
    {
        var (rep, outlet, prodA) = await Day();
        await app.InsertVisitAsync(rep.Id, outlet, lines: [(prodA.Id, 500)], visitedAtUtc: Vn(16, 13), status: VisitStatus.NeedsFix);
        using var _ = app.Clock.Freeze(Evening);
        Assert.Equal("Còn 1 phiếu cần sửa trước khi chốt", await Close(rep, Input()));
        Assert.Contains("Còn 1 phiếu cần sửa trước khi chốt", await (await app.ClientAsync(rep.UserName!)).GetStringAsync("/field/chot-ngay"));
    }

    [Fact]
    public async Task BR120_day_close_writes_ping()
    {
        var (rep, _, _) = await Day();
        using var _ = app.Clock.Freeze(Evening.AddHours(-1)); // 16:30, trong giờ làm việc
        Assert.Null(await Close(rep, Input(lat: 21.1, lng: 105.1)));
        var close = await app.Db(db => db.DayCloses.SingleAsync(d => d.RepId == rep.Id));
        var ping = await app.Db(db => db.LocationPings.SingleAsync(p => p.RepId == rep.Id && p.Source == LocationSource.DayClose));
        Assert.Equal((close.Id, 21.1), (ping.RefId!.Value, ping.Latitude));
    }

    [Fact]
    public async Task F5_page_shows_summary_and_signature_pad()
    {
        var (rep, _, _) = await Day();
        using var _ = app.Clock.Freeze(Evening);
        var c = await app.ClientAsync(rep.UserName!);
        var html = await c.GetStringAsync("/field/chot-ngay");
        foreach (var s in new[] { "Phiếu đơn", "3 (2 bán, 1 không)", "225.000", "Tồn Sản phẩm A", "<canvas", "Xác nhận chốt ngày" }) Assert.Contains(s, html);
        Assert.Matches("src=\"/js/signature[.a-z0-9]*\\.js\"", html);

        var post = await TestHttp.PostFormAsync(c, "/field/chot-ngay", new() { ["ngay"] = "2026-12-16", ["Signature"] = Signature, ["Pending"] = "0", ["Lat"] = "", ["Lng"] = "" });
        Assert.Equal(HttpStatusCode.Redirect, post.StatusCode);
        var done = await c.GetStringAsync("/field/chot-ngay");
        Assert.Contains("Đã chốt lúc 17:30", done);
        Assert.DoesNotContain("<canvas", done);
        Assert.Contains("Hôm nay đã chốt lúc 17:30", await c.GetStringAsync("/field/toi"));
    }

    [Fact]
    public async Task BR40_field_api_day_close_returns_422_with_message()
    {
        var (rep, _, _) = await Day();
        using var _ = app.Clock.Freeze(Evening);
        var api = await FieldApiClient.LoginAsync(app, rep.UserName!);
        var r = await api.PostJsonAsync("/field/api/day-close", new { date = "2026-12-16", signaturePngDataUrl = "", clientPendingCount = 1 });
        Assert.Equal(HttpStatusCode.UnprocessableEntity, r.StatusCode);
        Assert.Equal("Còn 1 phiếu chờ gửi. Có mạng để gửi xong rồi mới chốt được.", await TestHttp.ErrorAsync(r));
        Assert.Equal(HttpStatusCode.OK, (await api.PostJsonAsync("/field/api/day-close", new { date = "2026-12-16", signaturePngDataUrl = Signature, clientPendingCount = 0 })).StatusCode);
    }
}
