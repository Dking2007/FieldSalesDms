using System.Net;
using FieldSalesDms.Tests.M4;
using FieldSalesDms.Tests.M5;
using FieldSalesDms.Tests.M7;
using FieldSalesDms.Web.Domain;
using FieldSalesDms.Web.Services;
using Microsoft.EntityFrameworkCore;
using static FieldSalesDms.Tests.M6b.M6bKit;

namespace FieldSalesDms.Tests.M6b;

/// <summary>F0 Đầu tháng trên điện thoại (BR-175): hiện một lần, không chặn lập phiếu. Năm 2052, mỗi test tháng riêng.</summary>
[Collection(nameof(AppCollection))]
public class MonthStartTests(AppFixture app)
{
    private const int Y = 2052;

    /// <summary>Chuyên viên mới (vào làm từ 12/2026) có hàng chuyển sang: nhận qty bao ngày 20 tháng trước của (y, m).</summary>
    private async Task<(AppUser Rep, int Product)> RepWithStockAsync(int y, int m, int qty = 180, string? productName = null)
    {
        var rep = await app.NewRepAsync();
        var p = (await app.NewProductAsync(productName)).Id;
        var (py, pm) = Web.Services.MonthSessionService.Prev(y, m);
        await app.InsertReceiptAsync(rep, new DateOnly(py, pm, 20), p, qty: qty);
        return (rep, p);
    }

    private static async Task<string> HtmlAsync(HttpClient c, string url) => WebUtility.HtmlDecode(await c.GetStringAsync(url));

    [Fact]
    public async Task BR175_month_card_shown_once_then_home()
    {
        var (rep, _) = await RepWithStockAsync(Y, 2);
        using var _ = app.Clock.Freeze(Vn(Y, 2, 1, 7, 5));
        var c = await app.ClientAsync(rep.UserName!);
        var r = await c.GetAsync("/field");
        Assert.Equal(HttpStatusCode.Redirect, r.StatusCode);
        Assert.Equal("/field/dau-thang", r.Headers.Location!.OriginalString);
        var card = await HtmlAsync(c, "/field/dau-thang");
        Assert.Contains("Đầu tháng 2", card);
        Assert.Contains("Hàng chuyển sang từ tháng 1", card);
        Assert.Contains("180", card);
        Assert.Contains("Vào Hôm nay", card);
        Assert.Equal(HttpStatusCode.OK, (await c.GetAsync("/field")).StatusCode);
        Assert.NotNull(await app.Db(db => db.SessionAcks.SingleOrDefaultAsync(a => a.RepId == rep.Id)));
    }

    [Fact]
    public async Task BR175_rep_who_never_opened_month_card_can_still_save_visit_and_receipt()
    {
        var (rep, p) = await RepWithStockAsync(Y, 3, qty: 100);
        var outlet = await app.NewOutletAtAsync(rep.Id, consent: true);
        using var _ = app.Clock.Freeze(Vn(Y, 3, 2, 9));
        await app.EnsureAsync();
        var saved = await app.SaveVisitAsync(rep, M4Data.Sold(outlet, await app.VisitPhotoAsync(rep.Id, app.Clock.UtcNow), (p, 10)));
        Assert.True(saved.Outcome != SaveOutcome.Rejected, saved.Error);
        await app.ReceiveAsync(rep, (p, 50));
        // Gửi một phiếu nhận từ hàng đợi (BR-185) như outbox.js
        var c = await app.ClientAsync(rep.UserName!);
        var api = new FieldApiClient(c, await TestHttp.TokenAsync(c, "/field/lich-su"));
        var d = await app.NewDistributorAsync(rep.BranchId);
        var body = new
        {
            clientId = Guid.NewGuid(), distributorId = d, warehouseId = await app.MainWarehouseAsync(d), photoId = await app.NewPhotoAsync(rep.Id),
            lines = new[] { new { productId = p, quantity = 20 } }, deviceId = "may-a", queued = true, label = "Nhận hàng",
        };
        var sync = await api.PostJsonAsync("/field/api/receipts", body);
        Assert.True(sync.IsSuccessStatusCode, await sync.Content.ReadAsStringAsync());
        Assert.Equal(100 - 10 + 50 + 20, (await app.OnHandAsync(rep.Id))[p]);
        Assert.False(await app.Db(db => db.SessionAcks.AnyAsync(a => a.RepId == rep.Id)));
    }

