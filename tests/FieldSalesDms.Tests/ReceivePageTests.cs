using System.Net;
using System.Text.RegularExpressions;
using FieldSalesDms.Web.Data;
using FieldSalesDms.Web.Domain;
using FieldSalesDms.Web.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace FieldSalesDms.Tests;

[Collection(nameof(AppCollection))]
public class ReceivePageTests(AppFixture app)
{
    private const string Url = "/field/hang/nhap-hang";

    /// <summary>Phân hiệu riêng để danh sách nhà phân phối chỉ có của test này.</summary>
    private async Task<(AppUser Rep, HttpClient Client, int Dist, int Wh, Product ProdA)> Setup()
    {
        var branch = await app.NewBranchAsync();
        var rep = await app.NewRepAsync(branch);
        var d = await app.NewDistributorAsync(branch, name: "NPP Hoàng Long " + TestData.Unique());
        return (rep, await app.ClientAsync(rep.UserName!), d, await app.MainWarehouseAsync(d), await app.NewProductAsync("Sản phẩm A"));
    }

    private static int BranchOf(AppUser rep) => rep.BranchId!.Value;

    private static Dictionary<string, string> Form(Guid client, int dist, int wh, Guid? photo, params (int Product, int Qty)[] lines)
    {
        var f = new Dictionary<string, string> { ["ClientId"] = client.ToString(), ["DistributorId"] = dist.ToString(), ["WarehouseId"] = wh.ToString() };
        if (photo is { } p) f["PhotoId"] = p.ToString();
        for (var i = 0; i < lines.Length; i++) (f[$"Lines[{i}].ProductId"], f[$"Lines[{i}].Quantity"]) = (lines[i].Product.ToString(), lines[i].Qty.ToString());
        return f;
    }

    private static async Task<HttpResponseMessage> Post(HttpClient c, string url, Dictionary<string, string> form)
    {
        form["__RequestVerificationToken"] = await TestHttp.TokenAsync(c, Url);
        return await c.PostAsync(url, new FormUrlEncodedContent(form));
    }

    private async Task<int> OnHand(Guid rep, int product)
    {
        using var scope = app.Factory.Services.CreateScope();
        return await scope.ServiceProvider.GetRequiredService<StockService>().GetOnHandAsync(rep, product);
    }

