using System.Net;
using FieldSalesDms.Tests.M4;
using FieldSalesDms.Web.Jobs;
using FieldSalesDms.Web.Services.Insights;

namespace FieldSalesDms.Tests.Insights;

/// <summary>Màn Thị trường (A30, M7b Task 10, BR-221, BR-114, BR-183, BR-213).</summary>
[Collection(nameof(AppCollection))]
public class MarketPageTests(AppFixture app)
{
    private const string Url = "/admin/thi-truong", AdminPhone = "0912000001", SupervisorPhone = "0912000002", AnalystPhone = "0912000003", RepPhone = "0912000004";
    private static readonly DateOnly Today = new(2040, 5, 16);

    [Fact]
    public async Task A30_admin_sees_four_tabs_and_menu_points_to_market()
    {
        var html = await (await app.ClientAsync(AdminPhone)).GetStringAsync(Url);
        foreach (var tab in new[] { "Theo thời gian và khu vực", "Sản phẩm", "Diễn biến tuần", "Nhóm điểm bán" }) Assert.Contains(tab, html);
        Assert.Contains($"href=\"{Url}\"", html);
        Assert.DoesNotContain("/admin/s/thi-truong", html);
        Assert.Contains("Cách tính các số này", html);
    }

    [Fact]
    public async Task BR213_analyst_allowed_supervisor_and_rep_denied()
    {
        Assert.Equal(HttpStatusCode.OK, (await (await app.ClientAsync(AnalystPhone)).GetAsync(Url)).StatusCode);
        Assert.Contains($"href=\"{Url}\"", await (await app.ClientAsync(AnalystPhone)).GetStringAsync("/admin/ho-so"));
        Assert.NotEqual(HttpStatusCode.OK, (await (await app.ClientAsync(SupervisorPhone)).GetAsync(Url)).StatusCode);
        Assert.NotEqual(HttpStatusCode.OK, (await (await app.ClientAsync(RepPhone)).GetAsync(Url)).StatusCode);
        Assert.NotEqual(HttpStatusCode.OK, (await (await app.ClientAsync(SupervisorPhone)).GetAsync(Url + "/nhom-diem-ban")).StatusCode);
    }

    [Fact]
    public async Task BR114_market_pages_never_show_target_word()
    {
        var c = await app.ClientAsync(AdminPhone);
        Assert.DoesNotContain("chỉ tiêu", (await c.GetStringAsync(Url)).ToLowerInvariant());
        Assert.DoesNotContain("chỉ tiêu", (await c.GetStringAsync(Url + "/nhom-diem-ban")).ToLowerInvariant());
    }

    [Fact]
    public async Task A30_chart_js_only_on_chart_pages()
    {
        var c = await app.ClientAsync(AdminPhone);
        Assert.Contains("/lib/chartjs/", await c.GetStringAsync(Url));
        Assert.DoesNotContain("/lib/chartjs/", await c.GetStringAsync("/admin/settings"));
    }

    [Fact]
    public async Task BR183_area_without_sales_shows_not_enough_data()
    {
        var rep = await app.NewRepAsync();
        var html = await (await app.ClientAsync(AdminPhone)).GetStringAsync($"{Url}?kv={ForecastService.RepKey(rep.Id)}");
        Assert.Contains("Chưa đủ dữ liệu", html);
        Assert.Equal(HttpStatusCode.NotFound, (await (await app.ClientAsync(AdminPhone)).GetAsync($"{Url}?kv=r{Guid.NewGuid():N}")).StatusCode);
    }

    [Fact]
    public async Task BR221_table_and_excel_match_and_bars_open_child_period()
    {
        using var _ = app.Clock.Freeze(Today.ToDateTime(new TimeOnly(3, 0), DateTimeKind.Utc));
        var rep = await app.NewRepAsync();
        var p = (await app.NewProductAsync()).Id;
        var o = await app.OutletAsync(rep.Id);
        for (var d = new DateOnly(2040, 1, 2); d < Today; d = d.AddDays(7)) await app.SellAsync(rep.Id, o, d, (p, 1234));
        await app.RunJobAsync<SalesCubeJob>(Today);
        var c = await app.ClientAsync(AdminPhone);
        var key = ForecastService.RepKey(rep.Id);

        var html = await c.GetStringAsync($"{Url}?kv={key}&cap=nam&ngay=2040-01-01");
        Assert.Contains("1.234", html); // số kiểu Việt Nam
        Assert.Contains($"cap=thang&amp;ngay=2040-03-01", html); // cột tháng 3 mở tháng 3
        Assert.Contains($"Số đã bán đến hết 15/05/2040", html);
        // BR-221, 222: ghi rõ mốc cắt hôm qua, khác thanh phiên tháng tính cả hôm nay
        Assert.Contains("Số đã bán đến hết 15/05/2040 (hôm qua), chưa gồm hôm nay", System.Net.WebUtility.HtmlDecode(html));
        Assert.Contains("Thanh phiên tháng tính cả phần bán hôm nay", System.Net.WebUtility.HtmlDecode(html));

        var excel = await c.GetAsync($"{Url}?handler=Excel&kv={key}&cap=nam&ngay=2040-01-01");
        Assert.Equal(HttpStatusCode.OK, excel.StatusCode);
        Assert.Equal("application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", excel.Content.Headers.ContentType!.MediaType);
    }
}
