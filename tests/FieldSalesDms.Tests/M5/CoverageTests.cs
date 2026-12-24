using System.Net;
using FieldSalesDms.Tests.M4;
using FieldSalesDms.Web.Domain;
using FieldSalesDms.Web.Services;
using Microsoft.EntityFrameworkCore;
using static FieldSalesDms.Tests.M4.M4Data;

namespace FieldSalesDms.Tests.M5;

/// <summary>Độ phủ sản phẩm mới (BR-85) và phản hồi thị trường (BR-86). Không có mức phủ mong muốn: so với toàn phòng.</summary>
[Collection(nameof(AppCollection))]
public class CoverageTests(AppFixture app)
{
    private static readonly DateOnly Launch = Today.AddDays(-10);

    [Fact]
    public void BR85_percent()
    {
        Assert.Equal(20.0m, CoverageService.Percent(2, 10));
        Assert.Equal(0m, CoverageService.Percent(0, 0));
        Assert.Equal(33.3m, CoverageService.Percent(1, 3));
        Assert.Equal(66.7m, CoverageService.Percent(2, 3));
    }

    /// <summary>Phân hiệu mới, khu vực một xã, một chuyên viên phụ trách n điểm Đang mua; sản phẩm ra mắt 10 ngày trước.</summary>
    private async Task<(int Branch, AppUser Rep, List<int> Outlets, Product Product)> Setup(int outlets, int? branch = null, Product? product = null)
    {
        var b = branch ?? await app.NewBranchAsync();
        var rep = await app.NewRepAsync(b);
        var (_, commune) = await app.NewAreaAsync(b, rep.Id);
        var ids = new List<int>();
        for (var i = 0; i < outlets; i++) ids.Add(await app.NewOutletAtAsync(rep.Id, commune, name: $"Điểm {i + 1}"));
        await app.Db(db => db.Outlets.Where(o => ids.Contains(o.Id)).ExecuteUpdateAsync(x => x.SetProperty(o => o.LifecycleStage, LifecycleStage.Active)));
        return (b, rep, ids, product ?? await app.NewProductAsync("Sản phẩm B " + TestData.Unique(), launchDate: Launch));
    }

    private Task<CoverageResult?> ForRep(AppUser rep, int productId, CoverageGroup by = CoverageGroup.Total) =>
        app.AsUser<CoverageService, CoverageResult?>(rep.Id, (svc, s) => svc.ForProductAsync(s, productId, by, Today));

    [Fact]
    public async Task BR85_coverage_is_share_of_active_outlets_that_bought_2_of_10_is_20pct()
    {
        var (_, rep, outlets, p) = await Setup(10);
        await app.AddVisitAsync(outlets[0], rep.Id, Today.AddDays(-5), (p.Id, 3));
        await app.AddVisitAsync(outlets[1], rep.Id, Today.AddDays(-2), (p.Id, 1));
        await app.AddVisitAsync(outlets[1], rep.Id, Today.AddDays(-1), (p.Id, 2));
        await app.AddVisitAsync(outlets[2], rep.Id, Today.AddDays(-1)); // không bán
        var r = (await ForRep(rep, p.Id))!;
        Assert.Equal((2, 10, 20.0m), (r.Total.Bought, r.Total.ActiveOutlets, r.Total.Percent));
        Assert.Equal((6, 1), (r.PacksSinceLaunch, r.RepeatOutlets));
        Assert.Equal(80, r.DaysLeftAsNew);
    }

    [Fact]
    public async Task BR85_cancelled_visit_and_sale_before_launch_not_counted()
    {
        var (_, rep, outlets, p) = await Setup(10);
        await app.AddVisitAsync(outlets[0], rep.Id, Today.AddDays(-5), (p.Id, 3));
        await app.AddVisitAsync(outlets[1], rep.Id, Today.AddDays(-5), (p.Id, 3));
        await app.AddCancelledVisitAsync(outlets[2], rep.Id, Today.AddDays(-3), (p.Id, 1));
        await app.AddVisitAsync(outlets[3], rep.Id, Launch.AddDays(-1), (p.Id, 1));
        await app.InsertVisitAsync(rep.Id, outlets[4], lines: [(p.Id, 1)], visitedAtUtc: Today.AddDays(-2).ToDateTime(new TimeOnly(3, 0), DateTimeKind.Utc), status: VisitStatus.NeedsFix);
        Assert.Equal(20.0m, (await ForRep(rep, p.Id))!.Total.Percent);
    }

