using FieldSalesDms.Tests.M5;
using FieldSalesDms.Web.Domain;
using FieldSalesDms.Web.Services;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.DependencyInjection;
using static FieldSalesDms.Tests.M6.KpiScenario;

namespace FieldSalesDms.Tests.M6;

/// <summary>Ô tìm nhanh, số đỏ của Tổng hợp, menu sáng ở trang con, thẻ Sản phẩm, lọc Đội ngũ.</summary>
[Collection(nameof(AppCollection))]
public class OfficeShellTests(AppFixture app)
{
    private Task<IReadOnlyList<QuickGroup>> FindAsync(Guid user, string q, IReadOnlyList<NavMenu.Item>? menu = null) =>
        app.AsAsync<QuickSearchService, IReadOnlyList<QuickGroup>>(user, (f, s) => f.SearchAsync(s, q, menu ?? NavMenu.For(s.Role, s.Perms)));

    [Fact]
    public async Task BR53_search_returns_people_only_to_roles_that_open_profiles()
    {
        var k = await TravelKit.CreateAsync(app, day: false);
        var phone = k.Rep.PhoneNumber!;
        var admin = await FindAsync(await app.UserIdAsync(M6Kit.Admin), phone);
        Assert.Contains(admin, g => g.Title == "Chuyên viên" && g.Hits.Any(h => h.Href == $"/admin/doi-ngu/{k.Rep.Id}"));
        Assert.DoesNotContain(await FindAsync(await app.UserIdAsync(M6Kit.Analyst), phone), g => g.Title == "Chuyên viên");
    }

    [Fact]
    public async Task BR92_search_ignores_accents_and_needs_two_letters()
    {
        var admin = await app.UserIdAsync(M6Kit.Admin);
        Assert.Contains(await FindAsync(admin, "doi ngu"), g => g.Title == "Màn hình" && g.Hits.Any(h => h.Href == "/admin/doi-ngu"));
        // Dưới 2 chữ: chỉ gợi ý màn hình, chưa tìm dữ liệu
        Assert.All(await FindAsync(admin, "a"), g => Assert.Equal("Màn hình", g.Title));
        Assert.All(await FindAsync(admin, "  "), g => Assert.Equal("Màn hình", g.Title));
    }

    [Fact]
    public async Task Analyst_badge_counts_pending_receipts()
    {
        var analyst = await app.UserIdAsync(M6Kit.Analyst);
        async Task<int> PendingAsync()
        {
            app.Factory.Services.GetRequiredService<IMemoryCache>().Remove(MenuBadgeService.Key(analyst));
            return (await app.AsAsync<MenuBadgeService, IReadOnlyDictionary<string, int>>(analyst, (b, _) => b.ForCurrentUserAsync()))["/admin/duyet-phieu-nhan"];
        }
        var k = await TravelKit.CreateAsync(app, day: false);
        var before = await PendingAsync();
        await app.ReceiptAsync(k.Rep.Id, await app.NewDistributorAsync(k.BranchId), Vn(TravelKit.Day, 7), (k.ProductId, 100));
        Assert.Equal(before + 1, await PendingAsync());
    }

    [Theory]
    [InlineData("/admin/tong-quan", "Điều hành")]
    [InlineData("/admin/diem-ban/danh-sach", "Điều hành")]
    [InlineData("/admin/san-pham", "Thị trường")]
    [InlineData("/admin/phien-thang/2026/12", "Số liệu ngày")]
    [InlineData("/admin/audit", "Nhật ký sửa đổi")]
    [InlineData("/admin/ke-hoach", "Đội ngũ")]
    [InlineData("/admin/distributors/5", "Hàng hóa")]
    [InlineData("/admin/bao-cao/phan-tich", "Báo cáo")]
    [InlineData("/admin/catalog", "Thiết lập")]
    public void Admin_menu_lights_exactly_one_item(string path, string title) => Assert.Equal(title, Assert.Single(NavMenu.Admin, i => i.IsOn(path)).Title);

    [Fact]
    public void Report_tabs_do_not_repeat_trend_for_admin_who_has_it_under_market()
    {
        static System.Security.Claims.ClaimsPrincipal As(string role) => new(new System.Security.Claims.ClaimsIdentity([new(System.Security.Claims.ClaimTypes.Role, role)], "test"));
        Assert.DoesNotContain(NavMenu.ReportTabsFor(As(AppRoles.Admin)), t => t.Href == "/admin/dien-bien");
        Assert.Contains(NavMenu.ReportTabsFor(As(AppRoles.Supervisor)), t => t.Href == "/admin/dien-bien");
    }

    [Fact]
    public void Outlet_tabs_have_one_list_that_covers_both_views()
    {
        Assert.Equal(5, NavMenu.OutletTabs.Count);
        Assert.Equal("Danh sách", Assert.Single(NavMenu.OutletTabs, t => t.IsOn("/admin/outlets")).Title);
        Assert.Contains(NavMenu.OutletTabs, t => t.Title == "Danh sách" && t.IsOn("/admin/diem-ban/danh-sach"));
    }

    [Fact]
    public async Task BR196_product_card_counts_buyers_and_rebuy_days()
    {
        var k = await TravelKit.CreateAsync(app, day: false);
        var day = new DateOnly(2026, 11, 10);
        await k.VisitAsync(k.Outlets[0], Vn(day, 8), 10);
        await k.VisitAsync(k.Outlets[0], Vn(day, 15), 5); // cùng ngày: vẫn là một ngày mua
        await k.VisitAsync(k.Outlets[1], Vn(day, 9), 20);
        await k.VisitAsync(k.Outlets[1], Vn(day.AddDays(-10), 9), 4);
        using var _ = app.Clock.Freeze(Vn(day, 18));
        var f = (await app.AsAdminAsync<ProductOverviewService, ProductOverview>((p, s) => p.GetAsync(s, k.ProductId, day))).Focus!;
        Assert.Equal((35, 2, 50m, 35 * 25_000m), (f.Card.Qty, f.Buyers, f.RepeatPct, f.Revenue));
    }

    [Fact]
    public void Team_filter_combines_province_status_and_search()
    {
        static TeamMember M(string name, int province, int qty, string? grade) => new(Guid.NewGuid(), name, "0900", province, "Tỉnh", "Phân hiệu", null, qty == 0 ? ["Chưa bán"] : []) { TodayQty = qty, Grade = grade };
        TeamMember[] all = [M("Võ Đức Thịnh", 1, 0, "A"), M("Hồ Ngọc Mai", 1, 20, "B"), M("Lê Hoàng Nam", 2, 0, "C")];
        Assert.Equal(["Võ Đức Thịnh"], TeamService.Pick(all, 1, false, null, "chua-ban").Select(m => m.FullName));
        Assert.Equal(["Hồ Ngọc Mai"], TeamService.Pick(all, null, false, "mai", "B").Select(m => m.FullName));
        Assert.Empty(TeamService.Pick(all, 2, false, "mai"));
        Assert.Equal("VT", all[0].Initials);
    }
}