    [Fact]
    public async Task BR175_card_not_shown_when_already_seen_or_for_rep_who_started_this_month()
    {
        var (rep, _) = await RepWithStockAsync(Y, 10);
        await app.AddSessionAsync(Y, 11, SessionStatus.Preparing, publishedAtUtc: Vn(Y, 10, 25));
        using var _ = app.Clock.Freeze(Vn(Y, 10, 30, 8));
        var c = await app.ClientAsync(rep.UserName!);
        Assert.Equal(HttpStatusCode.Redirect, (await c.GetAsync("/field")).StatusCode);
        await c.GetStringAsync("/field/dau-thang");
        Assert.Equal(HttpStatusCode.OK, (await c.GetAsync("/field")).StatusCode); // phiên tháng 11 chưa chạy, tháng 10 đã xem

        var fresh = await app.NewRepAsync();
        await app.Db(db => db.Users.Where(u => u.Id == fresh.Id).ExecuteUpdateAsync(x => x.SetProperty(u => u.StartDate, new DateOnly(Y, 10, 10))));
        await app.InsertReceiptAsync(fresh, new DateOnly(Y, 10, 12), (await app.NewProductAsync()).Id, qty: 30);
        Assert.Equal(HttpStatusCode.OK, (await (await app.ClientAsync(fresh.UserName!)).GetAsync("/field")).StatusCode);
    }

    [Fact]
    public async Task BR175_carried_over_label_provisional_vs_counted()
    {
        var sc = await StockScenario.CreateAsync(app, Y, 5);
        await sc.SettleAsync();
        using (app.Clock.Freeze(Vn(Y, 6, 2, 8)))
        {
            var card = await HtmlAsync(await app.ClientAsync(sc.Rep.UserName!), "/field/dau-thang");
            Assert.Contains("Tạm tính, chờ kiểm kê", card);
            Assert.Contains("178", card);
        }
        Assert.Null(await sc.CloseAsync());
        using (app.Clock.Freeze(Vn(Y, 6, 4, 8)))
        {
            var card = await HtmlAsync(await app.ClientAsync(sc.Rep.UserName!), "/field/dau-thang");
            Assert.Contains("Theo kiểm kê 31/05", card);
            Assert.DoesNotContain("Tạm tính", card);
        }
    }

    [Fact]
    public async Task BR81_mandatory_announcement_shown_before_month_card()
    {
        var branch = await app.NewBranchAsync();
        var rep = await app.NewRepAsync(branch);
        var p = (await app.NewProductAsync()).Id;
        await app.InsertReceiptAsync(rep, new DateOnly(Y, 6, 20), p, qty: 60);
        using var _ = app.Clock.Freeze(Vn(Y, 7, 1, 7));
        var id = await app.NewAnnouncementAsync("Lịch giao hàng Tết " + TestData.Unique(), branchIds: [branch], requireAck: true, publishedAtUtc: Vn(Y, 6, 30));
        var c = await app.ClientAsync(rep.UserName!);
        var r = await c.GetAsync("/field");
        Assert.Equal("/field/thong-bao/bat-buoc", r.Headers.Location!.OriginalString);
        const string required = "/field/thong-bao/bat-buoc";
        await c.PostAsync(required, new FormUrlEncodedContent(new Dictionary<string, string> { ["id"] = id.ToString(), ["__RequestVerificationToken"] = await TestHttp.TokenAsync(c, required) }));
        r = await c.GetAsync("/field");
        Assert.Equal("/field/dau-thang", r.Headers.Location!.OriginalString);
    }

    [Fact]
    public async Task BR50_month_card_only_own_numbers()
    {
        var mine = await RepWithStockAsync(Y, 8, 70, "Hàng của tôi " + TestData.Unique());
        var other = await RepWithStockAsync(Y, 8, 990, "Hàng người khác " + TestData.Unique());
        var o = await app.NewOutletAtAsync(other.Rep.Id);
        await app.InsertVisitAsync(other.Rep.Id, o, lines: [(other.Product, 444)], visitedAtUtc: Vn(Y, 7, 25));
        using var _ = app.Clock.Freeze(Vn(Y, 8, 3, 8));
        var card = await HtmlAsync(await app.ClientAsync(mine.Rep.UserName!), "/field/dau-thang");
        Assert.Contains("Hàng của tôi", card);
        Assert.DoesNotContain("Hàng người khác", card);
        // Chỉ dò chữ nhìn thấy: mã chống giả mạo trong trang là chuỗi ngẫu nhiên, có thể chứa "444"
        Assert.DoesNotMatch(@"\b(990|444)\b", M6.UiTextTests.VisibleText(card));
        Assert.Contains("Đã bán</span><b class=\"num\">0 bao", card);
    }
}
