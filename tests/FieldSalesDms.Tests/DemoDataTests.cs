using FieldSalesDms.Web.Data;
using FieldSalesDms.Web.Domain;
using FieldSalesDms.Web.Services;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace FieldSalesDms.Tests;

[Collection(nameof(AppCollection))]
public class DemoDataTests(AppFixture app)
{
    private static async Task Run(WebApplicationFactory<Program> factory, Func<DemoDataService, AppDbContext, Task> act)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        await act(scope.ServiceProvider.GetRequiredService<DemoDataService>(), scope.ServiceProvider.GetRequiredService<AppDbContext>());
    }

    [Fact]
    public async Task BR182_production_starts_empty_and_refuses_demo_data()
    {
        await using var factory = app.NewApp("Production", ("Demo:Enabled", "true"), ("Seed:DevUsers:0:Phone", "0911222333"), ("Seed:DevUsers:0:Password", AppFixture.Password), ("Seed:DevUsers:0:Role", AppRoles.Rep));
        await Run(factory, async (demo, db) =>
        {
            var e = await Assert.ThrowsAsync<InvalidOperationException>(demo.LoadAsync);
            Assert.Equal("Dữ liệu demo chỉ nạp ở máy phát triển hoặc máy chạy thử, không nạp vào bản vận hành.", e.Message);
            Assert.Equal(0, await db.Users.CountAsync() + await db.Branches.CountAsync() + await db.Outlets.CountAsync() + await db.Distributors.CountAsync() + await db.Products.CountAsync());
            Assert.Equal((4, 6), (await db.Roles.CountAsync(), await db.NoSaleReasons.CountAsync()));
            Assert.True(await db.Settings.AnyAsync() && await db.Communes.AnyAsync());
        });
    }

    [Fact]
    public async Task BR182_demo_data_needs_switch_and_loads_once_in_development()
    {
        await using (var off = app.NewApp("Development"))
            await Run(off, (demo, _) => Assert.ThrowsAsync<InvalidOperationException>(demo.LoadAsync));

        await using var on = app.NewApp("Development", ("Demo:Enabled", "true"));
        await Run(on, async (demo, db) =>
        {
            var r = await demo.LoadAsync();
            Assert.True(r.Created > 0, r.Message);
            // Danh mục thử chỉ có Lạng Sơn và Ninh Bình: 2 phân hiệu, mỗi phân hiệu 2 khu vực
            Assert.Equal((2, 4, 4, 2 * DemoDataService.OutletsPerSite), (await db.Branches.CountAsync(), await db.SalesAreas.CountAsync(), await db.Products.CountAsync(), await db.Outlets.CountAsync(o => o.Latitude != null)));
            Assert.False(await db.Users.AnyAsync(u => u.PasswordHash != null));
            // Đủ hơn 52 tuần phiếu đơn để so cùng kỳ (BR-183)
            Assert.True(await db.Visits.MinAsync(v => v.BusinessDate) <= (await db.Visits.MaxAsync(v => v.BusinessDate)).AddDays(-7 * 52));
            Assert.Equal(new DemoResult(0, "Đã có dữ liệu demo."), await demo.LoadAsync());
        });
    }

    [Fact]
    public async Task BR182_demo_creates_its_own_demo_communes_when_the_commune_list_is_empty()
    {
        var empty = Path.Combine(AppContext.BaseDirectory, "Fixtures", "geo-no-communes");
        await using var on = app.NewApp("Development", ("Demo:Enabled", "true"), ("Seed:GeoFolder", empty));
        await Run(on, async (demo, db) =>
        {
            Assert.False(await db.Communes.AnyAsync());
            var r = await demo.LoadAsync();
            Assert.True(r.Created > 0, r.Message);
            var communes = await db.Communes.Include(c => c.Province).ToListAsync();
            Assert.Equal(2 * DemoDataService.CommunesPerSite, communes.Count);
            Assert.All(communes, c => Assert.True(c.Code.StartsWith("DEMO") && c.Name.EndsWith("(demo)") && c.Province.Name is "Lạng Sơn" or "Ninh Bình"));
            Assert.Equal(2 * DemoDataService.OutletsPerSite, await db.Outlets.CountAsync());
            Assert.Equal(2 * DemoDataService.CommunesPerSite, await db.SalesAreaCommunes.CountAsync());
            Assert.True(await db.DistributorShipments.AnyAsync() && await db.StockReceipts.AnyAsync() && await db.Visits.AnyAsync(v => v.Result == VisitResult.Sold));
            // Chứng từ demo không bán quá hàng trên tay (BR-24)
            var received = await db.StockReceiptLines.GroupBy(l => new { l.StockReceipt.RepId, l.ProductId }).Select(g => new { g.Key.RepId, g.Key.ProductId, Qty = g.Sum(l => l.Quantity) }).ToListAsync();
            var sold = await db.VisitLines.GroupBy(l => new { l.Visit.RepId, l.ProductId }).Select(g => new { g.Key.RepId, g.Key.ProductId, Qty = g.Sum(l => l.Quantity) }).ToListAsync();
            Assert.All(sold, x => Assert.True(x.Qty <= received.Single(r => r.RepId == x.RepId && r.ProductId == x.ProductId).Qty));
        });

        // Bản vận hành vẫn bị chặn trước khi tạo gì (BR-182)
        await using var prod = app.NewApp("Production", ("Demo:Enabled", "true"), ("Seed:GeoFolder", empty));
        await Run(prod, async (demo, db) =>
        {
            await Assert.ThrowsAsync<InvalidOperationException>(demo.LoadAsync);
            Assert.False(await db.Communes.AnyAsync());
        });
    }

    [Fact]
    public async Task BR182_demo_gives_the_dev_rep_account_an_area_with_outlets_documents_and_week_plans()
    {
        await using var on = app.NewApp("Development", ("Demo:Enabled", "true"),
            ("Seed:DevUsers:0:Phone", "0912000002"), ("Seed:DevUsers:0:Password", AppFixture.Password), ("Seed:DevUsers:0:Role", AppRoles.Supervisor),
            ("Seed:DevUsers:1:Phone", "0912000004"), ("Seed:DevUsers:1:Password", AppFixture.Password), ("Seed:DevUsers:1:Name", "Chuyên viên (demo)"), ("Seed:DevUsers:1:Role", AppRoles.Rep));
        await Run(on, async (demo, db) =>
        {
            Assert.True((await demo.LoadAsync()).Created > 0);
            var rep = await db.Users.SingleAsync(u => u.UserName == "0912000004");
            var area = await db.SalesAreaAssignments.Include(a => a.SalesArea).SingleAsync(a => a.RepId == rep.Id);
            Assert.Equal(area.SalesArea.BranchId, rep.BranchId!.Value);
            // Thay chuyên viên demo đầu tiên: mỗi khu vực vẫn đúng một người phụ trách
            Assert.Equal(await db.SalesAreas.CountAsync(), await db.SalesAreaAssignments.CountAsync());
            Assert.False(await db.Users.AnyAsync(u => u.UserName == "0900000200"));
            Assert.True(await db.Outlets.CountAsync(o => o.AssignedRepId == rep.Id) > 0);
            Assert.True(await db.StockReceipts.AnyAsync(r => r.RepId == rep.Id) && await db.Visits.AnyAsync(v => v.RepId == rep.Id && v.Result == VisitResult.Sold));

            // Kế hoạch tuần đã trình (BR-10); ngày đi bán có xã, điểm dự kiến là điểm của chính chuyên viên, trong xã đã chọn của ngày
            var plans = await db.WeeklyPlans.Include(p => p.Days).ThenInclude(d => d.Communes).Include(p => p.Days).ThenInclude(d => d.Outlets)
                .Where(p => p.RepId == rep.Id).ToListAsync();
            Assert.Contains(plans, p => p.Status == PlanStatus.Submitted && p.Days.Count > 0);
            Assert.All(plans.SelectMany(p => p.Days).Where(d => d.DayType == PlanDayType.Field), d => Assert.NotEmpty(d.Communes));
            var mine = await db.Outlets.Where(o => o.AssignedRepId == rep.Id).ToDictionaryAsync(o => o.Id, o => o.CommuneId);
            Assert.All(plans.SelectMany(p => p.Days).SelectMany(d => d.Outlets.Select(o => (d, o.OutletId))), x => Assert.Contains(mine[x.OutletId], x.d.Communes.Select(c => c.CommuneId)));
            Assert.True(await db.Outlets.AnyAsync(o => o.RetailLicenseNo != null && o.RetailLicenseExpiry != null));
        });
    }
}
