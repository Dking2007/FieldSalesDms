using FieldSalesDms.Tests.M4;
using FieldSalesDms.Tests.M6b;
using FieldSalesDms.Web.Data;
using FieldSalesDms.Web.Domain;
using FieldSalesDms.Web.Jobs;
using FieldSalesDms.Web.Services;
using FieldSalesDms.Web.Services.Insights;
using Microsoft.EntityFrameworkCore;

namespace FieldSalesDms.Tests.Insights;

/// <summary>Bảng tổng hợp ngày × chuyên viên × sản phẩm × loại điểm (M7b Task 1, market-intelligence §1, §4, BR-152a, BR-222).</summary>
[Collection(nameof(AppCollection))]
public class SalesCubeTests(AppFixture app)
{
    private static readonly DateOnly Day = new(2034, 9, 5); // thứ Ba

    private Task<List<SalesCube>> RowsAsync(int productId, bool legacy = false) =>
        app.Db(db => db.SalesCubes.AsNoTracking().Where(c => c.ProductId == productId && c.IsLegacy == legacy).OrderBy(c => c.OutletType).ToListAsync());

    [Fact]
    public async Task MI_cube_sums_sold_visit_lines_by_day_rep_product_type()
    {
        var rep = await app.NewRepAsync();
        var p = (await app.NewProductAsync()).Id;
        var g1 = await app.OutletAsync(rep.Id);
        var g2 = await app.OutletAsync(rep.Id);
        var w = await app.OutletAsync(rep.Id, OutletType.Wholesaler2);
        await app.SellAsync(rep.Id, g1, Day, (p, 20));
        await app.SellAsync(rep.Id, g2, Day, (p, 30));
        await app.SellAsync(rep.Id, w, Day, (p, 50));

        await app.Svc<SalesCubeService, int>(c => c.RebuildDaysAsync([Day]));

        var rows = await RowsAsync(p);
        Assert.Equal(2, rows.Count);
        var grocery = rows.Single(r => r.OutletType == OutletType.Grocery);
        Assert.Equal((50, 2, 2, 750_000m, rep.Id, Day), (grocery.Quantity, grocery.OrderCount, grocery.OutletCount, grocery.Revenue, grocery.RepId, grocery.Date));
        var wholesale = rows.Single(r => r.OutletType == OutletType.Wholesaler2);
        Assert.Equal((50, 1, 1, 750_000m), (wholesale.Quantity, wholesale.OrderCount, wholesale.OutletCount, wholesale.Revenue));
    }

    [Fact]
    public async Task MI_cube_excludes_cancelled_not_sold_and_unbooked()
    {
        var rep = await app.NewRepAsync();
        var p = (await app.NewProductAsync()).Id;
        var o = await app.OutletAsync(rep.Id);
        var at = Day.ToDateTime(new TimeOnly(3, 0), DateTimeKind.Utc);
        await app.SellAsync(rep.Id, o, Day, (p, 10));
        await app.InsertVisitAsync(rep.Id, o, lines: [(p, 99)], visitedAtUtc: at, cancelled: true);
        await app.InsertVisitAsync(rep.Id, o, lines: [(p, 77)], visitedAtUtc: at, status: VisitStatus.NeedsFix);
        await app.InsertVisitAsync(rep.Id, o, visitedAtUtc: at); // không bán
        var now = DateTime.UtcNow; // giờ nhận theo giờ thật, để bảng tin trực tiếp của test khác không thấy phiếu năm 2034
        await app.Db(db => db.Visits.Where(v => v.OutletId == o).ExecuteUpdateAsync(u => u.SetProperty(v => v.ReceivedAtUtc, now)));

        await app.Svc<SalesCubeService, int>(c => c.RebuildDaysAsync([Day]));

        Assert.Equal(10, Assert.Single(await RowsAsync(p)).Quantity);
    }

    [Fact]
    public async Task MI_cube_rebuild_is_idempotent()
    {
        var rep = await app.NewRepAsync();
        var p = (await app.NewProductAsync()).Id;
        var o = await app.OutletAsync(rep.Id);
        await app.SellAsync(rep.Id, o, Day.AddDays(1), (p, 15));
        await app.SellAsync(rep.Id, o, Day.AddDays(2), (p, 25));

        await app.Svc<SalesCubeService, int>(c => c.RebuildDaysAsync([Day.AddDays(1), Day.AddDays(2)]));
        await app.Svc<SalesCubeService, int>(c => c.RebuildDaysAsync([Day.AddDays(1), Day.AddDays(2)]));

        var rows = await RowsAsync(p);
        Assert.Equal(2, rows.Count);
        Assert.Equal(40, rows.Sum(r => r.Quantity));
    }

