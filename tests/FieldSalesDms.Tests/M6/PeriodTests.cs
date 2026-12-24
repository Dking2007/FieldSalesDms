using FieldSalesDms.Web.Services;
using FieldSalesDms.Web.Domain;

namespace FieldSalesDms.Tests.M6;

public class PeriodTests
{
    private static readonly DateOnly Today = new(2026, 12, 15);

    [Fact]
    public void Period_parse_month_from_query()
    {
        var p = Period.Parse("thang", "2026-11-15", Today);
        Assert.Equal(PeriodKind.Month, p.Kind);
        Assert.Equal(new DateOnly(2026, 11, 1), p.From);
        Assert.Equal(new DateOnly(2026, 11, 30), p.To);
        Assert.Equal("Tháng 11/2026", p.Label);
        Assert.Equal("ky=thang&ngay=2026-11-01", p.Query);
    }

    [Fact]
    public void Period_week_starts_monday()
    {
        var p = Period.Parse("tuan", "2026-11-15", Today); // Chủ nhật
        Assert.Equal(new DateOnly(2026, 11, 9), p.From);
        Assert.Equal(new DateOnly(2026, 11, 15), p.To);
        Assert.Equal("Tuần 46/2026", p.Label);
    }

    [Fact]
    public void Period_previous_and_same_last_year()
    {
        var march = Period.Parse("thang", "2026-03-10", Today);
        var feb = march.Previous();
        Assert.Equal((new DateOnly(2026, 2, 1), new DateOnly(2026, 2, 28)), (feb.From, feb.To));
        var leap = Period.Parse("thang", "2028-02-29", Today).SameLastYear();
        Assert.Equal((new DateOnly(2027, 2, 1), new DateOnly(2027, 2, 28)), (leap.From, leap.To));
        var q = Period.Parse("quy", "2026-11-15", Today);
        Assert.Equal((new DateOnly(2026, 10, 1), new DateOnly(2026, 12, 31), "Quý 4/2026"), (q.From, q.To, q.Label));
        Assert.Equal(new DateOnly(2026, 7, 1), q.Previous().From);
        var y = Period.Parse("nam", "2026-11-15", Today);
        Assert.Equal((new DateOnly(2026, 1, 1), new DateOnly(2026, 12, 31), "Năm 2026"), (y.From, y.To, y.Label));
        var d = Period.Parse("ngay", "2026-03-01", Today);
        Assert.Equal(new DateOnly(2026, 2, 28), d.Previous().From);
    }

    [Fact]
    public void Period_defaults_to_current_month_when_query_missing()
    {
        var p = Period.Parse(null, null, Today);
        Assert.Equal((PeriodKind.Month, new DateOnly(2026, 12, 1), new DateOnly(2026, 12, 31)), (p.Kind, p.From, p.To));
        var bad = Period.Parse("xyz", "khong-phai-ngay", Today);
        Assert.Equal(new DateOnly(2026, 12, 1), bad.From);
    }

    [Fact]
    public void Period_to_date_cuts_end_at_as_of()
    {
        var p = Period.Parse("thang", "2026-12-01", Today).ToDate(Today);
        Assert.Equal((new DateOnly(2026, 12, 1), Today), (p.From, p.To));
    }
}

[Collection(nameof(AppCollection))]
public class PageChromeTests(AppFixture app)
{
    [Fact]
    public async Task Admin_settings_shows_tabs_by_permission_without_the_audit_log()
    {
        var admin = await app.ClientAsync("0912000001");
        var html = await admin.GetStringAsync("/admin/settings");
        Assert.Contains("Trọng số KPI", html);
        Assert.DoesNotContain(SettingsTabs.For(Perm.All.Select(p => p.Key).ToHashSet()), t => t.Href == "/admin/audit"); // Nhật ký có mục riêng ở menu trái

        var sup = await app.ClientAsync("0912000002");
        var sHtml = await sup.GetStringAsync("/admin/settings");
        Assert.DoesNotContain("Trọng số KPI", sHtml);
    }

    [Fact]
    public void Chart_js_is_vendored_and_listed_in_libman()
    {
        var root = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "../../../../../src/FieldSalesDms.Web"));
        Assert.True(File.Exists(Path.Combine(root, "wwwroot/lib/chartjs/dist/chart.umd.min.js")));
        Assert.Contains("chart.js@4", File.ReadAllText(Path.Combine(root, "libman.json")));
    }

    [Fact]
    public async Task Chart_js_is_not_loaded_in_field_area()
    {
        var c = await app.ClientAsync("0912000004");
        Assert.DoesNotContain("chart.umd", await c.GetStringAsync("/field"), StringComparison.OrdinalIgnoreCase);
    }
}
