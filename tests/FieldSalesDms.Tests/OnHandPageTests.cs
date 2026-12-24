using FieldSalesDms.Web.Data;
using FieldSalesDms.Web.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace FieldSalesDms.Tests;

[Collection(nameof(AppCollection))]
public class OnHandPageTests(AppFixture app)
{
    private const string Url = "/field/hang";

    private async Task SetCheck(int receiptId, ReceiptCheckStatus status, string? note)
    {
        using var scope = app.Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        await db.StockReceipts.Where(r => r.Id == receiptId).ExecuteUpdateAsync(u => u.SetProperty(r => r.CheckStatus, status).SetProperty(r => r.CheckNote, note));
    }

    [Fact]
    public async Task F6_menu_link_points_to_real_page()
    {
        var rep = await app.NewRepAsync();
        var html = await (await app.ClientAsync(rep.UserName!)).GetStringAsync("/field");
        Assert.Contains("href=\"/field/hang\"", html);
        Assert.DoesNotContain("href=\"/field/s/hang\"", html);
    }

    [Fact]
    public async Task BR21_F6_shows_total_and_per_product_on_hand()
    {
        var rep = await app.NewRepAsync();
        var (prodA, prodB) = (await app.NewProductAsync("Sản phẩm A"), await app.NewProductAsync("Sản phẩm B"));
        var id = await app.ReceiveAsync(rep, (prodA.Id, 100), (prodB.Id, 50));
        var c = await app.ClientAsync(rep.UserName!);
        var html = await c.GetStringAsync(Url);
        Assert.Matches("class=\"f-total\"[^>]*>.*?<b[^>]*>150</b>", html.Replace("\n", " "));
        Assert.Contains("Sản phẩm A", html);
        Assert.Contains(">100<", html);
        Assert.Contains("Nhận hàng", html);
        Assert.Contains("href=\"/field/hang/nhap-hang\"", html);

        var just = await c.GetStringAsync($"{Url}?vua-nhan={id}");
        Assert.Contains("Đã lưu phiếu nhận, cộng thêm 150 bao", just);
    }

    [Fact]
    public async Task BR24_F6_shows_receipt_check_status_and_note()
    {
        var rep = await app.NewRepAsync();
        var prodA = await app.NewProductAsync("Sản phẩm A");
        var pending = await app.ReceiveAsync(rep, (prodA.Id, 10));
        var bad = await app.ReceiveAsync(rep, (prodA.Id, 20));
        await SetCheck(bad, ReceiptCheckStatus.NeedsSupplement, "Ảnh mờ");
        var html = await (await app.ClientAsync(rep.UserName!)).GetStringAsync(Url);
        Assert.Contains("Cần bổ sung", html);
        Assert.Contains("Ảnh mờ", html);
        Assert.Contains("Chờ kiểm tra", html);
        Assert.Contains("+20", html);
        _ = pending;
    }

    [Fact]
    public async Task BR50_F6_does_not_show_other_rep_receipts()
    {
        var (repA, repB) = (await app.NewRepAsync(), await app.NewRepAsync());
        var prodA = await app.NewProductAsync("Sản phẩm A");
        var name = "NPP Thành Đạt " + TestData.Unique();
        await app.ReceiveAtAsync(repB, await app.NewDistributorAsync(name: name), (prodA.Id, 30));
        await app.ReceiveAsync(repA, (prodA.Id, 10));
        var html = await (await app.ClientAsync(repA.UserName!)).GetStringAsync(Url);
        Assert.DoesNotContain(name, html);
        // Mở phiếu của người khác bằng tham số cũng không hiện gì
        var other = await app.ReceiveAtAsync(repB, null, (prodA.Id, 77));
        Assert.DoesNotContain("cộng thêm 77 bao", await (await app.ClientAsync(repA.UserName!)).GetStringAsync($"{Url}?vua-nhan={other}"));
    }

    [Fact]
    public async Task BR211_F6_explains_when_no_sales_data()
    {
        var rep = await app.NewRepAsync();
        var html = await (await app.ClientAsync(rep.UserName!)).GetStringAsync(Url);
        Assert.Contains("Chưa đủ số bán để gợi ý", html);
        Assert.Contains("Chưa có hàng trên tay", html);
    }

    [Fact]
    public async Task BR55_office_user_cannot_open_F6()
    {
        var r = await (await app.ClientAsync("0912000001")).GetAsync(Url);
        Assert.NotEqual(System.Net.HttpStatusCode.OK, r.StatusCode);
    }
}