    [Fact]
    public async Task MI_cube_job_recomputes_day_of_edited_visit()
    {
        var rep = await app.NewRepAsync();
        var p = (await app.NewProductAsync()).Id;
        var o = await app.OutletAsync(rep.Id);
        var old = new DateOnly(2034, 3, 7); // ngoài 35 ngày gần nhất của đêm chạy
        var visit = await app.SellAsync(rep.Id, o, old, (p, 40));
        var night1 = new DateOnly(2034, 6, 1);
        using (app.Clock.Freeze(new DateTime(2034, 5, 31, 19, 15, 0, DateTimeKind.Utc)))
            Assert.Equal(JobRunStatus.Finished, await app.RunJobAsync<SalesCubeJob>(night1));
        Assert.Equal(40, Assert.Single(await RowsAsync(p)).Quantity);

        // Sửa số lượng phiếu cũ sau lần chạy (tháng chưa chốt sổ)
        using (app.Clock.Freeze(new DateTime(2034, 6, 1, 9, 0, 0, DateTimeKind.Utc)))
            await app.Db(async db =>
            {
                var v = await db.Visits.Include(x => x.Lines).SingleAsync(x => x.Id == visit);
                v.Lines[0].Quantity = 45;
                v.Lines[0].Amount = 45 * v.Lines[0].UnitPrice;
                v.TotalAmount = v.Lines[0].Amount;
                return await db.SaveChangesAsync();
            });
        using (app.Clock.Freeze(new DateTime(2034, 6, 1, 19, 15, 0, DateTimeKind.Utc)))
            Assert.Equal(JobRunStatus.Finished, await app.RunJobAsync<SalesCubeJob>(night1.AddDays(1)));

        Assert.Equal(45, Assert.Single(await RowsAsync(p)).Quantity);
    }

    [Fact]
    public async Task BR152a_legacy_rows_hidden_by_default()
    {
        var rep = await app.NewRepAsync();
        var p = (await app.NewProductAsync()).Id;
        var o = await app.OutletAsync(rep.Id);
        var admin = await app.UserIdAsync(M6bKit.Admin);
        await app.Db(async db =>
        {
            var batch = new ImportBatch { Kind = ImportKind.LegacyOutlets, FileName = "so-cu.xlsx", CreatedById = admin, CreatedAtUtc = DateTime.UtcNow };
            db.ImportBatches.Add(batch);
            await db.SaveChangesAsync();
            db.LegacyMonthlySales.Add(new LegacyMonthlySale { OutletId = o, ProductId = p, Month = new DateOnly(2034, 8, 1), Quantity = 300, VisitCount = 4, ImportBatchId = batch.Id });
            return await db.SaveChangesAsync();
        });

        await app.Svc<SalesCubeService, int>(c => c.RebuildLegacyAsync());

        var (plain, withLegacy) = await app.Svc<SalesCubeService, (int, int)>(async c => (
            await c.Query(UserScope.System).Where(x => x.ProductId == p).SumAsync(x => x.Quantity),
            await c.Query(UserScope.System, includeLegacy: true).Where(x => x.ProductId == p && x.Date == new DateOnly(2034, 8, 1)).SumAsync(x => x.Quantity)));
        Assert.Equal(0, plain);
        Assert.Equal(300, withLegacy);
    }

    [Fact]
    public async Task BR51_cube_query_whole_department_for_supervisor_own_rows_for_rep()
    {
        var p = (await app.NewProductAsync()).Id;
        var repA = await app.NewRepAsync(app.BranchAId);
        var repB = await app.NewRepAsync(app.BranchBId);
        await app.SellAsync(repA.Id, await app.OutletAsync(repA.Id), Day.AddDays(3), (p, 11));
        await app.SellAsync(repB.Id, await app.OutletAsync(repB.Id), Day.AddDays(3), (p, 22));
        await app.Svc<SalesCubeService, int>(c => c.RebuildDaysAsync([Day.AddDays(3)]));

        var seen = await app.AsAsync<SalesCubeService, int>(M6bKit.SupervisorA, (c, s) => c.Query(s).Where(x => x.ProductId == p).SumAsync(x => x.Quantity));
        Assert.Equal(33, seen);
        Assert.Equal(11, await app.AsUser<SalesCubeService, int>(repA.Id, (c, s) => c.Query(s).Where(x => x.ProductId == p).SumAsync(x => x.Quantity)));
    }
}
