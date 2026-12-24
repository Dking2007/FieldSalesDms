using System.Text.RegularExpressions;
using FieldSalesDms.Web.Data;
using FieldSalesDms.Web.Data.Seed;
using FieldSalesDms.Web.Domain;
using FieldSalesDms.Web.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace FieldSalesDms.Tests.M8;

/// <summary>A13 Cấu hình: kiểu, giới hạn, công tắc, về mặc định, khớp bảng Cấu hình trong business-rules.md.</summary>
[Collection(nameof(AppCollection))]
public class SettingsTests(AppFixture app)
{
    private async Task<(string Value, long LastAudit)> Snapshot(string key)
    {
        using var scope = app.Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        return ((await db.Settings.SingleAsync(s => s.Key == key)).Value, await db.AuditLogs.MaxAsync(a => (long?)a.Id) ?? 0);
    }

    private async Task<string?> Update(string key, string value, string? reason = null)
    {
        using var scope = app.Factory.Services.CreateScope();
        return await scope.ServiceProvider.GetRequiredService<SettingService>().UpdateAsync(key, value, reason, isAdmin: true);
    }

    private async Task Restore(string key, string value)
    {
        using var scope = app.Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        await db.Settings.Where(s => s.Key == key).ExecuteUpdateAsync(x => x.SetProperty(s => s.Value, value));
    }

    [Fact]
    public async Task A13_rejects_out_of_range_with_vietnamese_message()
    {
        var (before, lastAudit) = await Snapshot("CheckInRadiusMeters");
        Assert.Equal("Nhập số nguyên từ 20 đến 2000.", await Update("CheckInRadiusMeters", "5"));
        var (after, lastAfter) = await Snapshot("CheckInRadiusMeters");
        Assert.Equal(before, after);
        Assert.Equal(lastAudit, lastAfter);
    }

    [Fact]
    public void A13_validates_lists_and_ranges()
    {
        static string? V(string key, string value) => SettingRules.Validate(DefaultSettings.Find(key)!, value);
        Assert.Equal("Nhập 3 số giảm dần, cách nhau bởi dấu phẩy.", V("KpiGradeThresholds", "60,75,90"));
        Assert.Null(V("KpiGradeThresholds", "90,75,60"));
        Assert.Equal("Nhập 5 số, cách nhau bởi dấu phẩy.", V("VisitFrequencyByTier", "7,7,14"));
        Assert.Null(V("VisitFrequencyByTier", "7,7,14,14,30"));
        Assert.Equal("Giờ bắt đầu phải trước giờ kết thúc.", V("WorkHours", "20:00-06:00"));
        Assert.Equal("Nhập giờ dạng 06:00-20:00.", V("WorkHours", "6h-20h"));
        Assert.Null(V("HabitEwmaAlpha", "0,4"));
        Assert.NotNull(V("HabitEwmaAlpha", "abc"));
        Assert.Null(V("OutletTierThresholds", ""));
        Assert.Null(V("OutletTierThresholds", "1.000.000,5.000.000,20.000.000,50.000.000"));
        Assert.NotNull(V("WorkingWeekdays", "0-8"));
        Assert.Null(V("WorkingWeekdays", "1-5,7"));
        Assert.Equal("Chọn Có hoặc Không.", V("RequireVisitPhoto", "có"));
        // Mặc định của mọi khóa phải hợp lệ theo chính quy tắc của nó
        Assert.All(DefaultSettings.All, d => Assert.Null(SettingRules.Validate(d, d.Value)));
    }

    [Fact]
    public async Task A13_bool_setting_toggles_and_is_audited()
    {
        var (before, lastAudit) = await Snapshot("AllowMultiRepPerArea");
        try
        {
            var c = await app.ClientAsync("0912000002");
            var r = await TestHttp.PostFormAsync(c, "/admin/settings?handler=Toggle&key=AllowMultiRepPerArea", [], "/admin/settings");
            r.EnsureSuccessStatusCode();
            var html = await r.Content.ReadAsStringAsync();
            Assert.Contains("role=\"switch\"", html);
            var (after, _) = await Snapshot("AllowMultiRepPerArea");
            Assert.Equal(before == "true" ? "false" : "true", after);

            using var scope = app.Factory.Services.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var log = await db.AuditLogs.Where(a => a.Id > lastAudit && a.Key == "AllowMultiRepPerArea").SingleAsync();
            Assert.Equal(nameof(Setting), log.Entity);
            Assert.Equal(await app.UserIdAsync("0912000002"), log.UserId);
        }
        finally { await Restore("AllowMultiRepPerArea", before); }
    }