    [Fact]
    public async Task BR138_closed_outlet_is_excluded_from_coverage_denominator()
    {
        var (_, rep, outlets, p) = await Setup(13);
        await app.AddVisitAsync(outlets[0], rep.Id, Today.AddDays(-5), (p.Id, 3));
        await app.AddVisitAsync(outlets[1], rep.Id, Today.AddDays(-5), (p.Id, 3));
        foreach (var i in new[] { 10, 11, 12 }) await app.AddVisitAsync(outlets[i], rep.Id, Today.AddDays(-4), (p.Id, 2));
        await app.Db(async db =>
        {
            await db.Outlets.Where(o => o.Id == outlets[10]).ExecuteUpdateAsync(x => x.SetProperty(o => o.LifecycleStage, LifecycleStage.Closed));
            await db.Outlets.Where(o => o.Id == outlets[11]).ExecuteUpdateAsync(x => x.SetProperty(o => o.LifecycleStage, LifecycleStage.Archived));
            return await db.Outlets.Where(o => o.Id == outlets[12]).ExecuteUpdateAsync(x => x.SetProperty(o => o.MergedIntoId, outlets[0]));
        });
        var r = (await ForRep(rep, p.Id))!;
        Assert.Equal((2, 10), (r.Total.Bought, r.Total.ActiveOutlets));
    }

    [Fact]
    public async Task BR85_prospect_and_lost_outlets_stay_in_denominator()
    {
        var (_, rep, outlets, p) = await Setup(4);
        await app.Db(db => db.Outlets.Where(o => o.Id == outlets[0]).ExecuteUpdateAsync(x => x.SetProperty(o => o.LifecycleStage, LifecycleStage.Prospect)));
        await app.Db(db => db.Outlets.Where(o => o.Id == outlets[1]).ExecuteUpdateAsync(x => x.SetProperty(o => o.LifecycleStage, LifecycleStage.Lost)));
        await app.AddVisitAsync(outlets[2], rep.Id, Today.AddDays(-1), (p.Id, 1));
        Assert.Equal((1, 4), ((await ForRep(rep, p.Id))!.Total.Bought, (await ForRep(rep, p.Id))!.Total.ActiveOutlets));
    }

    [Fact]
    public async Task BR85_by_branch_and_by_rep()
    {
        var (a, repA, outA, p) = await Setup(10);
        var (b, repB, outB, _) = await Setup(5, product: p);
        var (_, repA2, outA2, _) = await Setup(5, branch: a, product: p);
        foreach (var o in outA.Take(2)) await app.AddVisitAsync(o, repA.Id, Today.AddDays(-1), (p.Id, 1));
        await app.AddVisitAsync(outB[0], repB.Id, Today.AddDays(-1), (p.Id, 1));
        await app.AddVisitAsync(outA2[0], repA2.Id, Today.AddDays(-1), (p.Id, 1));
        var admin = await app.UserIdAsync("0912000001");

        var byBranch = (await app.AsUser<CoverageService, CoverageResult?>(admin, (svc, s) => svc.ForProductAsync(s, p.Id, CoverageGroup.Branch, Today)))!;
        var rowA = byBranch.Rows.Single(r => r.Key == a.ToString());
        var rowB = byBranch.Rows.Single(r => r.Key == b.ToString());
        Assert.Equal((3, 15, 20.0m), (rowA.Bought, rowA.ActiveOutlets, rowA.Percent));
        Assert.Equal((1, 5, 20.0m), (rowB.Bought, rowB.ActiveOutlets, rowB.Percent));
        Assert.Equal(byBranch.Total, byBranch.Department); // Trưởng phòng thấy cả phòng nên hai số trùng

        var byRep = (await app.AsUser<CoverageService, CoverageResult?>(admin, (svc, s) => svc.ForProductAsync(s, p.Id, CoverageGroup.Rep, Today)))!;
        Assert.Equal((2, 10), byRep.Rows.Where(r => r.Key == repA.Id.ToString()).Select(r => (r.Bought, r.ActiveOutlets)).Single());
        Assert.Equal((1, 5), byRep.Rows.Where(r => r.Key == repA2.Id.ToString()).Select(r => (r.Bought, r.ActiveOutlets)).Single());

        var forRep = await app.AsUser<CoverageService, CoverageRow>(admin, (svc, _) => svc.ForRepAsync(UserScope.System, p.Id, repA.Id, Today));
        Assert.Equal((2, 10, 20.0m), (forRep.Bought, forRep.ActiveOutlets, forRep.Percent));
    }

