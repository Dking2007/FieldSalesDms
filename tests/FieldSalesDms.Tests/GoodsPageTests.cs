using System.Net;
using System.Text.RegularExpressions;
using FieldSalesDms.Web.Data;
using FieldSalesDms.Web.Domain;
using FieldSalesDms.Web.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace FieldSalesDms.Tests;

[Collection(nameof(AppCollection))]
public class GoodsPageTests(AppFixture app)
{
    private const string Url = "/admin/hang-hoa";
    private const string AdminPhone = "0912000001", AnalystPhone = "0912000003";

    private async Task<IReadOnlyList<FlowRow>> Flow(Guid userId, string role, DateOnly from, DateOnly to, int? branch = null)
    {
        await using var scope = app.ScopeAs(userId, role);
        var sp = scope.ServiceProvider;
        return await sp.GetRequiredService<StockService>().GetFlowAsync(await sp.GetRequiredService<ScopeService>().CurrentAsync(), from, to, branch);
    }

    private async Task AddAdjustment(Guid repId, int productId, int qty, DateTime atUtc)
    {
        using var scope = app.Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var a = new StockAdjustment
        {
            ClientId = Guid.NewGuid(), RepId = repId, AdjustedAtUtc = atUtc, BusinessDate = DateOnly.FromDateTime(atUtc.AddHours(7)), Reason = AdjustmentReason.CountCorrection,
            Note = "Đếm thiếu", CreatedById = await app.UserIdAsync(AnalystPhone),
        };
        a.Lines.Add(new StockAdjustmentLine { ProductId = productId, Quantity = qty });
        db.StockAdjustments.Add(a);
        await db.SaveChangesAsync();
    }

    [Fact]
    public async Task BR21_flow_row_balances_opening_plus_received_minus_sold_plus_adjusted()
    {
        var rep = await app.NewRepAsync();
        var prodA = await app.NewProductAsync("Sản phẩm A");
        using (app.Clock.Freeze(new DateTime(2026, 12, 14, 3, 0, 0, DateTimeKind.Utc))) await app.ReceiveAsync(rep, (prodA.Id, 60));
        using (app.Clock.Freeze(new DateTime(2026, 12, 15, 2, 0, 0, DateTimeKind.Utc))) await app.ReceiveAsync(rep, (prodA.Id, 100));
        await AddAdjustment(rep.Id, prodA.Id, -5, new DateTime(2026, 12, 15, 4, 0, 0, DateTimeKind.Utc));

        var day = new DateOnly(2026, 12, 15);
        var row = Assert.Single(await Flow(await app.UserIdAsync(AdminPhone), AppRoles.Admin, day, day), r => r.RepId == rep.Id);
        Assert.Equal((prodA.Id, 60, 100, 0, -5, 155), (row.ProductId, row.Opening, row.Received, row.Sold, row.Adjusted, row.Current));
        Assert.Equal(rep.FullName, row.RepName);
        using var scope = app.Factory.Services.CreateScope();
        Assert.Equal(row.Current, (await scope.ServiceProvider.GetRequiredService<StockService>().GetOnHandAsync(rep.Id))[prodA.Id]);

        var before = Assert.Single(await Flow(await app.UserIdAsync(AdminPhone), AppRoles.Admin, day.AddDays(-1), day.AddDays(-1)), r => r.RepId == rep.Id);
        Assert.Equal((0, 60, 0, 60), (before.Opening, before.Received, before.Adjusted, before.Current));
    }

    [Fact]
    public async Task BR23_new_receipt_shows_in_admin_feed()
    {
        var rep = await app.NewRepAsync();
        var id = await app.ReceiveAsync(rep, ((await app.NewProductAsync("Sản phẩm A")).Id, 100));
        var c = await app.ClientAsync(AdminPhone);
        var feed = await c.GetStringAsync($"{Url}?handler=Feed&after=0");
        Assert.Contains(rep.FullName, feed);
        Assert.Contains("100 bao", feed);
        Assert.Contains($"after={id}", feed);
        Assert.DoesNotContain(rep.FullName, await c.GetStringAsync($"{Url}?handler=Feed&after={id}"));

        var page = await c.GetStringAsync(Url);
        Assert.Contains("hx-trigger=\"every 15s\"", page);
        Assert.Contains(rep.FullName, page);
    }

    [Fact]
    public async Task BR51_flow_opens_on_assigned_branch_and_other_branch_is_selectable()
    {
        var (branchA, branchB) = (await app.NewBranchAsync(), await app.NewBranchAsync());
        var (repA, repB) = (await app.NewRepAsync(branchA), await app.NewRepAsync(branchB));
        var prodA = await app.NewProductAsync("Sản phẩm A");
        await app.ReceiveAsync(repA, (prodA.Id, 10));
        await app.ReceiveAsync(repB, (prodA.Id, 20));
        var sup = await app.NewSupervisorAsync(branchA);
        var c = await app.ClientAsync(sup.UserName!);
        foreach (var tab in new[] { "luong-hang", "tren-tay" })
        {
            var html = await c.GetStringAsync($"{Url}?tab={tab}");
            Assert.Contains(repA.FullName, html);
            Assert.DoesNotContain(repB.FullName, html);
        }
        Assert.DoesNotContain(repB.FullName, await c.GetStringAsync($"{Url}?handler=Feed&after=0"));
        Assert.Contains(repB.FullName, await c.GetStringAsync($"{Url}?phanHieu={branchB}"));
        Assert.Contains("Tất cả phân hiệu", await c.GetStringAsync(Url));
    }