    [Fact]
    public async Task F12_page_renders_active_distributors_and_quantity_chips()
    {
        var (rep, c, d, wh, _) = await Setup();
        var branch = BranchOf(rep);
        var suspendedName = "NPP Tạm dừng " + TestData.Unique();
        await app.NewDistributorAsync(branch, DistributorStatus.Suspended, name: suspendedName);

        var step1 = await c.GetStringAsync(Url);
        Assert.Contains("NPP Hoàng Long", step1);
        Assert.Contains("Kho chính", step1);
        Assert.DoesNotContain(suspendedName, step1);
        Assert.Contains("data-geo-reload", step1);
        Assert.Contains("name=\"GoiY\" value=\"true\"", await c.GetStringAsync(Url + "?goi-y=1"));

        var step2 = await (await Post(c, Url + "?handler=Photo", Form(Guid.NewGuid(), d, wh, null))).Content.ReadAsStringAsync();
        Assert.Contains("capture=\"environment\"", step2);
        Assert.Contains("Chụp phiếu xuất của nhà phân phối", step2);

        var photo = await TestHttp.PhotoIdAsync(await TestHttp.UploadPhotoAsync(c, TestImages.Jpeg(1600, 1200)));
        var step3 = await (await Post(c, Url + "?handler=Lines", Form(Guid.NewGuid(), d, wh, photo))).Content.ReadAsStringAsync();
        foreach (var chip in new[] { "+5", "+10", "+20", "+50" }) Assert.Contains($">{chip}<", step3);
        Assert.Contains("Sản phẩm A", step3);
        foreach (var html in new[] { step1, step2, step3 })
        {
            Assert.DoesNotContain("leaflet", html, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("chart", html, StringComparison.OrdinalIgnoreCase);
        }
    }

    [Fact]
    public async Task BR22_F12_steps_cannot_be_skipped()
    {
        var (_, c, d, _, _) = await Setup();
        var noWarehouse = await (await Post(c, Url + "?handler=Photo", new() { ["ClientId"] = Guid.NewGuid().ToString(), ["DistributorId"] = d.ToString() })).Content.ReadAsStringAsync();
        Assert.Contains(StockService.NoWarehouse, noWarehouse);
        Assert.DoesNotContain("capture=\"environment\"", noWarehouse);

        var otherWh = await app.MainWarehouseAsync(await app.NewDistributorAsync());
        var noPhoto = await (await Post(c, Url + "?handler=Lines", Form(Guid.NewGuid(), d, otherWh, Guid.NewGuid()))).Content.ReadAsStringAsync();
        Assert.Contains(StockService.NoWarehouse, noPhoto);
    }

    [Fact]
    public async Task BR22_F12_post_without_photo_shows_error_and_keeps_input()
    {
        var (_, c, d, wh, prodA) = await Setup();
        var r = await Post(c, Url, Form(Guid.NewGuid(), d, wh, null, (prodA.Id, 137)));
        Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        var html = await r.Content.ReadAsStringAsync();
        Assert.Contains("Chưa chụp ảnh phiếu xuất của nhà phân phối.", html);
        Assert.Contains("value=\"137\"", html);
    }

    [Fact]
    public async Task BR22_F12_post_saves_receipt_and_redirects_to_on_hand()
    {
        var (rep, c, d, wh, prodA) = await Setup();
        var photo = await TestHttp.PhotoIdAsync(await TestHttp.UploadPhotoAsync(c, TestImages.Jpeg(1600, 1200)));
        var r = await Post(c, Url, Form(Guid.NewGuid(), d, wh, photo, (prodA.Id, 100)));
        Assert.Equal(HttpStatusCode.SeeOther, r.StatusCode);
        Assert.StartsWith("/field/hang?vua-nhan=", r.Headers.Location!.OriginalString);
        Assert.Equal(100, await OnHand(rep.Id, prodA.Id));
    }

    [Fact]
    public async Task BR199_F12_double_submit_creates_one_receipt()
    {
        var (rep, c, d, wh, prodA) = await Setup();
        var photo = await TestHttp.PhotoIdAsync(await TestHttp.UploadPhotoAsync(c, TestImages.Jpeg(1600, 1200)));
        var client = Guid.NewGuid();
        var first = await Post(c, Url, Form(client, d, wh, photo, (prodA.Id, 100)));
        var second = await Post(c, Url, Form(client, d, wh, photo, (prodA.Id, 100)));
        Assert.Equal(HttpStatusCode.SeeOther, second.StatusCode);
        Assert.Equal(first.Headers.Location, second.Headers.Location);
        using var scope = app.Factory.Services.CreateScope();
        Assert.Equal(1, await scope.ServiceProvider.GetRequiredService<AppDbContext>().StockReceipts.CountAsync(x => x.RepId == rep.Id));
        Assert.Equal(100, await OnHand(rep.Id, prodA.Id));
    }

    [Fact]
    public async Task BR22_F12_preselects_last_distributor()
    {
        var (rep, c, d1, _, prodA) = await Setup();
        var branch = BranchOf(rep);
        var d2 = await app.NewDistributorAsync(branch);
        var wh2 = await app.MainWarehouseAsync(d2);
        Assert.DoesNotMatch(new Regex("name=\"DistributorId\" value=\"\\d+\" checked"), await c.GetStringAsync(Url)); // chưa có lần trước, không có vị trí: không chọn sẵn
        var photo = await TestHttp.PhotoIdAsync(await TestHttp.UploadPhotoAsync(c, TestImages.Jpeg(1600, 1200)));
        Assert.Equal(HttpStatusCode.SeeOther, (await Post(c, Url, Form(Guid.NewGuid(), d2, wh2, photo, (prodA.Id, 10)))).StatusCode);

        var html = await c.GetStringAsync(Url);
        Assert.Matches(new Regex($"name=\"DistributorId\" value=\"{d2}\" checked"), html);
        Assert.Matches(new Regex($"name=\"WarehouseId\" value=\"{wh2}\" checked"), html);
        Assert.DoesNotMatch(new Regex($"name=\"DistributorId\" value=\"{d1}\" checked"), html);
    }

    [Fact]
    public async Task BR194_F12_gps_preselects_nearest_distributor()
    {
        var branch = await app.NewBranchAsync();
        var rep = await app.NewRepAsync(branch);
        var far = await app.NewDistributorAsync(branch, lat: 21.90, lng: 106.80);
        var near = await app.NewDistributorAsync(branch, lat: 21.85, lng: 106.75);
        var c = await app.ClientAsync(rep.UserName!);
        var html = await c.GetStringAsync(Url + "?lat=21.85036&lng=106.75");
        Assert.Matches(new Regex($"name=\"DistributorId\" value=\"{near}\" checked"), html);
        Assert.DoesNotMatch(new Regex($"name=\"DistributorId\" value=\"{far}\" checked"), html);
        Assert.Contains("cách 40 m", html);
        Assert.DoesNotContain("data-geo-reload", html); // đã có vị trí thì không mở lại trang
    }

    [Fact]
    public async Task BR55_office_user_cannot_open_F12()
    {
        var c = await app.ClientAsync("0912000002");
        var r = await c.GetAsync(Url);
        Assert.Equal(HttpStatusCode.Redirect, r.StatusCode);
        Assert.StartsWith("/account/access-denied", r.Headers.Location!.PathAndQuery);
    }
}