    [Fact]
    public async Task BR51_supervisor_sees_every_branch_row()
    {
        var (a, _, _, p) = await Setup(4);
        var (b, repB, outB, _) = await Setup(4, product: p);
        await app.AddVisitAsync(outB[0], repB.Id, Today.AddDays(-1), (p.Id, 1));
        var sup = await app.NewSupervisorAsync(a);
        var r = (await app.AsUser<CoverageService, CoverageResult?>(sup.Id, (svc, s) => svc.ForProductAsync(s, p.Id, CoverageGroup.Branch, Today)))!;
        Assert.Contains(r.Rows, x => x.Key == a.ToString());
        Assert.Contains(r.Rows, x => x.Key == b.ToString());
        Assert.Equal(r.Department.ActiveOutlets, r.Total.ActiveOutlets);
        Assert.True(r.Department.Bought >= 1);
    }

    [Fact]
    public async Task BR86_feedback_shares_sum_to_100()
    {
        var (_, rep, outlets, p) = await Setup(4);
        var kinds = new[] { ProductFeedback.Interested, ProductFeedback.Interested, ProductFeedback.Interested, ProductFeedback.TooExpensive };
        for (var i = 0; i < kinds.Length; i++)
        {
            var v = await app.AddVisitAsync(outlets[i], rep.Id, Today.AddDays(-1));
            var k = kinds[i];
            await app.Db(db => { db.VisitFeedback.Add(new VisitFeedback { VisitId = v, ProductId = p.Id, Feedback = k }); return db.SaveChangesAsync(); });
        }
        var shares = await app.AsUser<CoverageService, IReadOnlyList<FeedbackShare>>(rep.Id, (svc, s) => svc.FeedbackAsync(s, p.Id));
        Assert.Equal((3, 75m), shares.Where(x => x.Kind == ProductFeedback.Interested).Select(x => (x.Count, x.Percent)).Single());
        Assert.Equal((1, 25m), shares.Where(x => x.Kind == ProductFeedback.TooExpensive).Select(x => (x.Count, x.Percent)).Single());
        Assert.Equal(100m, shares.Sum(x => x.Percent));
    }

    [Fact]
    public async Task BR85_not_yet_bought_lists_highest_revenue_first()
    {
        var (_, rep, outlets, p) = await Setup(3);
        await app.Db(db => db.Outlets.Where(o => o.Id == outlets[2]).ExecuteUpdateAsync(x => x.SetProperty(o => o.Revenue90d, 5_000_000m)));
        await app.AddVisitAsync(outlets[0], rep.Id, Today.AddDays(-1), (p.Id, 1));
        using var _ = app.Clock.Freeze(Now);
        var page = await app.AsUser<CoverageService, PagedList<OutletBrief>>(rep.Id, (svc, s) => svc.NotYetBoughtAsync(s, p.Id, null, 1));
        Assert.Equal([outlets[2], outlets[1]], page.Items.Select(o => o.Id));
    }

    [Fact]
    public async Task A18_supervisor_page_shows_percent_and_department_average()
    {
        var (a, rep, outlets, p) = await Setup(10);
        foreach (var o in outlets.Take(2)) await app.AddVisitAsync(o, rep.Id, Today.AddDays(-1), (p.Id, 1));
        var sup = await app.NewSupervisorAsync(a);
        using var _ = app.Clock.Freeze(Now);
        var c = await app.ClientAsync(sup.UserName!);
        var r = await c.GetAsync($"/admin/san-pham?sp={p.Id}");
        Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        var html = await r.Content.ReadAsStringAsync();
        Assert.Contains(p.Name, html);
        Assert.Contains("20%", html);
        Assert.Contains("toàn phòng", html);
        Assert.Contains("Theo phân hiệu", html);
        Assert.Contains("Theo chuyên viên", html);
        Assert.Contains("Điểm bán chưa có", html);
        Assert.Contains("href=\"/admin/san-pham\" aria-current=\"page\"", html);
        Assert.Contains("Đánh giá các mặt hàng", WebUtility.HtmlDecode(html)); // BR-223
        Assert.DoesNotContain("mức phủ mong muốn", html, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("BR-", html);
    }

    [Fact]
    public async Task A18_rep_is_refused_and_analyst_can_view()
    {
        var r = await (await app.ClientAsync("0912000007")).GetAsync("/admin/san-pham");
        Assert.StartsWith("/account/access-denied", r.Headers.Location!.PathAndQuery);
        Assert.Equal(HttpStatusCode.OK, (await (await app.ClientAsync("0912000003")).GetAsync("/admin/san-pham")).StatusCode);
    }
}
