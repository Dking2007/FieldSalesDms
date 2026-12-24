using System.Globalization;
using System.Net;
using FieldSalesDms.Tests.M4;
using FieldSalesDms.Web.Domain;
using FieldSalesDms.Web.Services;
using FieldSalesDms.Web.Services.Lifecycle;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using static FieldSalesDms.Tests.M4.M4Data;

namespace FieldSalesDms.Tests.M5;

/// <summary>A27 hồ sơ điểm bán 360° (BR-140, 141): phễu vòng đời, danh sách, trang chi tiết, thao tác vòng đời ở văn phòng.</summary>
[Collection(nameof(AppCollection))]
public class OutletProfileTests(AppFixture app)
{
    private async Task<(int Branch, int Commune, AppUser Rep, AppUser Sup)> Setup()
    {
        var b = await app.NewBranchAsync();
        var rep = await app.NewRepAsync(b);
        var (_, commune) = await app.NewAreaAsync(b, rep.Id);
        return (b, commune, rep, await app.NewSupervisorAsync(b));
    }

    private Task<OutletProfile?> Profile(AppUser u, int id) => app.AsUser<OutletProfileService, OutletProfile?>(u.Id, (svc, s) => svc.GetAsync(s, id));

    private async Task Recompute(int id)
    {
        using var scope = app.Factory.Services.CreateScope();
        await scope.ServiceProvider.GetRequiredService<OutletLifecycleService>().RecomputeOutletsAsync([id], Today, LifecycleSettings.Default);
    }

    private async Task EditPhone(AppUser sup, int id, string phone)
    {
        var r = await app.AsUser<OutletService, ServiceResult<int>>(sup.Id, async (svc, s) =>
        {
            var o = (await svc.FindAsync(s, id))!;
            return await svc.SaveAsync(s, new OutletInput(id, o.Name, o.OwnerName, phone, o.SecondaryPhone, o.Address, o.CommuneId, o.Type,
                o.Latitude?.ToString(CultureInfo.InvariantCulture), o.Longitude?.ToString(CultureInfo.InvariantCulture), o.RetailLicenseNo, o.RetailLicenseExpiry, o.AssignedRepId, null));
        });
        Assert.True(r.Ok, string.Join("; ", r.Errors.Values));
    }

    [Fact]
    public async Task BR140_profile_aggregates_contact_stage_habit_visits_feedback_and_edits()
    {
        var (_, commune, rep, sup) = await Setup();
        var p = await app.NewProductAsync("Hàng hồ sơ " + TestData.Unique(), launchDate: Today.AddDays(-10));
        var o = await app.NewOutletAtAsync(rep.Id, commune, name: "Tạp hóa Hồ Sơ " + TestData.Unique(), phone: TestData.Phone(), verified: true);
        await app.AddVisitAsync(o, rep.Id, Today.AddDays(-20), (p.Id, 20));
        await app.AddVisitAsync(o, rep.Id, Today.AddDays(-13), (p.Id, 30));
        var nosale = await app.AddVisitAsync(o, rep.Id, Today.AddDays(-6));
        await app.Db(async db => { db.VisitFeedback.Add(new VisitFeedback { VisitId = nosale, ProductId = p.Id, Feedback = ProductFeedback.TooExpensive }); return await db.SaveChangesAsync(); });
        await Recompute(o);
        var phone = TestData.Phone();
        await EditPhone(sup, o, phone);

        var x = (await Profile(sup, o))!;
        Assert.Equal(phone, x.Contact.Phone);
        Assert.Equal(rep.FullName, x.Contact.RepName);
        Assert.Equal(LifecycleStage.New, x.Stage);
        Assert.Contains(x.StageHistory, h => h.To == LifecycleStage.New);
        Assert.Equal(3, x.Visits.Count);
        Assert.Equal(Today.AddDays(-6), DateOnly.FromDateTime(x.Visits[0].VisitedAtUtc.AddHours(7)));
        Assert.Contains(p.Name, x.Visits[1].Lines);
        var fb = Assert.Single(x.NewProductFeedback);
        Assert.Equal((p.Name, "Chê giá"), (fb.Product, fb.Feedback));
        Assert.Contains(x.EditHistory, e => e.What.Contains(phone) && e.By == sup.FullName);
        Assert.NotNull(x.Habit);
        Assert.Equal(p.Name, Assert.Single(x.Habit!.ProductMix).Product);
        Assert.NotNull(x.Health);
        Assert.Equal(13, x.Revenue13Weeks.Count);
        Assert.Equal(15_000m * 50, x.Revenue13Weeks.Sum());
    }

    [Fact]
    public async Task BR51_supervisor_of_other_branch_opens_profile_but_rep_of_other_branch_cannot()
    {
        var (_, commune, rep, _) = await Setup();
        var (_, _, repB, supB) = await Setup();
        var o = await app.NewOutletAtAsync(rep.Id, commune, name: "Tạp hóa Phân Hiệu Khác");
        Assert.NotNull(await Profile(supB, o));
        var c = await app.ClientAsync(supB.UserName!);
        Assert.Equal(HttpStatusCode.OK, (await c.GetAsync($"/admin/diem-ban/{o}")).StatusCode);
        Assert.Null(await Profile(repB, o));
    }