    [Fact]
    public async Task A13_reset_to_default_writes_audit_with_reason()
    {
        var (before, lastAudit) = await Snapshot("SupplementDueDays");
        try
        {
            Assert.Null(await Update("SupplementDueDays", "9"));
            var c = await app.ClientAsync("0912000002");
            var r = await TestHttp.PostFormAsync(c, "/admin/settings?handler=Reset&key=SupplementDueDays", new() { ["reason"] = "Quay về như cũ" }, "/admin/settings");
            r.EnsureSuccessStatusCode();
            var (after, _) = await Snapshot("SupplementDueDays");
            Assert.Equal("3", after);

            using var scope = app.Factory.Services.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var last = await db.AuditLogs.Where(a => a.Id > lastAudit && a.Key == "SupplementDueDays").OrderByDescending(a => a.Id).FirstAsync();
            Assert.Equal("Quay về như cũ", last.Reason);
            Assert.Contains("\"3\"", last.NewValues);
        }
        finally { await Restore("SupplementDueDays", before); }
    }

    [Fact]
    public async Task A13_page_groups_settings_with_units_and_no_internal_keys()
    {
        var (before, _) = await Snapshot("SupplementDueDays");
        Assert.Null(await Update("SupplementDueDays", "9"));
        string html;
        try { html = await (await app.ClientAsync("0912000002")).GetStringAsync("/admin/settings"); }
        finally { await Restore("SupplementDueDays", before); }
        foreach (var g in DefaultSettings.Groups) Assert.Contains(g, html);
        Assert.Contains("Áp dụng ngay, có ghi nhật ký", html);
        Assert.Contains("Về mặc định", html);
        Assert.Contains("Mặc định: 3", html);
        // Không hiện tên khóa trong chữ (chỉ nằm trong thuộc tính id, đường dẫn)
        var text = Regex.Replace(html, "<[^>]+>", " ");
        Assert.DoesNotContain("CheckInRadiusMeters", text);
    }

    [Fact]
    public async Task A13_report_template_tab_analyst_edits_supervisor_denied()
    {
        var sup = await app.ClientAsync("0912000002");
        var denied = await sup.GetAsync("/admin/settings/report-templates");
        Assert.StartsWith("/account/access-denied", denied.Headers.Location!.PathAndQuery);

        var c = await app.ClientAsync("0912000003");
        Assert.Contains("Danh sách khách hàng", await c.GetStringAsync("/admin/settings/report-templates"));
        var form = new Dictionary<string, string>
        {
            ["kind"] = "CustomerList", ["title"] = "DANH SÁCH KHÁCH HÀNG THỬ", ["orientation"] = "landscape",
            ["left"] = "{CompanyName}\nPhòng Thị trường", ["right"] = "", ["signatures"] = "Người lập", ["showAmount"] = "true", ["reason"] = "Thử mẫu",
            ["__RequestVerificationToken"] = await TestHttp.TokenAsync(c, "/admin/settings/report-templates"),
        };
        try
        {
            var r = await c.PostAsync("/admin/settings/report-templates?handler=Save", new FormUrlEncodedContent(form));
            Assert.Contains("Đã lưu, đã ghi nhật ký.", await r.Content.ReadAsStringAsync());
            using var scope = app.Factory.Services.CreateScope();
            var reports = scope.ServiceProvider.GetRequiredService<ReportService>();
            var t = await reports.GetTemplateAsync("CustomerList");
            Assert.Equal("DANH SÁCH KHÁCH HÀNG THỬ", t.Title);
            Assert.Equal(["Người lập"], t.Signatures);
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            Assert.True(await db.AuditLogs.AnyAsync(a => a.Entity == nameof(ReportTemplate) && a.Key == "CustomerList" && a.Reason == "Thử mẫu"));
        }
        finally
        {
            using var scope = app.Factory.Services.CreateScope();
            await scope.ServiceProvider.GetRequiredService<ReportTemplateService>().ResetAsync("CustomerList");
        }
    }

    [Fact]
    public void A13_config_table_in_business_rules_matches_default_settings()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "FieldSalesDms.sln"))) dir = dir.Parent;
        Assert.NotNull(dir);
        var md = File.ReadAllText(Path.Combine(dir!.FullName, "docs", "business-rules.md"));
        var start = md.IndexOf("\n## Cấu hình", StringComparison.Ordinal);
        Assert.True(start > 0);
        var end = md.IndexOf("\n## ", start + 5, StringComparison.Ordinal);
        var section = end > 0 ? md[start..end] : md[start..];
        var keys = section.Split('\n').Where(l => l.StartsWith("| `"))
            .SelectMany(l => Regex.Matches(l.Split('|')[1], "`([A-Za-z]+)`").Select(m => m.Groups[1].Value))
            .ToHashSet();
        Assert.Equal(DefaultSettings.All.Select(d => d.Key).Order(), keys.Order());
    }
}
