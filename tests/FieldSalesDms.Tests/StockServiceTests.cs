using FieldSalesDms.Web.Data;
using FieldSalesDms.Web.Domain;
using FieldSalesDms.Web.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace FieldSalesDms.Tests;

[Collection(nameof(AppCollection))]
public class StockServiceTests(AppFixture app)
{
    private static readonly DateTime Now = new(2026, 12, 15, 3, 0, 0, DateTimeKind.Utc);

    /// <summary>Chuyên viên mới, một nhà phân phối đang hoạt động của phân hiệu A, Sản phẩm A và Sản phẩm B.</summary>
    private async Task<(AppUser Rep, int Dist, int Wh, Product ProdA, Product ProdB)> Setup()
    {
        var rep = await app.NewRepAsync();
        var d = await app.NewDistributorAsync();
        return (rep, d, await app.MainWarehouseAsync(d), await app.NewProductAsync("Sản phẩm A"), await app.NewProductAsync("Sản phẩm B"));
    }

    private async Task<ServiceResult<StockReceipt>> Receive(AppUser rep, int dist, int wh, Guid photo, Guid? clientId = null, params (int Product, int Qty)[] lines)
    {
        await using var scope = app.ScopeAs(rep.Id, AppRoles.Rep);
        var sp = scope.ServiceProvider;
        return await sp.GetRequiredService<StockService>().CreateReceiptAsync(await sp.GetRequiredService<ScopeService>().CurrentAsync(),
            new NewReceipt(clientId ?? Guid.NewGuid(), dist, wh, photo, null, null, lines.Select(l => new ReceiptLineInput(l.Product, l.Qty)).ToList()));
    }

    private async Task<T> Stock<T>(Func<StockService, Task<T>> act)
    {
        using var scope = app.Factory.Services.CreateScope();
        return await act(scope.ServiceProvider.GetRequiredService<StockService>());
    }

    private async Task<int> ReceiptCount(Guid rep)
    {
        using var scope = app.Factory.Services.CreateScope();
        return await scope.ServiceProvider.GetRequiredService<AppDbContext>().StockReceipts.CountAsync(r => r.RepId == rep);
    }

    [Fact]
    public async Task BR22_receipt_adds_to_on_hand_immediately()
    {
        var (rep, d, wh, prodA, prodB) = await Setup();
        using var _ = app.Clock.Freeze(Now);
        var r = await Receive(rep, d, wh, await app.NewPhotoAsync(rep.Id), null, (prodA.Id, 100), (prodB.Id, 50));
        Assert.True(r.Ok, r.Error);
        Assert.Equal(ReceiptCheckStatus.Pending, r.Value!.CheckStatus);
        var onHand = await Stock(s => s.GetOnHandAsync(rep.Id));
        Assert.Equal(new Dictionary<int, int> { [prodA.Id] = 100, [prodB.Id] = 50 }, onHand);
    }

    [Fact]
    public async Task BR22_receipt_requires_photo()
    {
        var (rep, d, wh, prodA, _) = await Setup();
        Assert.Equal("Chưa chụp ảnh phiếu xuất của nhà phân phối.", (await Receive(rep, d, wh, Guid.Empty, null, (prodA.Id, 100))).Error);
        Assert.Equal("Chưa chụp ảnh phiếu xuất của nhà phân phối.", (await Receive(rep, d, wh, Guid.NewGuid(), null, (prodA.Id, 100))).Errors["PhotoId"]);
        Assert.Equal(0, await ReceiptCount(rep.Id));
    }

    [Fact]
    public async Task BR22_photo_cannot_be_reused_by_second_receipt()
    {
        var (rep, d, wh, prodA, _) = await Setup();
        var photo = await app.NewPhotoAsync(rep.Id);
        Assert.True((await Receive(rep, d, wh, photo, null, (prodA.Id, 100))).Ok);
        Assert.Equal("Ảnh này đã dùng cho phiếu khác, hãy chụp lại.", (await Receive(rep, d, wh, photo, null, (prodA.Id, 10))).Error);
        var other = await app.NewRepAsync();
        Assert.Equal("Chưa chụp ảnh phiếu xuất của nhà phân phối.", (await Receive(rep, d, wh, await app.NewPhotoAsync(other.Id), null, (prodA.Id, 10))).Error);
        Assert.Equal("Chưa chụp ảnh phiếu xuất của nhà phân phối.", (await Receive(rep, d, wh, await app.NewPhotoAsync(rep.Id, PhotoKind.OutletFront), null, (prodA.Id, 10))).Error);
    }

