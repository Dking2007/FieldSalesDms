using FieldSalesDms.Tests.M4;
using FieldSalesDms.Web.Data;
using FieldSalesDms.Web.Domain;
using FieldSalesDms.Web.Services;
using Microsoft.EntityFrameworkCore;

namespace FieldSalesDms.Tests.M5;

/// <summary>Bản nháp thông báo phần mềm tự soạn khi đổi giá (BR-83) và khi kích hoạt sản phẩm mới (BR-84).</summary>
[Collection(nameof(AppCollection))]
public class AnnouncementDraftTests(AppFixture app)
{
    private Task<List<Announcement>> NoticesOf(int productId) => app.Db(db => db.Announcements.Where(a => a.ProductId == productId).OrderBy(a => a.Id).ToListAsync());

    private Task SetPriceAsync(int productId, decimal price) => app.Db(async db =>
    {
        (await db.Products.SingleAsync(p => p.Id == productId)).Price = price;
        return await db.SaveChangesAsync();
    });

    [Fact]
    public void BR83_price_text_uses_vietnamese_thousands()
    {
        var a = AnnouncementDrafts.PriceChange(new Product { Id = 1, Name = "Sản phẩm F", Unit = "bao" }, 15_000, 15_500, new(2027, 1, 1));
        Assert.Equal("Sản phẩm F tăng 500đ từ 01/01", a.Title);
        Assert.Contains("15.500đ", a.Body);
        Assert.Contains("15.000đ", a.Body);
        Assert.True(a.IsAutoDraft);
        Assert.Equal((AnnouncementStatus.Draft, AnnouncementType.PriceChange, false), (a.Status, a.Type, a.RequireAck));
        Assert.StartsWith("Sản phẩm F giảm 1.000đ", AnnouncementDrafts.PriceChange(new Product { Name = "Sản phẩm F" }, 15_000, 14_000, new(2027, 1, 1)).Title);
    }

    [Fact]
    public async Task BR83_price_change_creates_one_price_change_draft()
    {
        var p = await app.NewProductAsync("Sản phẩm E " + TestData.Unique(), price: 15_000);
        await SetPriceAsync(p.Id, 15_500);
        var drafts = await NoticesOf(p.Id);
        var d = Assert.Single(drafts);
        Assert.Equal((AnnouncementType.PriceChange, AnnouncementStatus.Draft, true), (d.Type, d.Status, d.IsAutoDraft));
        Assert.Contains("15.500đ", d.Body);
        Assert.Contains("15.000đ", d.Body);

        await SetPriceAsync(p.Id, 16_000);
        d = Assert.Single(await NoticesOf(p.Id));
        Assert.Contains("16.000đ", d.Body);
        Assert.Contains("15.000đ", d.Body); // giá cũ vẫn là giá trước khi soạn nháp
    }

    [Fact]
    public async Task BR83_published_price_notice_is_not_overwritten()
    {
        var p = await app.NewProductAsync("Vina " + TestData.Unique(), price: 15_000);
        await SetPriceAsync(p.Id, 15_500);
        var first = Assert.Single(await NoticesOf(p.Id));
        await app.Db(db => db.Announcements.Where(a => a.Id == first.Id).ExecuteUpdateAsync(x => x.SetProperty(a => a.Status, AnnouncementStatus.Published)));
        await SetPriceAsync(p.Id, 16_000);
        var all = await NoticesOf(p.Id);
        Assert.Equal(2, all.Count);
        Assert.DoesNotContain("16.000đ", all[0].Body);
        Assert.Contains("16.000đ", all[1].Body);
    }

    [Fact]
    public async Task BR84_activating_new_product_creates_new_product_draft_once()
    {
        var p = await app.NewProductAsync("Sản phẩm B " + TestData.Unique(), price: 12_000, launchDate: new(2026, 12, 20));
        var d = Assert.Single(await NoticesOf(p.Id));
        Assert.Equal((AnnouncementType.NewProduct, AnnouncementStatus.Draft, true), (d.Type, d.Status, d.IsAutoDraft));
        Assert.Contains(p.Name, d.Title);
        Assert.Contains("12.000đ", d.Body);

        await app.Db(async db =>
        {
            (await db.Products.SingleAsync(x => x.Id == p.Id)).Description = "Điếu nhỏ, vị nhẹ";
            return await db.SaveChangesAsync();
        });
        Assert.Single(await NoticesOf(p.Id));
    }

    [Fact]
    public async Task BR84_setting_launch_date_later_creates_draft()
    {
        var p = await app.NewProductAsync("Sản phẩm A " + TestData.Unique(), price: 14_000);
        Assert.Empty(await NoticesOf(p.Id));
        await app.Db(async db =>
        {
            (await db.Products.SingleAsync(x => x.Id == p.Id)).LaunchDate = new(2026, 12, 1);
            return await db.SaveChangesAsync();
        });
        Assert.Equal(AnnouncementType.NewProduct, Assert.Single(await NoticesOf(p.Id)).Type);
    }

    [Fact]
    public async Task BR61_auto_draft_is_audited()
    {
        var p = await app.NewProductAsync("Mẫu " + TestData.Unique(), price: 10_000, launchDate: new(2026, 12, 1));
        var d = Assert.Single(await NoticesOf(p.Id));
        var logs = await app.Db(db => db.AuditLogs.Where(l => l.Entity == nameof(Announcement) && l.Action == AuditAction.Insert && l.Key == d.Title).ToListAsync());
        Assert.Single(logs);
    }
}