    [Fact]
    public async Task Goods_menu_link_points_to_real_page()
    {
        // Chuỗi hàng là tab mở đầu của Hàng hóa (navigation.md mục 2)
        Assert.Contains($"href=\"{Url}/chuoi-hang\"", await (await app.ClientAsync(AdminPhone)).GetStringAsync("/admin"));
        Assert.Equal(HttpStatusCode.OK, (await (await app.ClientAsync(AnalystPhone)).GetAsync(Url)).StatusCode);
        var old = await (await app.ClientAsync(AdminPhone)).GetAsync($"{Url}?tab=chuoi-hang");
        Assert.Equal(($"{Url}/chuoi-hang", HttpStatusCode.Redirect), (old.Headers.Location!.OriginalString, old.StatusCode));
        var rep = await (await app.ClientAsync("0912000004")).GetAsync(Url);
        Assert.Equal(HttpStatusCode.Redirect, rep.StatusCode);
    }

    [Fact]
    public async Task M2_acceptance_receive_100_then_adjust_minus_5_shows_95_everywhere()
    {
        var branch = await app.NewBranchAsync();
        var rep = await app.NewRepAsync(branch);
        var d = await app.NewDistributorAsync(branch);
        var wh = await app.MainWarehouseAsync(d);
        var prodA = await app.NewProductAsync("Sản phẩm A " + TestData.Unique());

        // Chuyên viên nhận 100 bao qua phiếu nhận trên điện thoại
        var field = await app.ClientAsync(rep.UserName!);
        var photo = await TestHttp.PhotoIdAsync(await TestHttp.UploadPhotoAsync(field, TestImages.Jpeg(1600, 1200)));
        var token = await TestHttp.TokenAsync(field, "/field/hang/nhap-hang");
        var saved = await field.PostAsync("/field/hang/nhap-hang", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["ClientId"] = Guid.NewGuid().ToString(), ["DistributorId"] = d.ToString(), ["WarehouseId"] = wh.ToString(), ["PhotoId"] = photo.ToString(),
            ["Lines[0].ProductId"] = prodA.Id.ToString(), ["Lines[0].Quantity"] = "100", ["__RequestVerificationToken"] = token,
        }));
        Assert.Equal(HttpStatusCode.SeeOther, saved.StatusCode);

        // Trưởng phòng thấy trên bảng tin
        var admin = await app.ClientAsync(AdminPhone);
        var feed = await admin.GetStringAsync($"{Url}?handler=Feed&after=0&phanHieu={branch}");
        Assert.Contains(rep.FullName, feed);
        Assert.Contains("100 bao", feed);

        // Tổng hợp điều chỉnh −5
        var analyst = await app.ClientAsync(AnalystPhone);
        var t2 = await TestHttp.TokenAsync(analyst, "/admin/dieu-chinh-ton");
        var adj = await analyst.PostAsync("/admin/dieu-chinh-ton", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["ClientId"] = Guid.NewGuid().ToString(), ["RepId"] = rep.Id.ToString(), ["Reason"] = "CountCorrection", ["Note"] = "Đếm thiếu",
            ["Lines[0].ProductId"] = prodA.Id.ToString(), ["Lines[0].Quantity"] = "-5", ["__RequestVerificationToken"] = t2,
        }));
        Assert.Equal(HttpStatusCode.Redirect, adj.StatusCode);

        var flow = (await admin.GetStringAsync($"{Url}?phanHieu={branch}")).Replace("\n", " ");
        Assert.Matches(new Regex($"data-current=\"{rep.Id}:{prodA.Id}\"[^>]*>\\s*(<[^>]+>\\s*)*95<"), flow);
        // Sơ đồ luồng hàng cộng từ cùng các dòng của bảng (BR-222): nhận 100, điều chỉnh bớt 5, còn trên tay 95
        var diagram = WebUtility.HtmlDecode(flow);
        Assert.Contains("Nhận từ nhà phân phối 100 bao", diagram);
        Assert.Contains("Còn trên tay 95 bao", diagram);
        Assert.Contains("Điều chỉnh bớt 5 bao", diagram);
        var onHand = (await admin.GetStringAsync($"{Url}?tab=tren-tay&phanHieu={branch}")).Replace("\n", " ");
        Assert.Matches(new Regex($"data-current=\"{rep.Id}:{prodA.Id}\"[^>]*>\\s*(<[^>]+>\\s*)*95<"), onHand);
        Assert.Matches("class=\"f-total\"[^>]*>.*?<b[^>]*>95</b>", (await field.GetStringAsync("/field/hang")).Replace("\n", " "));
    }
}
