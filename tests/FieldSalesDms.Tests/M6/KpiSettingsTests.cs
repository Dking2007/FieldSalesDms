using System.Net;
using System.Text.RegularExpressions;
using FieldSalesDms.Web.Data.Seed;
using FieldSalesDms.Web.Domain;
using FieldSalesDms.Web.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using static FieldSalesDms.Tests.M6.KpiScenario;

namespace FieldSalesDms.Tests.M6;

/// <summary>A25 Trọng số KPI (BR-111, 114, 118). Trọng số dùng chung cả CSDL nên test nào đổi thì trả lại mặc định.</summary>
[Collection(nameof(AppCollection))]
public class KpiSettingsTests(AppFixture app)
{
    private static List<KpiWeightInput> Defaults(params (string Code, int Weight)[] change) =>
        DefaultKpis.All.Select(k => new KpiWeightInput(k.Code, change.FirstOrDefault(c => c.Code == k.Code) is { Code: not null } c ? c.Weight : k.Weight, true, k.DefaultTarget)).ToList();

    private async Task<string?> SaveAsync(IReadOnlyList<KpiWeightInput> input, string? reason = "Thử", string phone = "0912000001")
    {
        await using var scope = app.ScopeAs(await app.UserIdAsync(phone));
        var sp = scope.ServiceProvider;
        return await sp.GetRequiredService<KpiSettingsService>().SaveWeightsAsync(await sp.GetRequiredService<ScopeService>().CurrentAsync(), input, reason);
    }

    private Task RestoreAsync() => Db(app, async db =>
    {
        foreach (var k in DefaultKpis.All)
            await db.KpiDefinitions.Where(d => d.Code == k.Code).ExecuteUpdateAsync(x => x.SetProperty(d => d.Weight, k.Weight).SetProperty(d => d.IsActive, true).SetProperty(d => d.DefaultTarget, k.DefaultTarget));
        return 0;
    });

    [Fact]
    public async Task BR111_weights_must_total_100_to_save()
    {
        var err = await SaveAsync(Defaults(("K01", 20)));
        Assert.Equal("Tổng trọng số đang là 95, phải bằng 100 mới lưu được.", err);
        Assert.Equal(25, await Db(app, db => db.KpiDefinitions.Where(k => k.Code == "K01").Select(k => k.Weight).SingleAsync()));
    }

    [Fact]
    public async Task BR111_inactive_kpi_weight_not_counted_in_total()
    {
        var input = Defaults(("K01", 28)).Select(i => i.Code == "K12" ? i with { IsActive = false } : i).ToList(); // 100 + 3 − 3
        try { Assert.Null(await SaveAsync(input)); }
        finally { await RestoreAsync(); }
    }

    [Fact]
    public async Task BR111_saving_weights_writes_audit_with_reason()
    {
        var reason = "Tập trung doanh thu quý 4 " + TestData.Unique();
        try
        {
            Assert.Null(await SaveAsync(Defaults(("K01", 26), ("K02", 14)), reason));
            var log = await Db(app, db => db.AuditLogs.AsNoTracking().Where(a => a.Entity == "KpiDefinition" && a.Reason == reason).ToListAsync());
            Assert.Equal(["Doanh thu", "Sản lượng"], log.Select(l => l.Key).Order());
            Assert.All(log, l => Assert.Contains("Weight", l.NewValues));
        }
        finally { await RestoreAsync(); }
    }

    [Fact]
    public async Task BR111_saving_weights_recomputes_provisional_month()
    {
        var s = await CreateAsync(app);
        await s.Use<KpiService, KpiMonthlyScore>(k => k.ComputeAsync(s.Rep.Id, Year, Month, MonthEnd));
        try
        {
            Assert.Null(await SaveAsync(Defaults(("K01", 30), ("K04", 3))));
            Assert.Equal(99.11m, await Db(app, db => db.KpiMonthlyScores.Where(x => x.RepId == s.Rep.Id).Select(x => x.TotalScore).SingleAsync()));
        }
        finally
        {
            await RestoreAsync();
            await s.Use<KpiService, int>(k => k.RecomputeOpenMonthsAsync());
        }
    }

    [Fact]
    public async Task BR114_target_override_rejected_for_K01_K02()
    {
        var b = await app.NewBranchAsync();
        var rep = await app.NewRepAsync(b);
        await using var scope = app.ScopeAs(await app.UserIdAsync("0912000001"));
        var sp = scope.ServiceProvider;
        var s = await sp.GetRequiredService<ScopeService>().CurrentAsync();
        var svc = sp.GetRequiredService<KpiSettingsService>();
        Assert.Equal(KpiSettingsService.AutoTarget, await svc.SetRepTargetAsync(s, rep.Id, Year, Month, "K01", 1_000_000));
        Assert.Equal(KpiSettingsService.AutoTarget, await svc.SetRepTargetAsync(s, rep.Id, Year, Month, "K02", 100));
        Assert.Equal(KpiSettingsService.AutoTarget, await svc.SaveWeightsAsync(s, Defaults().Select(i => i.Code == "K01" ? i with { DefaultTarget = 5 } : i).ToList(), "x"));
        Assert.Null(await svc.SetRepTargetAsync(s, rep.Id, Year, Month, "K04", 10));
        Assert.Equal(10m, await Db(app, db => db.KpiTargets.Where(t => t.RepId == rep.Id && t.KpiCode == "K04").Select(t => t.Target).SingleAsync()));
        Assert.Null(await svc.SetRepTargetAsync(s, rep.Id, Year, Month, "K04", null));
        Assert.False(await Db(app, db => db.KpiTargets.AnyAsync(t => t.RepId == rep.Id)));
    }