    [Fact]
    public async Task BR22_receipt_without_positive_lines_is_rejected()
    {
        var (rep, d, wh, prodA, _) = await Setup();
        Assert.Equal("Chưa chọn sản phẩm nào.", (await Receive(rep, d, wh, await app.NewPhotoAsync(rep.Id), null, (prodA.Id, 0))).Error);
        var r = await Receive(rep, d, wh, await app.NewPhotoAsync(rep.Id), null, (prodA.Id, 30), (prodA.Id, 20));
        Assert.True(r.Ok, r.Error);
        Assert.Equal(50, Assert.Single(r.Value!.Lines).Quantity);
    }

    [Fact]
    public async Task BR22_receipt_needs_warehouse_of_chosen_distributor()
    {
        var (rep, d, _, prodA, _) = await Setup();
        var otherWh = await app.MainWarehouseAsync(await app.NewDistributorAsync());
        Assert.Equal("Chọn kho lấy hàng của nhà phân phối này.", (await Receive(rep, d, otherWh, await app.NewPhotoAsync(rep.Id), null, (prodA.Id, 10))).Errors["WarehouseId"]);
    }

    [Fact]
    public async Task BR187_receipt_from_inactive_distributor_is_rejected()
    {
        var (rep, _, _, prodA, _) = await Setup();
        var suspended = await app.NewDistributorAsync(status: DistributorStatus.Suspended);
        Assert.Equal("Nhà phân phối này đang không hoạt động.", (await Receive(rep, suspended, await app.MainWarehouseAsync(suspended), await app.NewPhotoAsync(rep.Id), null, (prodA.Id, 10))).Error);
        var otherBranch = await app.NewDistributorAsync(app.BranchBId);
        Assert.Equal("Nhà phân phối này đang không hoạt động.", (await Receive(rep, otherBranch, await app.MainWarehouseAsync(otherBranch), await app.NewPhotoAsync(rep.Id), null, (prodA.Id, 10))).Error);
    }

    [Fact]
    public async Task BR145_stop_receiving_product_cannot_be_received()
    {
        var (rep, d, wh, _, _) = await Setup();
        var p = await app.NewProductAsync("Sản phẩm F", ProductStatus.StopReceiving);
        Assert.Equal("Sản phẩm F đã ngừng nhận hàng.", (await Receive(rep, d, wh, await app.NewPhotoAsync(rep.Id), null, (p.Id, 10))).Error);
    }

    [Fact]
    public async Task BR199_same_client_id_twice_creates_one_receipt()
    {
        var (rep, d, wh, prodA, _) = await Setup();
        var (client, photo) = (Guid.NewGuid(), await app.NewPhotoAsync(rep.Id));
        var first = await Receive(rep, d, wh, photo, client, (prodA.Id, 100));
        var second = await Receive(rep, d, wh, photo, client, (prodA.Id, 100));
        Assert.True(first.Ok && second.Ok, second.Error);
        Assert.Equal(first.Value!.Id, second.Value!.Id);
        Assert.Equal(1, await ReceiptCount(rep.Id));
        Assert.Equal(100, await Stock(s => s.GetOnHandAsync(rep.Id, prodA.Id)));
    }

    [Fact]
    public async Task BR21_on_hand_at_time_includes_documents_up_to_that_instant_and_ignores_deleted()
    {
        var (rep, d, wh, prodA, _) = await Setup();
        var at = new DateTime(2026, 12, 15, 1, 0, 0, DateTimeKind.Utc);
        int receiptId;
        using (app.Clock.Freeze(at)) receiptId = (await Receive(rep, d, wh, await app.NewPhotoAsync(rep.Id), null, (prodA.Id, 100))).Value!.Id;
        using (var scope = app.Factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var adj = new StockAdjustment { ClientId = Guid.NewGuid(), RepId = rep.Id, CreatedById = rep.Id, AdjustedAtUtc = at.AddHours(2), BusinessDate = new(2026, 12, 15), Reason = AdjustmentReason.CountCorrection, Note = "Đếm thiếu" };
            adj.Lines.Add(new StockAdjustmentLine { ProductId = prodA.Id, Quantity = -5 });
            db.StockAdjustments.Add(adj);
            await db.SaveChangesAsync();
        }
        Assert.Equal(95, await Stock(s => s.GetOnHandAsync(rep.Id, prodA.Id)));
        Assert.Equal(100, await Stock(s => s.GetOnHandAsync(rep.Id, prodA.Id, at.AddHours(1))));
        Assert.Equal(100, await Stock(s => s.GetOnHandAsync(rep.Id, prodA.Id, at)));
        Assert.Equal(0, await Stock(s => s.GetOnHandAsync(rep.Id, prodA.Id, at.AddSeconds(-1))));
        Assert.Empty(await Stock(s => s.GetOnHandAsync(rep.Id, at.AddSeconds(-1))));

        using (var scope = app.Factory.Services.CreateScope())
            await scope.ServiceProvider.GetRequiredService<AppDbContext>().StockReceipts.Where(r => r.Id == receiptId).ExecuteUpdateAsync(x => x.SetProperty(r => r.IsDeleted, true));
        Assert.Equal(-5, await Stock(s => s.GetOnHandAsync(rep.Id, prodA.Id)));
    }

