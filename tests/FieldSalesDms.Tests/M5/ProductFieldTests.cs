using System.Net;
using FieldSalesDms.Tests.M4;
using FieldSalesDms.Web.Domain;
using FieldSalesDms.Web.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using static FieldSalesDms.Tests.M4.M4Data;

namespace FieldSalesDms.Tests.M5;

/// <summary>Sản phẩm mới phía chuyên viên: nhãn MỚI (BR-84), F11, phản hồi chỉ cho sản phẩm MỚI chưa bán (BR-86).</summary>
[Collection(nameof(AppCollection))]
public class ProductFieldTests(AppFixture app)
{
    [Fact]
    public void BR84_product_is_new_from_launch_day_until_day_89()
    {
        var p = new Product { LaunchDate = new(2026, 11, 15), Status = ProductStatus.New };
        Assert.True(ProductRules.IsNew(p, new(2026, 11, 15), 90));
        Assert.True(ProductRules.IsNew(p, new(2027, 2, 12), 90));
        Assert.Equal(1, ProductRules.DaysLeftAsNew(p, new(2027, 2, 12), 90));
        Assert.False(ProductRules.IsNew(p, new(2027, 2, 13), 90));
        Assert.Null(ProductRules.DaysLeftAsNew(p, new(2027, 2, 13), 90));
        Assert.False(ProductRules.IsNew(p, new(2026, 11, 14), 90)); // chưa ra mắt
        Assert.False(ProductRules.IsNew(new Product { LaunchDate = new(2026, 12, 20), Status = ProductStatus.Draft }, new(2026, 12, 16), 90));
        Assert.False(ProductRules.IsNew(new Product { Status = ProductStatus.New }, new(2026, 12, 16), 90)); // không có ngày ra mắt
        Assert.False(ProductRules.IsNew(new Product { LaunchDate = new(2026, 12, 1), Status = ProductStatus.Discontinued }, new(2026, 12, 16), 90));
        // Trạng thái lưu còn "Sắp ra mắt" nhưng đã tới ngày ra mắt: vẫn MỚI (không có job đổi trạng thái sản phẩm)
        Assert.True(ProductRules.IsNew(new Product { LaunchDate = new(2026, 12, 10), Status = ProductStatus.Draft }, new(2026, 12, 16), 90));
    }

    private async Task<IReadOnlyList<FieldProduct>> ListAsync(DateOnly today)
    {
        using var scope = app.Factory.Services.CreateScope();
        return await scope.ServiceProvider.GetRequiredService<ProductService>().ListForFieldAsync(today);
    }

    [Fact]
    public async Task BR84_field_list_puts_new_products_first_and_hides_draft()
    {
        var u = TestData.Unique();
        var old = await app.NewProductAsync("A Cũ " + u);
        var newer = await app.NewProductAsync("Z Mới hơn " + u, launchDate: Today.AddDays(-2));
        var newest = await app.NewProductAsync("Y Mới nhất " + u, launchDate: Today);
        var soon = await app.NewProductAsync("Sắp ra " + u, launchDate: Today.AddDays(5), status: ProductStatus.Draft);
        var stopped = await app.NewProductAsync("Ngừng " + u, status: ProductStatus.Discontinued);
        var list = (await ListAsync(Today)).Where(p => p.Name.EndsWith(u)).ToList();
        Assert.Equal([newest.Id, newer.Id, old.Id], list.Select(p => p.Id));
        Assert.True(list[0].IsNew);
        Assert.Equal(90, list[0].DaysLeftAsNew);
        Assert.False(list[2].IsNew);
        Assert.DoesNotContain(list, p => p.Id == soon.Id || p.Id == stopped.Id);
    }

    [Fact]
    public async Task BR86_feedback_saved_only_for_new_product_not_bought()
    {
        var rep = await app.NewRepAsync();
        var outlet = await app.NewOutletAtAsync(rep.Id);
        var prodB = await app.NewProductAsync("Sản phẩm B " + TestData.Unique(), launchDate: Today.AddDays(-10));
        var prodA = await app.NewProductAsync("Sản phẩm A " + TestData.Unique(), launchDate: Today.AddDays(-20));
        var old = await app.NewProductAsync("Sản phẩm E " + TestData.Unique());
        await app.ReceiveAsync(rep, prodB.Id, 20);
        using var _ = app.Clock.Freeze(Now);
        var input = Sold(outlet, await app.VisitPhotoAsync(rep.Id), (prodB.Id, 5)) with
        {
            Feedback = [new(prodB.Id, ProductFeedback.Interested), new(prodA.Id, ProductFeedback.TooExpensive), new(old.Id, ProductFeedback.NoDemand)],
        };
        var r = await app.SaveVisitAsync(rep, input);
        Assert.Equal(SaveOutcome.Created, r.Outcome);
        var fb = Assert.Single(await app.Db(db => db.VisitFeedback.Where(f => f.VisitId == r.VisitId).ToListAsync()));
        Assert.Equal((prodA.Id, ProductFeedback.TooExpensive), (fb.ProductId, fb.Feedback));
    }

    [Fact]
    public async Task BR86_f3_shows_feedback_chips_only_for_new_products()
    {
        var rep = await app.NewRepAsync();
        var outlet = await app.NewOutletAtAsync(rep.Id);
        var fresh = await app.NewProductAsync("Mới Toanh " + TestData.Unique(), launchDate: Today.AddDays(-3));
        var expired = await app.NewProductAsync("Hết Mới " + TestData.Unique(), launchDate: Today.AddDays(-120), status: ProductStatus.New); // trạng thái lưu đã cũ
        using var _ = app.Clock.Freeze(Now);
        var html = await (await app.ClientAsync(rep.UserName!)).GetStringAsync($"/field/phieu-don/{outlet}");
        Assert.Contains($"data-fb=\"{fresh.Id}\"", html);
        Assert.DoesNotContain($"data-fb=\"{expired.Id}\"", html);
        Assert.Contains("Quan tâm, chưa lấy", html);
    }

    [Fact]
    public async Task F11_rep_sees_new_label_and_selling_points()
    {
        var name = "Sản phẩm B " + TestData.Unique();
        var p = await app.NewProductAsync(name, price: 12_000, launchDate: Today.AddDays(-1));
        await app.Db(db => db.Products.Where(x => x.Id == p.Id).ExecuteUpdateAsync(x => x.SetProperty(y => y.SellingPoints, "Điếu nhỏ, vị nhẹ")));
        var rep = await app.NewRepAsync();
        using var _ = app.Clock.Freeze(Now);
        var c = await app.ClientAsync(rep.UserName!);
        var r = await c.GetAsync("/field/san-pham");
        Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        var html = await r.Content.ReadAsStringAsync();
        Assert.Contains(name, html);
        Assert.Contains("MỚI", html);
        Assert.Contains("Điếu nhỏ, vị nhẹ", html);
        Assert.Contains("12.000đ", html);
        Assert.Contains("còn 89 ngày", html);
        Assert.DoesNotContain(">New<", html);
        Assert.DoesNotContain("leaflet", html, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("href=\"/field/san-pham\"", await c.GetStringAsync("/field/toi"));
    }

    [Fact]
    public async Task F11_office_user_is_refused()
    {
        var r = await (await app.ClientAsync("0912000006")).GetAsync("/field/san-pham");
        Assert.StartsWith("/account/access-denied", r.Headers.Location!.PathAndQuery);
    }
}
