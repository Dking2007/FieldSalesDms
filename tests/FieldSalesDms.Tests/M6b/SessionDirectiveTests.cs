using FieldSalesDms.Tests.M4;
using FieldSalesDms.Tests.M7;
using FieldSalesDms.Web.Domain;
using FieldSalesDms.Web.Services;
using static FieldSalesDms.Tests.M6b.M6bKit;

namespace FieldSalesDms.Tests.M6b;

/// <summary>Hướng xử lý (BR-172): tối đa 5, người lo là vai trò (BR-219), cách đo không có chỉ số bán từng chuyên viên (BR-114). Năm 2044.</summary>
[Collection(nameof(AppCollection))]
public class SessionDirectiveTests(AppFixture app)
{
    private const int Y = 2044;

    private static DirectiveInput New(string text, string? owner = AppRoles.Supervisor, string metric = "Manual", decimal? target = null, decimal? actual = null) =>
        new(null, text, owner, null, metric, target, actual);

    private Task<string?> SaveAsync(int sessionId, DirectiveInput input, string phone = Admin) =>
        app.AsAsync<MonthSessionService, string?>(phone, (svc, s) => svc.SaveDirectiveAsync(s, sessionId, input));

    [Fact]
    public async Task BR172_max_five_directives()
    {
        var id = await app.AddSessionAsync(Y, 1, SessionStatus.Preparing);
        for (var i = 1; i <= 5; i++) Assert.Null(await SaveAsync(id, New($"Hướng {i}")));
        Assert.Equal(MonthSessionService.TooMany, await SaveAsync(id, New("Hướng 6")));
        var s = (await app.SessionAsync(Y, 1))!;
        Assert.Equal([1, 2, 3, 4, 5], s.Directives.Select(d => d.Order).Order());
    }

    [Fact]
    public async Task BR172_directive_requires_owner()
    {
        var id = await app.AddSessionAsync(Y, 2, SessionStatus.Preparing);
        Assert.Equal(MonthSessionService.NeedOwner, await SaveAsync(id, New("Giữ điểm", owner: null)));
        Assert.Empty((await app.SessionAsync(Y, 2))!.Directives);
    }

    [Fact]
    public async Task BR219_directive_owner_is_a_role_never_a_rep()
    {
        var id = await app.AddSessionAsync(Y, 3, SessionStatus.Preparing);
        Assert.Equal(MonthSessionService.NeedOwner, await SaveAsync(id, New("Giữ điểm", owner: AppRoles.Rep)));
        Assert.DoesNotContain(AppRoles.Rep, MonthSessionService.OwnerRoles);
        Assert.Null(await SaveAsync(id, new DirectiveInput(null, "Giữ điểm Lạng Sơn", AppRoles.Supervisor, app.BranchAId, "Manual", null)));
        var d = Assert.Single((await app.SessionAsync(Y, 3))!.Directives);
        Assert.Equal(app.BranchAId, d.OwnerBranchId);
        Assert.Equal("Giám sát Lạng Sơn Thử", MonthSessionService.OwnerLabel(d.OwnerRole, "Phân hiệu Lạng Sơn Thử"));
    }

    [Fact]
    public async Task BR114_directive_metric_list_has_no_rep_sales_quota()
    {
        Assert.DoesNotContain(Enum.GetNames<DirectiveMetric>(), n => n.Contains("Sales") || n.Contains("Revenue") || n.Contains("Rep"));
        var id = await app.AddSessionAsync(Y, 4, SessionStatus.Preparing);
        Assert.Equal(MonthSessionService.BadMetric, await SaveAsync(id, New("Bán thêm", metric: "RepQuantity")));
        Assert.Equal(MonthSessionService.BadMetric, await SaveAsync(id, New("Phủ", metric: "NewProductCoveragePct")));
    }

    [Fact]
    public async Task BR172_only_admin_edits_directives()
    {
        var id = await app.AddSessionAsync(Y, 5, SessionStatus.Preparing);
        Assert.Equal(MonthSessionService.CannotManage, await SaveAsync(id, New("Giữ điểm"), Supervisor));
        Assert.Equal(MonthSessionService.CannotManage, await SaveAsync(id, New("Giữ điểm"), Analyst));
        Assert.Empty((await app.SessionAsync(Y, 5))!.Directives);
    }