    [Fact]
    public async Task BR02_receipt_business_date_follows_vietnam_midnight()
    {
        var (rep, d, wh, prodA, _) = await Setup();
        using (app.Clock.Freeze(new(2026, 12, 15, 16, 59, 59, DateTimeKind.Utc)))
            Assert.Equal(new DateOnly(2026, 12, 15), (await Receive(rep, d, wh, await app.NewPhotoAsync(rep.Id), null, (prodA.Id, 1))).Value!.BusinessDate);
        using (app.Clock.Freeze(new(2026, 12, 15, 17, 0, 0, DateTimeKind.Utc)))
            Assert.Equal(new DateOnly(2026, 12, 16), (await Receive(rep, d, wh, await app.NewPhotoAsync(rep.Id), null, (prodA.Id, 1))).Value!.BusinessDate);
    }

    [Fact]
    public async Task BR53_rep_cannot_create_receipt_for_other_rep()
    {
        var (_, d, wh, prodA, _) = await Setup();
        var repB = await app.NewRepAsync();
        var r = await Receive(repB, d, wh, await app.NewPhotoAsync(repB.Id), null, (prodA.Id, 10));
        Assert.Equal(repB.Id, r.Value!.RepId);

        await using var scope = app.ScopeAs(await app.UserIdAsync("0912000003"), AppRoles.Analyst);
        var sp = scope.ServiceProvider;
        var s = await sp.GetRequiredService<ScopeService>().CurrentAsync();
        await Assert.ThrowsAsync<ForbiddenException>(() => sp.GetRequiredService<StockService>().CreateReceiptAsync(s, new(Guid.NewGuid(), d, wh, Guid.NewGuid(), null, null, [new(prodA.Id, 1)])));
    }

    [Fact]
    public void BR194_gps_preselects_distributor_within_radius_over_last_used()
    {
        (int, double?, double?)[] list = [(1, 21.85, 106.75), (2, 21.90, 106.80)];
        Assert.Equal(1, StockService.PickDefaultDistributor(list, 2, 21.85036, 106.75, 150));
        Assert.Equal(2, StockService.PickDefaultDistributor(list, 2, 21.80, 106.70, 150));
        Assert.Null(StockService.PickDefaultDistributor(list, 9, null, null, 150));
        Assert.Equal(2, StockService.PickDefaultDistributor(list, 2, null, null, 150));
    }

    [Fact]
    public async Task BR22_last_distributor_is_remembered()
    {
        var (rep, d1, wh1, prodA, _) = await Setup();
        var d2 = await app.NewDistributorAsync();
        Assert.Null(await Stock(s => s.LastDistributorIdAsync(rep.Id)));
        Assert.True((await Receive(rep, d1, wh1, await app.NewPhotoAsync(rep.Id), null, (prodA.Id, 1))).Ok);
        Assert.True((await Receive(rep, d2, await app.MainWarehouseAsync(d2), await app.NewPhotoAsync(rep.Id), null, (prodA.Id, 1))).Ok);
        Assert.Equal(d2, await Stock(s => s.LastDistributorIdAsync(rep.Id)));
    }

    [Fact]
    public async Task BR187_receivable_distributors_are_active_in_own_branch_with_active_warehouses()
    {
        var rep = await app.NewRepAsync(app.BranchBId);
        var u = TestData.Unique();
        var active = await app.NewDistributorAsync(app.BranchBId, name: "NPP mở " + u);
        await app.NewDistributorAsync(app.BranchBId, DistributorStatus.Suspended, name: "NPP tạm dừng " + u);
        await app.NewDistributorAsync(app.BranchAId, name: "NPP tỉnh khác " + u);
        await using var scope = app.ScopeAs(rep.Id, AppRoles.Rep);
        var sp = scope.ServiceProvider;
        var list = await sp.GetRequiredService<StockService>().ReceivableDistributorsAsync(await sp.GetRequiredService<ScopeService>().CurrentAsync());
        var mine = list.Where(x => x.Name.EndsWith(u)).ToList();
        Assert.Equal(active, Assert.Single(mine).Id);
        Assert.Single(mine[0].Warehouses);
    }
}