    [Fact]
    public async Task BR118_supervisor_cannot_change_weights_even_via_service()
    {
        var sup = await app.NewSupervisorAsync(await app.NewBranchAsync());
        await using var scope = app.ScopeAs(sup.Id);
        var sp = scope.ServiceProvider;
        var err = await sp.GetRequiredService<KpiSettingsService>().SaveWeightsAsync(await sp.GetRequiredService<ScopeService>().CurrentAsync(), Defaults(("K01", 26), ("K02", 14)), "x");
        Assert.Equal(KpiSettingsService.NoPermission, err);
    }

    [Fact]
    public async Task BR114_kpi_settings_page_has_no_input_for_revenue_or_quantity_target()
    {
        var c = await app.ClientAsync("0912000001");
        var html = await c.GetStringAsync("/admin/settings/kpi");
        Assert.Contains("Phần mềm tự tính", html);
        Assert.DoesNotContain("chỉ tiêu", html, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(9, Regex.Matches(html, "name=\"Rows\\[\\d+\\]\\.Target\"").Count); // chỉ 9 KPI có mục tiêu chung
        Assert.Equal(12, Regex.Matches(html, "name=\"Rows\\[\\d+\\]\\.Weight\"").Count);
        Assert.Contains("Mốc tự tính", html);
        Assert.Contains("aria-label=\"Các tab của trang\"", html);
    }

    [Fact]
    public async Task BR118_supervisor_cannot_open_kpi_settings()
    {
        var sup = await app.NewSupervisorAsync(await app.NewBranchAsync());
        var admin = await app.UserIdAsync("0912000001");
        await Db(app, async db =>
        {
            db.UserPermissions.Add(new UserPermission { UserId = sup.Id, Permission = Perm.KpiView, Granted = true, Reason = "Thử", CreatedAtUtc = DateTime.UtcNow, CreatedById = admin });
            await db.SaveChangesAsync();
            return 0;
        });
        var c = await app.ClientAsync(sup.PhoneNumber!);
        var r = await c.GetAsync("/admin/settings/kpi");
        Assert.Equal(HttpStatusCode.Redirect, r.StatusCode);
        Assert.Contains("/account/access-denied", r.Headers.Location!.OriginalString, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task BR213_supervisor_granted_kpi_manage_can_open_kpi_settings()
    {
        var sup = await app.NewSupervisorAsync(await app.NewBranchAsync());
        var admin = await app.UserIdAsync("0912000001");
        await Db(app, async db =>
        {
            db.UserPermissions.Add(new UserPermission { UserId = sup.Id, Permission = Perm.KpiManage, Granted = true, Reason = "Thử", CreatedAtUtc = DateTime.UtcNow, CreatedById = admin });
            await db.SaveChangesAsync();
            return 0;
        });
        var c = await app.ClientAsync(sup.PhoneNumber!);
        Assert.Equal(HttpStatusCode.OK, (await c.GetAsync("/admin/settings/kpi")).StatusCode);
    }

    [Fact]
    public async Task Kpi_settings_page_shows_names_not_codes()
    {
        var c = await app.ClientAsync("0912000001");
        var html = await c.GetStringAsync("/admin/settings/kpi");
        Assert.Contains("Doanh thu", html);
        Assert.Contains("Phiếu đúng vị trí", html);
        Assert.Contains("Độ chính xác kiểm kê", html);
        Assert.DoesNotMatch(new Regex(@"\bK(0[1-9]|1[0-2])\b"), html);
    }

    [Fact]
    public async Task Kpi_settings_post_with_wrong_total_shows_error_and_keeps_weights()
    {
        var c = await app.ClientAsync("0912000001");
        var ids = await Db(app, db => db.KpiDefinitions.AsNoTracking().OrderBy(k => k.SortOrder).ToListAsync());
        var form = new Dictionary<string, string> { ["Reason"] = "Thử" };
        for (var i = 0; i < ids.Count; i++)
        {
            form[$"Rows[{i}].Id"] = ids[i].Id.ToString();
            form[$"Rows[{i}].Weight"] = (ids[i].Code == "K01" ? 20 : ids[i].Weight).ToString();
            form[$"Rows[{i}].IsActive"] = "true";
            form[$"Rows[{i}].Target"] = ids[i].DefaultTarget?.ToString("0.##", System.Globalization.CultureInfo.GetCultureInfo("vi-VN")) ?? "";
        }
        form["__RequestVerificationToken"] = await TestHttp.TokenAsync(c, "/admin/settings/kpi");
        var r = await c.PostAsync("/admin/settings/kpi?handler=Weights", new FormUrlEncodedContent(form));
        var html = await r.Content.ReadAsStringAsync();
        Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        Assert.Contains("Tổng trọng số đang là 95, phải bằng 100 mới lưu được.", html);
        Assert.Equal(25, await Db(app, db => db.KpiDefinitions.Where(k => k.Code == "K01").Select(k => k.Weight).SingleAsync()));
    }
}
