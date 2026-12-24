using FieldSalesDms.Tests.M4;
using FieldSalesDms.Web.Data;
using FieldSalesDms.Web.Domain;
using FieldSalesDms.Web.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using static FieldSalesDms.Tests.M7.M7Kit;

namespace FieldSalesDms.Tests.M7;

/// <summary>Khóa tháng ở tầng lưu dữ liệu (BR-75, BR-76): mọi vai trò, cả dòng chứng từ, cả khi dời ngày ra khỏi tháng đã chốt. Năm 2032, mỗi test một tháng.</summary>
[Collection(nameof(AppCollection))]
public class MonthLockTests(AppFixture app)
{
    private async Task<(AppUser Rep, int VisitId, int ProductId)> VisitAsync(int month, int day = 12)
    {
        var rep = await app.NewRepAsync();
        var p = await app.NewProductAsync("Khóa " + TestData.Unique());
        var outlet = await app.NewOutletAtAsync(rep.Id);
        var id = await app.InsertVisitAsync(rep.Id, outlet, lines: [(p.Id, 30)], visitedAtUtc: Vn(2032, month, day));
        return (rep, id, p.Id);
    }

    /// <summary>Sửa trong một lượt gọi của người dùng phone (như đang đăng nhập).</summary>
    private async Task SaveAsAsync(string phone, Func<AppDbContext, Task> change)
    {
        await using var scope = app.ScopeAs(await app.UserIdAsync(phone));
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        await change(db);
        await db.SaveChangesAsync();
    }

    [Fact]
    public async Task BR75_closed_month_blocks_visit_line_change_even_for_admin()
    {
        var (_, visitId, _) = await VisitAsync(1);
        await using var _ = await app.CloseMonthAsync(2032, 1);

        var ex = await Assert.ThrowsAsync<MonthLockedException>(() => SaveAsAsync(Admin, async db =>
        {
            var line = await db.VisitLines.SingleAsync(l => l.VisitId == visitId); // phiếu cha chưa nạp: interceptor tự tìm
            line.Quantity = 20;
        }));
        Assert.Equal("Tháng 01/2032 đã chốt sổ. Muốn sửa phải nhờ Trưởng phòng mở sổ.", ex.Message);
        Assert.Equal(30, await app.Db(db => db.VisitLines.Where(l => l.VisitId == visitId).Select(l => l.Quantity).SingleAsync()));
    }

    [Fact]
    public async Task BR75_moving_document_out_of_closed_month_is_blocked()
    {
        var (_, visitId, _) = await VisitAsync(2);
        await using var _ = await app.CloseMonthAsync(2032, 2);

        await Assert.ThrowsAsync<MonthLockedException>(() => SaveAsAsync(Analyst, async db =>
            (await db.Visits.SingleAsync(v => v.Id == visitId)).BusinessDate = new DateOnly(2032, 3, 1)));
        Assert.Equal(new DateOnly(2032, 2, 12), await app.Db(db => db.Visits.Where(v => v.Id == visitId).Select(v => v.BusinessDate).SingleAsync()));
    }

    [Fact]
    public async Task BR75_new_document_dated_in_closed_month_is_blocked()
    {
        var rep = await app.NewRepAsync();
        var p = await app.NewProductAsync();
        var d = await app.NewDistributorAsync(rep.BranchId);
        var wh = await app.MainWarehouseAsync(d);
        var photo = await app.NewPhotoAsync(rep.Id);
        await using var _ = await app.CloseMonthAsync(2032, 3);

        await Assert.ThrowsAsync<MonthLockedException>(() => SaveAsAsync(Admin, db =>
        {
            var r = new StockReceipt
            {
                ClientId = Guid.NewGuid(), RepId = rep.Id, DistributorId = d, DistributorWarehouseId = wh, DocumentPhotoId = photo,
                ReceivedAtUtc = Vn(2032, 3, 20), BusinessDate = new DateOnly(2032, 3, 20),
            };
            r.Lines.Add(new StockReceiptLine { ProductId = p.Id, Quantity = 10 });
            db.StockReceipts.Add(r);
            return Task.CompletedTask;
        }));
        Assert.False(await app.Db(db => db.StockReceipts.AnyAsync(r => r.RepId == rep.Id)));
    }

