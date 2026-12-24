using System.Net;
using FieldSalesDms.Tests.M4;
using FieldSalesDms.Web.Domain;
using FieldSalesDms.Web.Services;
using static FieldSalesDms.Tests.M6b.M6bKit;

namespace FieldSalesDms.Tests.M6b;

/// <summary>Thanh phiên trên mọi màn văn phòng (BR-176). Năm 2050 (cùng kỳ 12/2049), mỗi test tháng hoặc ngày riêng vì số nhớ 60 giây theo ngày.</summary>
[Collection(nameof(AppCollection))]
public class SessionBarTests(AppFixture app)
{
    private const int Y = 2050;

    private async Task<string> PageAsync(string phone, string url)
    {
        var c = await app.ClientAsync(phone);
        var r = await c.GetAsync(url);
        Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        return WebUtility.HtmlDecode(await r.Content.ReadAsStringAsync());
    }

    private async Task SellAsync(int? branchId, DateOnly day, int qty)
    {
        var rep = await app.NewRepAsync(branchId);
        var o = await app.NewOutletAtAsync(rep.Id);
        await app.InsertVisitAsync(rep.Id, o, lines: [((await app.NewProductAsync()).Id, qty)], visitedAtUtc: Vn(day.Year, day.Month, day.Day));
    }

    [Fact]
    public async Task BR176_session_bar_on_every_office_page()
    {
        using var _ = app.Clock.Freeze(Vn(Y, 12, 15));
        var (index, total) = SessionStockService.WorkingDays(Y, 12, new DateOnly(Y, 12, 15));
        foreach (var (phone, url) in new[] { (Admin, "/admin"), (Admin, "/admin/settings"), (Admin, "/admin/audit"), (Supervisor, "/admin"), (Supervisor, "/admin/settings"), (Analyst, "/admin/ho-so"), (Analyst, "/admin/luu-tru") })
        {
            var html = await PageAsync(phone, url);
            Assert.Contains("Phiên tháng 12/2050", html);
            Assert.Contains("Đang chạy", html);
            Assert.Contains($"Ngày làm việc {index}/{total}", html);
            Assert.Contains("href=\"/admin/phien-thang\"", html);
        }
    }

    [Fact]
    public async Task BR176_session_bar_compares_with_same_day_last_year()
    {
        await SellAsync(null, new DateOnly(Y, 12, 5), 5200);
        await SellAsync(null, new DateOnly(Y - 1, 12, 6), 5000);
        using var _ = app.Clock.Freeze(Vn(Y, 12, 16));
        var html = await PageAsync(Admin, "/admin/settings");
        Assert.Contains("5.200", html);
        Assert.Contains("+4% so cùng kỳ", html);
    }

    [Fact]
    public async Task BR51_session_bar_whole_department_for_supervisor_and_BR183_without_last_year()
    {
        await SellAsync(app.BranchAId, new DateOnly(Y, 11, 5), 300);
        await SellAsync(app.BranchBId, new DateOnly(Y, 11, 6), 900);
        using var _ = app.Clock.Freeze(Vn(Y, 11, 20));
        var sup = await PageAsync(SupervisorA, "/admin/settings");
        Assert.Contains("Đã bán <b class=\"num\">1.200</b> bao", sup);
        Assert.Contains("Chưa đủ 1 năm dữ liệu để so cùng kỳ", sup);
        Assert.Contains("Đã bán <b class=\"num\">1.200</b> bao", await PageAsync(Admin, "/admin/settings"));
    }

    [Fact]
    public async Task BR176_session_bar_shows_closing_note_while_previous_closing()
    {
        await app.AddSessionAsync(Y, 9, SessionStatus.Open);
        using var _ = app.Clock.Freeze(Vn(Y, 10, 3));
        var html = await PageAsync(Admin, "/admin/settings");
        Assert.Contains("Phiên tháng 10/2050", html);
        Assert.Contains("Phiên 9/2050: Đối chiếu tháng", html);
    }

    [Fact]
    public async Task BR176_session_bar_not_on_field_pages()
    {
        var c = await app.ClientAsync("0912000004");
        var html = await c.GetStringAsync("/field");
        Assert.DoesNotContain("class=\"sess\"", html);
        Assert.DoesNotContain("Phiên tháng", html);
    }
}
