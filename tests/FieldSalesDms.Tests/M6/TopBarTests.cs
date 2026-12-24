using FieldSalesDms.Tests.M4;
using FieldSalesDms.Tests.M5;
using FieldSalesDms.Web.Domain;
using FieldSalesDms.Web.Services;
using static FieldSalesDms.Tests.M4.M4Data;

namespace FieldSalesDms.Tests.M6;

/// <summary>Thanh trên văn phòng: ô tìm nhanh Ctrl K (navigation.md mục Báo cáo) và chuông gom việc đang chờ.</summary>
[Collection(nameof(AppCollection))]
public class TopBarTests(AppFixture app)
{
    private async Task<(int Commune, AppUser Rep, AppUser Sup)> SetupAsync()
    {
        var b = await app.NewBranchAsync();
        await TodoTests.IsolateAsync(app, b);
        var rep = await app.NewRepAsync(b);
        var (_, commune) = await app.NewAreaAsync(b, rep.Id);
        return (commune, rep, await app.NewSupervisorAsync(b));
    }

    private Task<IReadOnlyList<QuickGroup>> SearchAsync(Guid userId, string q, IReadOnlyList<NavMenu.Item> menu) =>
        app.AsUser<QuickSearchService, IReadOnlyList<QuickGroup>>(userId, (svc, s) => svc.SearchAsync(s, q, menu));

    [Fact]
    public async Task BR92_quick_search_finds_outlets_and_reps_without_accents()
    {
        var (commune, rep, sup) = await SetupAsync();
        var tag = TestData.Unique();
        var (lat, lng) = VerificationTests.Spot();
        var outletId = await app.NewOutletAtAsync(rep.Id, commune, lat, lng, $"Tạp hóa Hưởng {tag}");

        var groups = await SearchAsync(sup.Id, $"tap hoa huong {tag}", NavMenu.Supervisor);
        var outlets = Assert.Single(groups, g => g.Title == "Điểm bán");
        Assert.Contains(outlets.Hits, h => h.Href == $"/admin/diem-ban/{outletId}");

        var byPhone = await SearchAsync(sup.Id, rep.UserName!, NavMenu.Supervisor);
        Assert.Contains(Assert.Single(byPhone, g => g.Title == "Chuyên viên").Hits, h => h.Href == $"/admin/doi-ngu/{rep.Id}");
    }

    [Fact]
    public async Task Quick_search_only_offers_screens_in_the_users_menu()
    {
        var (_, _, sup) = await SetupAsync();
        var supHits = (await SearchAsync(sup.Id, "duyet phieu nhan", NavMenu.Supervisor)).SelectMany(g => g.Hits);
        Assert.DoesNotContain(supHits, h => h.Href == "/admin/duyet-phieu-nhan");

        var analyst = await app.UserIdAsync(M6Kit.Analyst);
        var analystHits = (await SearchAsync(analyst, "duyet phieu nhan", NavMenu.Analyst)).SelectMany(g => g.Hits);
        Assert.Contains(analystHits, h => h.Href == "/admin/duyet-phieu-nhan");
    }

    [Fact]
    public async Task Quick_search_endpoint_returns_result_list_for_office()
    {
        var c = await app.ClientAsync(M6Kit.Analyst);
        var html = await c.GetStringAsync("/admin/tim?q=ho%20so");
        Assert.Contains("Hồ sơ cần xử lý", html);
        Assert.DoesNotContain("<html", html);
    }

    [Fact]
    public async Task BR219_bell_only_repeats_existing_todo_counts()
    {
        var (commune, rep, sup) = await SetupAsync();
        using var _ = app.Clock.Freeze(Now);
        var (lat, lng) = VerificationTests.Spot();
        await app.NewOutletAtAsync(rep.Id, commune, lat, lng, "Chưa xác minh chuông", verified: false);

        var todo = await app.AsUser<TodoService, IReadOnlyList<TodoGroup>>(sup.Id, (t, _) => t.ForSupervisorAsync());
        var bell = await app.AsUser<BellService, IReadOnlyList<BellItem>>(sup.Id, (b, s) => b.BuildAsync(s));
        Assert.Equal(todo.Sum(g => g.Count), bell.Sum(b => b.Count));
        Assert.Equal(todo.Select(g => g.Href), bell.Select(b => b.Href));
        Assert.Contains(bell, b => b.Title == TodoService.Titles[TodoKind.UnverifiedOutlets] && b.Count >= 1);
    }

    [Fact]
    public async Task Bell_list_loads_on_demand_not_on_every_page()
    {
        var c = await app.ClientAsync(M6Kit.Admin);
        var page = System.Net.WebUtility.HtmlDecode(await c.GetStringAsync("/admin/audit"));
        Assert.Contains("hx-get=\"/admin/tim?handler=Bell\"", page);
        Assert.DoesNotContain("class=\"shn\"", page);
        var list = System.Net.WebUtility.HtmlDecode(await c.GetStringAsync("/admin/tim?handler=Bell"));
        Assert.Contains("Việc đang chờ", list);
        Assert.DoesNotContain("<html", list);
    }
}