    [Fact]
    public async Task BR140_supervisor_edit_is_audited()
    {
        var (_, commune, rep, sup) = await Setup();
        var o = await app.NewOutletAtAsync(rep.Id, commune, name: "Tạp hóa Sửa Số", phone: TestData.Phone(), verified: true);
        var before = (await Profile(sup, o))!.EditHistory.Count;
        var phone = TestData.Phone();
        await EditPhone(sup, o, phone);
        var after = (await Profile(sup, o))!.EditHistory;
        Assert.Equal(before + 1, after.Count);
        Assert.Contains(phone, after[0].What);
    }

    [Theory]
    [InlineData(0, 7, 13, 7, 0.0, 1.0, 0)]
    [InlineData(5, 10, 8, 7, 12.5, 0.8, 1)]
    [InlineData(20, 10, 3, 14, -30.0, 0.33, 2)]
    [InlineData(3, 11, 9, 9, 7.0, 0.67, 3)]
    [InlineData(60, 10, 1, 7, -80.0, 0.1, 3)]
    public void BR160_health_breakdown_parts_sum_to_total(int days, int threshold, int saleDays, int cycle, double trend, double success, int signals)
    {
        var b = HealthScore.Breakdown(days, threshold, saleDays, cycle, (decimal)trend, (decimal)success, signals)!;
        Assert.Equal(HealthScore.Compute(days, threshold, saleDays, cycle, (decimal)trend, (decimal)success, signals), b.Total);
        Assert.Equal(b.Total, b.Recency + b.Frequency + b.Trend + b.Success - b.Penalty);
        Assert.InRange(b.Recency, 0, 40);
        Assert.InRange(b.Frequency, 0, 25);
        Assert.InRange(b.Trend, 0, 20);
        Assert.InRange(b.Success, 0, 15);
        Assert.InRange(b.Penalty, 0, 30);
        Assert.Null(HealthScore.Breakdown(null, threshold, 0, cycle, null, null, 0));
    }

    [Fact]
    public async Task BR130_funnel_counts_by_stage_exclude_merged()
    {
        var (_, commune, rep, sup) = await Setup();
        await app.NewOutletAtAsync(rep.Id, commune, name: "Tạp hóa P1");
        var a = await app.NewOutletAtAsync(rep.Id, commune, name: "Tạp hóa P2");
        var b = await app.NewOutletAtAsync(rep.Id, commune, name: "Tạp hóa P3");
        var risk = await app.NewOutletAtAsync(rep.Id, commune, name: "Tạp hóa R1");
        await app.EditOutlet(risk, x => x.LifecycleStage = LifecycleStage.AtRisk);
        await app.EditOutlet(b, x => (x.MergedIntoId, x.LifecycleStage) = (a, LifecycleStage.Archived));
        var f = new OutletListFilter(RepId: rep.Id);
        var funnel = await app.AsUser<OutletProfileService, IReadOnlyDictionary<LifecycleStage, int>>(sup.Id, (svc, s) => svc.FunnelAsync(s, f));
        Assert.Equal(2, funnel[LifecycleStage.Prospect]);
        Assert.Equal(1, funnel[LifecycleStage.AtRisk]);
        Assert.Equal(0, funnel[LifecycleStage.Archived]);
        var list = await app.AsUser<OutletProfileService, PagedList<OutletListRow>>(sup.Id, (svc, s) => svc.ListAsync(s, f with { Stage = LifecycleStage.AtRisk }));
        Assert.Equal(risk, Assert.Single(list.Items).Id);
        Assert.Equal(3, (await app.AsUser<OutletProfileService, PagedList<OutletListRow>>(sup.Id, (svc, s) => svc.ListAsync(s, f))).Total);
    }

    [Fact]
    public async Task BR140_list_sorted_by_revenue_and_filtered_by_health_band()
    {
        var (_, commune, rep, sup) = await Setup();
        var small = await app.NewOutletAtAsync(rep.Id, commune, name: "Tạp hóa Nhỏ");
        var big = await app.NewOutletAtAsync(rep.Id, commune, name: "Tạp hóa Lớn");
        await app.EditOutlet(small, x => (x.Revenue90d, x.HealthScore) = (1_000_000, 35));
        await app.EditOutlet(big, x => (x.Revenue90d, x.HealthScore) = (9_000_000, 80));
        var f = new OutletListFilter(RepId: rep.Id);
        var rows = (await app.AsUser<OutletProfileService, PagedList<OutletListRow>>(sup.Id, (svc, s) => svc.ListAsync(s, f))).Items;
        Assert.Equal([big, small], rows.Select(r => r.Id));
        rows = (await app.AsUser<OutletProfileService, PagedList<OutletListRow>>(sup.Id, (svc, s) => svc.ListAsync(s, f with { HealthBand = 0 }))).Items;
        Assert.Equal(small, Assert.Single(rows).Id);
    }

