using System.Net;
using FieldSalesDms.Tests.M4;
using FieldSalesDms.Web.Domain;
using FieldSalesDms.Web.Services;
using Microsoft.EntityFrameworkCore;
using static FieldSalesDms.Tests.M4.M4Data;

namespace FieldSalesDms.Tests.M5;

/// <summary>Nghiệm thu M5 (roadmap): chạy qua HTTP như người dùng thật.</summary>
[Collection(nameof(AppCollection))]
public class M5AcceptanceTests(AppFixture app)
{
    private const string Required = "/field/thong-bao/bat-buoc";

    [Fact]
    public async Task M5_acceptance_required_notice_to_branch_A_blocks_only_branch_A_reps()
    {
        var a = await app.NewBranchAsync();
        var (repA1, repA2, repB) = (await app.NewRepAsync(a), await app.NewRepAsync(a), await app.NewRepAsync(await app.NewBranchAsync()));
        var title = "Nghiệm thu thông báo " + TestData.Unique();
        var id = await app.NewAnnouncementAsync(title, branchIds: [a], requireAck: true);

        foreach (var rep in new[] { repA1, repA2 })
        {
            var c = await app.ClientAsync(rep.UserName!);
            var r = await c.GetAsync("/field");
            Assert.Equal(HttpStatusCode.Redirect, r.StatusCode);
            Assert.Equal(Required, r.Headers.Location!.OriginalString);
            Assert.Contains(title, WebUtility.HtmlDecode(await c.GetStringAsync(Required)));
        }
        Assert.Equal(HttpStatusCode.OK, (await (await app.ClientAsync(repB.UserName!)).GetAsync("/field")).StatusCode);

        var ca = await app.ClientAsync(repA1.UserName!);
        var ack = await ca.PostAsync(Required, new FormUrlEncodedContent(new Dictionary<string, string> { ["id"] = id.ToString(), ["__RequestVerificationToken"] = await TestHttp.TokenAsync(ca, Required) }));
        Assert.Equal("/field", ack.Headers.Location!.OriginalString);
        Assert.Equal(HttpStatusCode.OK, (await ca.GetAsync("/field")).StatusCode);
        Assert.Equal(HttpStatusCode.Redirect, (await (await app.ClientAsync(repA2.UserName!)).GetAsync("/field")).StatusCode); // người kia vẫn phải bấm
    }

    [Fact]
    public async Task M5_acceptance_new_product_sold_at_2_of_10_outlets_shows_20pct_coverage()
    {
        var b = await app.NewBranchAsync();
        var rep = await app.NewRepAsync(b);
        var (_, commune) = await app.NewAreaAsync(b, rep.Id);
        var ids = new List<int>();
        for (var i = 0; i < 10; i++) ids.Add(await app.NewOutletAtAsync(rep.Id, commune, name: $"Điểm nghiệm thu {i + 1}"));
        await app.Db(db => db.Outlets.Where(o => ids.Contains(o.Id)).ExecuteUpdateAsync(x => x.SetProperty(o => o.LifecycleStage, LifecycleStage.Active)));
        var p = await app.NewProductAsync("Sản phẩm mới " + TestData.Unique(), launchDate: Today.AddDays(-10));
        await app.AddVisitAsync(ids[0], rep.Id, Today.AddDays(-3), (p.Id, 5));
        await app.AddVisitAsync(ids[1], rep.Id, Today.AddDays(-1), (p.Id, 2));

        var r = (await app.AsUser<CoverageService, CoverageResult?>(rep.Id, (svc, s) => svc.ForProductAsync(s, p.Id, CoverageGroup.Total, Today)))!;
        Assert.Equal((2, 10, 20.0m), (r.Total.Bought, r.Total.ActiveOutlets, r.Total.Percent));
        var sup = await app.NewSupervisorAsync(b);
        var html = WebUtility.HtmlDecode(await (await app.ClientAsync(sup.UserName!)).GetStringAsync($"/admin/san-pham?sp={p.Id}"));
        Assert.Contains($"<span class=\"num\">{FieldSalesDms.Web.Pages.Admin.Products.IndexModel.Pct(20.0m)}</span>", html);
    }

    [Fact]
    public async Task M5_acceptance_rep_created_outlet_shows_in_feed_with_new_and_unverified_within_60s()
    {
        var b = await app.NewBranchAsync();
        var rep = await app.NewRepAsync(b);
        var (_, commune) = await app.NewAreaAsync(b, rep.Id);
        var sup = await app.NewSupervisorAsync(b);
        var http = await app.ClientAsync(sup.UserName!);
        Assert.Contains("hx-trigger=\"every 60s", await http.GetStringAsync("/admin/diem-ban")); // trang bản đồ tự hỏi bảng tin mỗi 60 giây

        var t0 = DateTime.UtcNow.AddDays(403);
        var (lat, lng) = VerificationTests.Spot();
        var name = "Tạp hóa Nghiệm Thu " + TestData.Unique();
        using (app.Clock.Freeze(t0.AddSeconds(5)))
        {
            var r = await app.AsUser<OutletService, OutletCreateResult>(rep.Id, (svc, s) => svc.CreateByRepAsync(s,
                new NewOutletInput(Guid.NewGuid(), TestData.Phone(), name, "Chủ Nghiệm Thu", null, commune, OutletType.Grocery, lat, lng, 10, null, true)));
            Assert.NotNull(r.OutletId);
        }
        using (app.Clock.Freeze(t0.AddSeconds(60)))
        {
            var html = WebUtility.HtmlDecode(await http.GetStringAsync($"/admin/diem-ban/bang-tin?after={t0.Ticks}"));
            Assert.Contains(name, html);
            Assert.Contains("Mới", html);
            Assert.Contains("Chưa xác minh", html);
        }
    }

    [Fact]
    public async Task M5_acceptance_clicking_outlet_opens_its_card()
    {
        var b = await app.NewBranchAsync();
        var rep = await app.NewRepAsync(b);
        var (_, commune) = await app.NewAreaAsync(b, rep.Id);
        var sup = await app.NewSupervisorAsync(b);
        var (lat, lng) = VerificationTests.Spot();
        var name = "Quán Thẻ Nghiệm Thu " + TestData.Unique();
        var o = await app.NewOutletAtAsync(rep.Id, commune, lat, lng, name);
        var other = await app.NewOutletAtAsync(rep.Id, commune, lat, lng, "Quán Bên Cạnh");
        var http = await app.ClientAsync(sup.UserName!);

        var card = WebUtility.HtmlDecode(await http.GetStringAsync($"/admin/diem-ban/the/{o}"));
        Assert.Contains(name, card);
        Assert.DoesNotContain("Quán Bên Cạnh", card);
        var full = WebUtility.HtmlDecode(await http.GetStringAsync($"/admin/diem-ban/the/{o}?full=true"));
        Assert.Contains(name, full);
        Assert.Contains($"href=\"/admin/diem-ban/{o}\"", full);
        Assert.Contains(rep.FullName, full);
        Assert.NotEqual(o, other);
    }
}