    [Fact]
    public async Task BR75_adding_adjustment_line_to_closed_month_document_is_blocked()
    {
        var rep = await app.NewRepAsync();
        var p = await app.NewProductAsync();
        var adjId = await app.Db(async db =>
        {
            var a = new StockAdjustment
            {
                ClientId = Guid.NewGuid(), RepId = rep.Id, AdjustedAtUtc = Vn(2032, 4, 5), BusinessDate = new DateOnly(2032, 4, 5), Reason = AdjustmentReason.Damaged,
                Note = "Rách vỏ", CreatedById = rep.Id,
            };
            a.Lines.Add(new StockAdjustmentLine { ProductId = p.Id, Quantity = -1 });
            db.StockAdjustments.Add(a);
            await db.SaveChangesAsync();
            return a.Id;
        });
        await using var _ = await app.CloseMonthAsync(2032, 4);

        await Assert.ThrowsAsync<MonthLockedException>(() => SaveAsAsync(Admin, db =>
        {
            db.StockAdjustmentLines.Add(new StockAdjustmentLine { StockAdjustmentId = adjId, ProductId = p.Id, Quantity = -5 });
            return Task.CompletedTask;
        }));
    }

    [Fact]
    public async Task BR76_reopened_month_accepts_changes()
    {
        var (_, visitId, _) = await VisitAsync(5);
        await using var _ = await app.CloseMonthAsync(2032, 5, MonthCloseStatus.Open);

        await SaveAsAsync(Admin, async db => (await db.VisitLines.SingleAsync(l => l.VisitId == visitId)).Quantity = 20);
        Assert.Equal(20, await app.Db(db => db.VisitLines.Where(l => l.VisitId == visitId).Select(l => l.Quantity).SingleAsync()));
    }

    [Fact]
    public async Task BR75_open_month_unaffected()
    {
        var (_, visitId, _) = await VisitAsync(6);
        await using var _ = await app.CloseMonthAsync(2032, 7); // tháng khác đã chốt không ảnh hưởng

        await SaveAsAsync(Analyst, async db => (await db.VisitLines.SingleAsync(l => l.VisitId == visitId)).Quantity = 25);
        Assert.Equal(25, await app.Db(db => db.VisitLines.Where(l => l.VisitId == visitId).Select(l => l.Quantity).SingleAsync()));
    }

    [Fact]
    public async Task BR75_period_lock_reports_closed_month_to_m4_correction()
    {
        var (rep, visitId, productId) = await VisitAsync(8);
        await app.CloseDayAsync(rep.Id, new DateOnly(2032, 8, 12));
        await using var _ = await app.CloseMonthAsync(2032, 8);

        var analyst = await app.UserIdAsync(Analyst);
        Assert.True(await app.AsUser<IPeriodLock, bool>(analyst, (p, _) => p.IsMonthClosedAsync(new DateOnly(2032, 8, 31))));
        Assert.False(await app.AsUser<IPeriodLock, bool>(analyst, (p, _) => p.IsMonthClosedAsync(new DateOnly(2032, 9, 1))));
        var error = await app.AsUser<VisitService, string?>(analyst, (v, s) =>
            v.CorrectAfterCloseAsync(s, visitId, new VisitCorrection([new VisitLineInput(productId, 20)], null, null, null, null), "Sai số"));
        Assert.Equal(VisitService.MonthClosed, error);
    }

    [Fact]
    public async Task BR75_month_close_service_lists_closed_months()
    {
        await using var _ = await app.CloseMonthAsync(2032, 9);
        await using var __ = await app.CloseMonthAsync(2032, 10, MonthCloseStatus.Open);
        var months = await app.AsUser<MonthCloseService, IReadOnlyList<(int Year, int Month)>>(await app.UserIdAsync(Analyst), (m, _) => m.GetClosedMonthsAsync());
        Assert.Contains((2032, 9), months);
        Assert.DoesNotContain((2032, 10), months);
        Assert.True(await app.AsUser<MonthCloseService, bool>(await app.UserIdAsync(Analyst), (m, _) => m.IsClosedAsync(new DateOnly(2032, 9, 15))));
    }
}
