using FieldSalesDms.Tests.M4;
using FieldSalesDms.Tests.M7;
using FieldSalesDms.Web.Domain;
using FieldSalesDms.Web.Services;
using Microsoft.EntityFrameworkCore;
using static FieldSalesDms.Tests.M6b.M6bKit;

namespace FieldSalesDms.Tests.M6b;

/// <summary>
/// Tồn đầu phiên (BR-173): tạm theo sổ sách tới khi chốt sổ, chính thức bằng kiểm kê đã duyệt; mở sổ thì về tạm (BR-76).
/// Năm 2045 (mỗi test một tháng riêng vì chốt sổ khóa cả CSDL dùng chung), test hủy chốt dùng 01/2046.
/// </summary>
[Collection(nameof(AppCollection))]
public class SessionOpeningStockTests(AppFixture app)
{
    private const int Y = 2045;

    private sealed class Failing : IMonthClosedHandler
    {
        public int Order => 50;
        public Task OnClosedAsync(int year, int month, CancellationToken ct) => throw new InvalidOperationException("Handler hỏng (test)");
        public Task OnReopenedAsync(int year, int month, CancellationToken ct) => Task.CompletedTask;
    }

    private async Task<int> OnHandAsync(StockScenario sc, DateTime atUtc) =>
        await app.SystemAsync<StockService, int>(s => s.GetOnHandAsync(sc.Rep.Id, sc.Product, atUtc));

    [Fact]
    public async Task BR173_provisional_opening_uses_book_stock_before_close()
    {
        var sc = await StockScenario.CreateAsync(app, Y, 1);
        await sc.RefreshAsync();
        var o = (await sc.OpeningAsync())!;
        Assert.Equal(180, o.Qty);
        Assert.True(o.IsProvisional);
    }

    [Fact]
    public async Task BR173_provisional_includes_month_end_settlement_adjustment()
    {
        var sc = await StockScenario.CreateAsync(app, Y, 2);
        await sc.SettleAsync();
        await sc.RefreshAsync();
        var o = (await sc.OpeningAsync())!;
        Assert.Equal(178, o.Qty);
        Assert.True(o.IsProvisional);
        // phiếu điều chỉnh lập ngày 2 tháng sau nhưng mang ngày cuối tháng
        var adj = await app.Db(db => db.StockAdjustments.AsNoTracking().SingleAsync(a => a.RepId == sc.Rep.Id && a.MonthlySettlementId != null));
        Assert.Equal(MonthClose.LastDay(Y, 2), adj.BusinessDate);
    }

    [Fact]
    public async Task BR173_month_close_sets_final_opening_from_approved_count_and_BR177_closes_session()
    {
        var sc = await StockScenario.CreateAsync(app, Y, 3);
        await sc.SettleAsync();
        Assert.Null(await sc.CloseAsync());
        var o = (await sc.OpeningAsync())!;
        Assert.Equal(178, o.Qty);
        Assert.False(o.IsProvisional);
        var counted = await app.Db(db => db.MonthlySettlementLines.Where(l => l.MonthlySettlement.RepId == sc.Rep.Id).Select(l => l.Counted).SingleAsync());
        Assert.Equal(counted, o.Qty);
        var s = (await app.SessionAsync(Y, 3))!;
        Assert.Equal(SessionStatus.Closed, s.Status);
        Assert.NotNull(s.ClosedAtUtc);
    }

    [Fact]
    public async Task BR173_settlement_adjustment_made_next_month_not_double_counted()
    {
        var sc = await StockScenario.CreateAsync(app, Y, 4);
        await sc.SettleAsync();
        Assert.Null(await sc.CloseAsync());
        await sc.NextMonthActivityAsync();
        var opening = (await sc.OpeningAsync())!.Qty;
        Assert.Equal(178 + 300 - 250, opening + 300 - 250);
        Assert.Equal(228, await OnHandAsync(sc, Vn(Y, 5, 15, 20)));
    }