    [Fact]
    public async Task BR172_delete_only_before_publish_and_closed_session_locked()
    {
        var id = await app.AddSessionAsync(Y, 6, SessionStatus.Preparing);
        Assert.Null(await SaveAsync(id, New("Một")));
        Assert.Null(await SaveAsync(id, New("Hai")));
        var first = (await app.SessionAsync(Y, 6))!.Directives.Single(d => d.Order == 1).Id;
        Assert.Null(await app.AsAsync<MonthSessionService, string?>(Admin, (svc, s) => svc.DeleteDirectiveAsync(s, first)));
        var left = Assert.Single((await app.SessionAsync(Y, 6))!.Directives);
        Assert.Equal((1, "Hai"), (left.Order, left.Text));

        Assert.Null(await app.AsAsync<MonthSessionService, string?>(Admin, (svc, s) => svc.PublishAsync(s, id)));
        Assert.Equal(MonthSessionService.CannotDelete, await app.AsAsync<MonthSessionService, string?>(Admin, (svc, s) => svc.DeleteDirectiveAsync(s, left.Id)));
        Assert.Null(await SaveAsync(id, new DirectiveInput(left.Id, "Hai (sửa chữ)", AppRoles.Analyst, null, "Manual", null)));

        var closed = await app.AddSessionAsync(Y, 7, SessionStatus.Closed);
        Assert.Equal(MonthSessionService.SessionClosed, await SaveAsync(closed, New("Muộn")));
    }

    [Fact]
    public async Task BR172_received_qty_metric_counts_session_month_receipts()
    {
        var rep = await app.NewRepAsync();
        var p = (await app.NewProductAsync()).Id;
        foreach (var (day, qty) in new[] { (3, 500), (10, 800), (20, 300) }) await app.InsertReceiptAsync(rep, new DateOnly(Y, 12, day), p, qty: qty);
        await app.InsertReceiptAsync(rep, new DateOnly(Y, 11, 30), p, qty: 400);
        var d = new SessionDirective { Metric = "ReceivedQty", TargetValue = 1500 };
        var v = await app.SystemAsync<DirectiveMetrics, decimal?>(m => m.ComputeAsync(d, Y, 12, new DateOnly(Y, 12, 31)));
        Assert.Equal(1600m, v);
        d.ActualValue = v;
        Assert.True(DirectiveMetrics.IsAchieved(d));
    }

    [Fact]
    public void BR172_open_supplements_lower_is_better()
    {
        var d = new SessionDirective { Metric = "OpenSupplementRequests", TargetValue = 5, ActualValue = 11 };
        Assert.False(DirectiveMetrics.IsAchieved(d));
        d.ActualValue = 4;
        Assert.True(DirectiveMetrics.IsAchieved(d));
        d.ActualValue = null;
        Assert.Null(DirectiveMetrics.IsAchieved(d));
    }

    [Fact]
    public async Task BR172_coverage_metric()
    {
        var rep = await app.NewRepAsync();
        var p = await app.NewProductAsync(status: ProductStatus.New, launchDate: new DateOnly(Y, 8, 1));
        var outlets = new List<int>();
        for (var i = 0; i < 20; i++) outlets.Add(await app.NewOutletAtAsync(rep.Id));
        foreach (var o in outlets.Take(7)) await app.InsertVisitAsync(rep.Id, o, lines: [(p.Id, 2)], visitedAtUtc: Vn(Y, 8, 10));
        var asOf = new DateOnly(Y, 8, 31);
        var d = new SessionDirective { Metric = $"NewProductCoveragePct:{p.Id}", TargetValue = 35 };
        var v = await app.SystemAsync<DirectiveMetrics, decimal?>(m => m.ComputeAsync(d, Y, 8, asOf));
        var expected = (await app.SystemAsync<CoverageService, CoverageResult?>(c => c.ForProductAsync(UserScope.System, p.Id, CoverageGroup.Total, asOf)))!.Total;
        Assert.Equal(expected.Percent, v);
        Assert.Equal(7, expected.Bought);
    }

    [Fact]
    public async Task BR172_refresh_updates_measured_and_keeps_manual()
    {
        var id = await app.AddSessionAsync(Y, 9, SessionStatus.Open);
        Assert.Null(await SaveAsync(id, New("Tự ghi", metric: "Manual", target: 10, actual: 7)));
        Assert.Null(await SaveAsync(id, New("Nhận hàng", owner: AppRoles.Admin, metric: "ReceivedQty", target: 100)));
        var rep = await app.NewRepAsync();
        await app.InsertReceiptAsync(rep, new DateOnly(Y, 9, 4), (await app.NewProductAsync()).Id, qty: 120);
        await app.SystemAsync<MonthSessionService, int>(async s => { await s.RefreshDirectiveActualsAsync(id, new DateOnly(Y, 9, 30)); return 0; });
        var ds = (await app.SessionAsync(Y, 9))!.Directives.OrderBy(d => d.Order).ToList();
        Assert.Equal(7m, ds[0].ActualValue);
        Assert.Equal(120m, ds[1].ActualValue);
        Assert.True(DirectiveMetrics.IsAchieved(ds[1]));
    }
}