    [Fact]
    public async Task BR141_profile_page_has_no_rfm_and_shows_buying_stability()
    {
        var (_, commune, rep, sup) = await Setup();
        var p = await app.NewProductAsync("Hàng trang " + TestData.Unique());
        var o = await app.NewOutletAtAsync(rep.Id, commune, name: "Tạp hóa Trang Hồ Sơ", verified: true);
        await app.AddVisitAsync(o, rep.Id, Today.AddDays(-3), (p.Id, 10));
        await app.EditOutlet(o, x => x.LifecycleStage = LifecycleStage.AtRisk);
        var c = await app.ClientAsync(sup.UserName!);
        var r = await c.GetAsync($"/admin/diem-ban/{o}");
        Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        var html = WebUtility.HtmlDecode(await r.Content.ReadAsStringAsync());
        Assert.Contains("Độ ổn định mua hàng", html);
        Assert.Contains("Có nguy cơ", html);
        Assert.Contains("Tạp hóa Trang Hồ Sơ", html);
        Assert.Contains("Sửa thông tin", html);
        foreach (var bad in new[] { "RFM", "Prospect", "AtRisk", "HealthScore" }) Assert.DoesNotContain(">" + bad, html);
        Assert.DoesNotContain("RFM", html);

        var list = WebUtility.HtmlDecode(await c.GetStringAsync($"/admin/diem-ban/danh-sach?RepId={rep.Id}"));
        Assert.Contains("Tạp hóa Trang Hồ Sơ", list);
        Assert.Contains("Có nguy cơ", list);
        Assert.DoesNotContain("RFM", list);
        var peek = WebUtility.HtmlDecode(await c.GetStringAsync($"/admin/diem-ban/danh-sach?handler=Peek&id={o}"));
        Assert.Contains("Mở đầy đủ", peek);
    }

    [Fact]
    public async Task A27_analyst_sees_profile_without_edit_buttons()
    {
        var (_, commune, rep, _) = await Setup();
        var o = await app.NewOutletAtAsync(rep.Id, commune, name: "Tạp hóa Chỉ Xem");
        var c = await app.ClientAsync("0912000003");
        var r = await c.GetAsync($"/admin/diem-ban/{o}");
        Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        var html = WebUtility.HtmlDecode(await r.Content.ReadAsStringAsync());
        Assert.Contains("Tạp hóa Chỉ Xem", html);
        Assert.DoesNotContain("Sửa thông tin", html);
        Assert.DoesNotContain("Lưu trữ</summary>", html);
        Assert.Equal(HttpStatusCode.OK, (await c.GetAsync("/admin/diem-ban/danh-sach")).StatusCode);
        var post = await c.PostAsync($"/admin/diem-ban/{o}?handler=Archive", new FormUrlEncodedContent(new Dictionary<string, string> { ["reason"] = "x" }));
        Assert.NotEqual(HttpStatusCode.OK, post.StatusCode);
        Assert.Equal(LifecycleStage.Prospect, await app.Db(db => db.Outlets.Where(x => x.Id == o).Select(x => x.LifecycleStage).SingleAsync()));

        var repClient = await app.ClientAsync("0912000004");
        Assert.StartsWith("/account/access-denied", (await repClient.GetAsync("/admin/diem-ban/danh-sach")).Headers.Location!.PathAndQuery);
    }

    [Fact]
    public async Task BR137_supervisor_archives_and_restores_from_profile()
    {
        var (_, commune, rep, sup) = await Setup();
        var o = await app.NewOutletAtAsync(rep.Id, commune, name: "Tạp hóa Lưu Trữ", verified: true);
        await app.EditOutlet(o, x => x.ArchiveSuggestedOn = Today);
        var c = await app.ClientAsync(sup.UserName!);
        var url = $"/admin/diem-ban/{o}";
        var html = WebUtility.HtmlDecode(await c.GetStringAsync(url));
        Assert.Contains("đề xuất lưu trữ", html);
        var bad = await TestHttp.PostFormAsync(c, url + "?handler=Archive", new() { ["reason"] = "" }, url);
        Assert.Contains("Phải ghi lý do.", WebUtility.HtmlDecode(await bad.Content.ReadAsStringAsync()));
        var ok = await TestHttp.PostFormAsync(c, url + "?handler=Archive", new() { ["reason"] = "Ghé 5 lần không mua" }, url);
        Assert.Equal(HttpStatusCode.Redirect, ok.StatusCode);
        Assert.Equal(LifecycleStage.Archived, await app.Db(db => db.Outlets.Where(x => x.Id == o).Select(x => x.LifecycleStage).SingleAsync()));
        Assert.Contains("Khôi phục", WebUtility.HtmlDecode(await c.GetStringAsync(url)));
        await TestHttp.PostFormAsync(c, url + "?handler=Restore", new() { ["reason"] = "Chủ điểm muốn lấy hàng" }, url);
        Assert.Equal(LifecycleStage.Prospect, await app.Db(db => db.Outlets.Where(x => x.Id == o).Select(x => x.LifecycleStage).SingleAsync()));
    }
}