    [Fact]
    public async Task BR173_reopen_marks_next_opening_provisional_and_reclose_updates_it()
    {
        var sc = await StockScenario.CreateAsync(app, Y, 6);
        await sc.SettleAsync();
        Assert.Null(await sc.CloseAsync());
        await sc.NextMonthActivityAsync();

        Assert.Null(await sc.ReopenAsync());
        Assert.Equal(SessionStatus.Closing, (await app.SessionAsync(Y, 6))!.Status);
        Assert.True((await sc.OpeningAsync())!.IsProvisional);

        // Tổng hợp sửa kiểm kê thành 175: đối chiếu về nháp, lập thêm điều chỉnh −3 ngày cuối tháng, duyệt lại
        await app.Db(async db =>
        {
            await db.StockCountLines.Where(l => l.StockCount.RepId == sc.Rep.Id).ExecuteUpdateAsync(x => x.SetProperty(l => l.CountedQuantity, 175));
            return await db.MonthlySettlements.Where(x => x.RepId == sc.Rep.Id).ExecuteUpdateAsync(x => x.SetProperty(v => v.Status, SettlementStatus.Draft));
        });
        await sc.SettleAsync();
        await sc.RefreshAsync();
        var o = (await sc.OpeningAsync())!;
        Assert.Equal((175, true), (o.Qty, o.IsProvisional));

        Assert.Null(await sc.CloseAsync());
        o = (await sc.OpeningAsync())!;
        Assert.Equal((175, false), (o.Qty, o.IsProvisional));
        Assert.Equal(225, await OnHandAsync(sc, Vn(Y, 7, 15, 20)));
        Assert.Equal(SessionStatus.Closed, (await app.SessionAsync(Y, 6))!.Status);
    }

    [Fact]
    public async Task BR173_new_rep_without_settlement_gets_book_stock()
    {
        var rep = await app.NewRepAsync();
        var p = (await app.NewProductAsync()).Id;
        await app.InsertReceiptAsync(rep, new DateOnly(Y, 8, 21), p, qty: 50);
        Assert.Null(await app.CloseMonthWithSessionAsync(Y, 8));
        var o = await app.Db(db => db.SessionOpeningStocks.AsNoTracking()
            .SingleAsync(x => x.RepId == rep.Id && db.MonthSessions.Any(s => s.Id == x.SessionId && s.Year == Y && s.Month == 9)));
        Assert.Equal((50, false), (o.Qty, o.IsProvisional));
    }

    /// <summary>Job 00:00, chốt sổ và mở sổ cùng tính lại tồn đầu một phiên cùng lúc: không lượt nào vấp trùng khóa, mỗi (chuyên viên, sản phẩm) một dòng.</summary>
    [Fact]
    public async Task BR173_concurrent_refresh_of_same_session_keeps_one_row_per_rep_and_product()
    {
        var sc = await StockScenario.CreateAsync(app, Y, 10, count: false);
        var id = await sc.NextSessionIdAsync();
        for (var round = 0; round < 5; round++)
        {
            await app.Db(db => db.SessionOpeningStocks.Where(o => o.SessionId == id).ExecuteDeleteAsync());
            await Task.WhenAll(Enumerable.Range(0, 4).Select(_ => app.SystemAsync<SessionStockService, int>(async s => { await s.RefreshOpeningAsync(id); return 0; })));
            var mine = await app.Db(db => db.SessionOpeningStocks.AsNoTracking().Where(o => o.SessionId == id && o.RepId == sc.Rep.Id).ToListAsync());
            Assert.Equal(180, Assert.Single(mine).Qty);
        }
    }

    [Fact]
    public async Task BR75_session_handler_failure_rolls_back_month_close()
    {
        var sc = await StockScenario.CreateAsync(app, 2046, 1);
        await Assert.ThrowsAsync<InvalidOperationException>(() => sc.CloseAsync(new Failing()));
        Assert.False(await app.Db(db => db.MonthCloses.AnyAsync(c => c.Year == 2046 && c.Month == 1 && c.Status == MonthCloseStatus.Closed)));
        Assert.NotEqual(SessionStatus.Closed, (await app.SessionAsync(2046, 1))?.Status ?? SessionStatus.Closing);
        Assert.Null(await sc.OpeningAsync());
    }
}
