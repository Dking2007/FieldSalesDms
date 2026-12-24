using System.Text.RegularExpressions;
using FieldSalesDms.Tests.M4;
using FieldSalesDms.Tests.M5;
using FieldSalesDms.Web.Domain;
using FieldSalesDms.Web.Services;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.DependencyInjection;
using static FieldSalesDms.Tests.M4.M4Data;

namespace FieldSalesDms.Tests.M6;

/// <summary>Số đỏ trên menu Giám sát (navigation.md mục 1) và lối vào màn trực tiếp từ trang Việc cần làm (M6 Task 15).</summary>
[Collection(nameof(AppCollection))]
public class MenuBadgeTests(AppFixture app)
{
    private async Task<(int Commune, AppUser Rep, AppUser Sup)> SetupAsync()
    {
        var b = await app.NewBranchAsync();
        await TodoTests.IsolateAsync(app, b);
        var rep = await app.NewRepAsync(b);
        var (_, commune) = await app.NewAreaAsync(b, rep.Id);
        return (commune, rep, await app.NewSupervisorAsync(b));
    }

    private async Task<int> OutletAsync(AppUser rep, int commune, string name, bool verified = true)
    {
        var (lat, lng) = VerificationTests.Spot();
        return await app.NewOutletAtAsync(rep.Id, commune, lat, lng, name, verified: verified);
    }

    private Task RequestAsync(int outletId, Guid repId) => app.Db(async db =>
    {
        db.OutletChangeRequests.Add(new OutletChangeRequest
        {
            OutletId = outletId, RequestedById = repId, RequestedAtUtc = Now.AddHours(-2), Kind = ChangeRequestKind.Edit, Status = ChangeRequestStatus.Pending,
            Changes = """{"OwnerName":{"Old":null,"New":"Chị Hoa"}}""",
        });
        return await db.SaveChangesAsync();
    });

    private static int? Badge(string html)
    {
        var m = Regex.Match(html, "<a href=\"/admin\"[^>]*>.*?Việc cần làm(?:<b class=\"nav-n\"[^>]*>(\\d+)</b>)?</a>", RegexOptions.Singleline);
        Assert.True(m.Success, "Không thấy mục Việc cần làm");
        return m.Groups[1].Success ? int.Parse(m.Groups[1].Value) : null;
    }

    private async Task<int> CountAsync(AppUser sup) => await app.AsUser<TodoService, int>(sup.Id, (t, _) => t.CountAsync());

    private void ClearCache(Guid userId) => app.Factory.Services.GetRequiredService<IMemoryCache>().Remove(MenuBadgeService.Key(userId));

    [Fact]
    public async Task Supervisor_menu_shows_todo_badge()
    {
        var (commune, rep, sup) = await SetupAsync();
        using var _ = app.Clock.Freeze(Now);
        var before = await CountAsync(sup);
        await OutletAsync(rep, commune, "Chưa xác minh 1", verified: false);
        await OutletAsync(rep, commune, "Chưa xác minh 2", verified: false);
        await RequestAsync(await OutletAsync(rep, commune, "Có đề xuất"), rep.Id);
        Assert.Equal(before + 3, await CountAsync(sup));

        var c = await app.ClientAsync(sup.PhoneNumber!);
        Assert.Equal(before + 3, Badge(await c.GetStringAsync("/admin/diem-ban")));
        var admin = await app.ClientAsync(M6Kit.Admin);
        Assert.DoesNotContain("nav-n", await admin.GetStringAsync("/admin/tong-quan"));
    }

    [Fact]
    public async Task Menu_badge_is_cached_for_60_seconds()
    {
        var (commune, rep, sup) = await SetupAsync();
        using var _ = app.Clock.Freeze(Now);
        await OutletAsync(rep, commune, "Chưa xác minh 1", verified: false);
        var c = await app.ClientAsync(sup.PhoneNumber!);
        var first = Badge(await c.GetStringAsync("/admin/diem-ban"));
        Assert.NotNull(first);
        await OutletAsync(rep, commune, "Chưa xác minh 2", verified: false);
        Assert.Equal(first, Badge(await c.GetStringAsync("/admin/diem-ban"))); // trong 60 giây vẫn số cũ
        ClearCache(sup.Id);
        Assert.Equal(first + 1, Badge(await c.GetStringAsync("/admin/diem-ban")));
    }

    [Fact]
    public async Task BR144_supervisor_home_links_to_live_map()
    {
        var (_, _, sup) = await SetupAsync();
        var c = await app.ClientAsync(sup.PhoneNumber!);
        var home = await c.GetStringAsync("/admin");
        Assert.Contains("href=\"/admin/truc-tiep\"", home);
        Assert.Contains("Bản đồ trực tiếp", home);
        var analyst = await app.ClientAsync(M6Kit.Analyst);
        Assert.DoesNotContain("href=\"/admin/truc-tiep\"", await analyst.GetStringAsync("/admin/ho-so"));
    }
}
