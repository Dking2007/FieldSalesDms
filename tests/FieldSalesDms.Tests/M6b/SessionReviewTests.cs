using FieldSalesDms.Tests.M4;
using FieldSalesDms.Tests.M7;
using FieldSalesDms.Web.Domain;
using FieldSalesDms.Web.Services;
using Microsoft.EntityFrameworkCore;
using static FieldSalesDms.Tests.M6b.M6bKit;

namespace FieldSalesDms.Tests.M6b;

/// <summary>Tổng kết phiên khi chốt sổ (BR-177). Năm 2048 (cùng kỳ 2047-11, 2047-08 không test nào khác dùng).</summary>
[Collection(nameof(AppCollection))]
public class SessionReviewTests(AppFixture app)
{
    private const int Y = 2048;

    private async Task<SessionReview> ReviewAsync(int y, int m) => MonthSessionService.ReadReview((await app.SessionAsync(y, m))!)!;

    private async Task SellAsync(DateOnly day, int qty)
    {
        var rep = await app.NewRepAsync();
        var o = await app.NewOutletAtAsync(rep.Id);
        await app.InsertVisitAsync(rep.Id, o, lines: [((await app.NewProductAsync()).Id, qty)], visitedAtUtc: Vn(day.Year, day.Month, day.Day));
    }

    [Fact]
    public async Task BR177_review_compares_last_year_and_previous_month()
    {
        await SellAsync(new DateOnly(Y, 11, 10), 4050);
        await SellAsync(new DateOnly(Y - 1, 11, 12), 3900);
        await SellAsync(new DateOnly(Y, 10, 8), 3820);
        Assert.Null(await app.CloseMonthWithSessionAsync(Y, 11));
        var r = await ReviewAsync(Y, 11);
        Assert.Equal((4050, 3900, 3820), (r.Quantity, r.QuantityLastYear, r.QuantityPrevMonth));
        Assert.Equal(3.85m, r.PctVsLastYear);
        Assert.Equal(6.02m, r.PctVsPrevMonth);
        Assert.Equal(1, r.ActiveReps);
        Assert.Equal(1, r.OutletsWithOrder);
    }

    [Fact]
    public async Task BR177_review_lists_each_directive_achieved_or_not()
    {
        var id = await app.AddSessionAsync(Y, 6, SessionStatus.Open);
        Task Save(DirectiveInput d) => app.AsAsync<MonthSessionService, string?>(Admin, (svc, s) => svc.SaveDirectiveAsync(s, id, d));
        await Save(new DirectiveInput(null, "Phủ sản phẩm mới", AppRoles.Supervisor, app.BranchAId, "Manual", 35, 27));
        await Save(new DirectiveInput(null, "Chuẩn bị hàng Tết", AppRoles.Admin, null, "ReceivedQty", 18_000));
        await Save(new DirectiveInput(null, "Không để hồ sơ tồn đọng", AppRoles.Analyst, null, "OpenSupplementRequests", 5));
        var rep = await app.NewRepAsync();
        await app.InsertReceiptAsync(rep, new DateOnly(Y, 6, 10), (await app.NewProductAsync()).Id, qty: 18_500);
        Assert.Null(await app.CloseMonthWithSessionAsync(Y, 6));

        var r = await ReviewAsync(Y, 6);
        Assert.Equal([1, 2, 3], r.Directives.Select(d => d.Order));
        Assert.Equal((35m, 27m, false), (r.Directives[0].Target, r.Directives[0].Actual, r.Directives[0].Achieved));
        Assert.Equal("Giám sát Lạng Sơn Thử", r.Directives[0].Owner);
        Assert.Equal((18_000m, 18_500m, true), (r.Directives[1].Target, r.Directives[1].Actual, r.Directives[1].Achieved));
        Assert.Equal("Trưởng phòng", r.Directives[1].Owner);
        Assert.Equal(r.Directives[2].Actual <= 5, r.Directives[2].Achieved);
        Assert.Equal(18_500, r.CarriedOverQty - await OtherCarriedAsync(rep.Id, Y, 7));
    }

    /// <summary>Tồn chuyển sang của các chuyên viên khác (CSDL dùng chung có thể còn hàng từ test khác).</summary>
    private Task<int> OtherCarriedAsync(Guid rep, int y, int m) => app.Db(async db =>
        await db.SessionOpeningStocks.Where(o => o.Qty > 0 && o.RepId != rep && db.MonthSessions.Any(s => s.Id == o.SessionId && s.Year == y && s.Month == m)).SumAsync(o => (int?)o.Qty) ?? 0);

    [Fact]
    public async Task BR183_review_last_year_null_without_data()
    {
        await SellAsync(new DateOnly(Y, 8, 5), 100);
        Assert.Null(await app.CloseMonthWithSessionAsync(Y, 8));
        var r = await ReviewAsync(Y, 8);
        Assert.Equal(100, r.Quantity);
        Assert.Null(r.QuantityLastYear);
        Assert.Null(r.PctVsLastYear);
        Assert.Equal(0, r.QuantityPrevMonth);
        Assert.Null(r.PctVsPrevMonth);
    }

    [Fact]
    public async Task BR177_review_snapshot_not_changed_by_later_visits()
    {
        await SellAsync(new DateOnly(Y, 4, 5), 100);
        Assert.Null(await app.CloseMonthWithSessionAsync(Y, 4));
        var before = (await app.SessionAsync(Y, 4))!.ReviewJson;
        // Tổng hợp không sửa được tháng đã chốt; test gỡ khóa thẳng trong CSDL rồi thêm phiếu lùi ngày
        await app.Db(db => db.MonthCloses.Where(c => c.Year == Y && c.Month == 4).ExecuteDeleteAsync());
        await SellAsync(new DateOnly(Y, 4, 20), 50);
        using (app.Clock.Freeze(Vn(Y, 5, 3))) await app.EnsureAsync();
        var s = (await app.SessionAsync(Y, 4))!;
        await app.SystemAsync<MonthSessionService, int>(async svc => { await svc.RefreshDirectiveActualsAsync(s.Id, new DateOnly(Y, 4, 30)); return 0; });
        Assert.Equal(before, (await app.SessionAsync(Y, 4))!.ReviewJson);
        Assert.Equal(100, (await ReviewAsync(Y, 4)).Quantity);
    }
}
