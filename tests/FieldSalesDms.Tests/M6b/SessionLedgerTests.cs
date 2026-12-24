using FieldSalesDms.Tests.M4;
using FieldSalesDms.Tests.M7;
using FieldSalesDms.Web.Domain;
using FieldSalesDms.Web.Services;
using static FieldSalesDms.Tests.M6b.M6bKit;

namespace FieldSalesDms.Tests.M6b;

/// <summary>Sổ hàng theo chuyên viên trong phiên, hàng vừa nhận (BR-174), chỉ số phiên (BR-176). Năm 2047 (cùng kỳ 12/2046).</summary>
[Collection(nameof(AppCollection))]
public class SessionLedgerTests(AppFixture app)
{
    private const int Y = 2047;

    private Task<IReadOnlyList<SessionLedgerRow>> LedgerAsync(string phone, int sessionId, DateOnly asOf) =>
        app.AsAsync<SessionStockService, IReadOnlyList<SessionLedgerRow>>(phone, (svc, s) => svc.LedgerAsync(s, sessionId, asOf));

    [Fact]
    public async Task BR174_ledger_row_equation()
    {
        var sc = await StockScenario.CreateAsync(app, Y, 1);
        await sc.SettleAsync();
        await sc.NextMonthActivityAsync();
        var id = await app.AddSessionAsync(Y, 2, SessionStatus.Open);
        using var _ = app.Clock.Freeze(Vn(Y, 2, 15));
        var row = (await LedgerAsync(Admin, id, new DateOnly(Y, 2, 15))).Single(r => r.RepId == sc.Rep.Id);
        Assert.Equal((178, 300, 250, 0, 228), (row.Opening, row.Received, row.Sold, row.Adjusted, row.OnHand));
        Assert.True(row.OpeningProvisional); // tháng 1 chưa chốt sổ
        Assert.Null(row.SeenAtUtc);
        Assert.Equal(228, Assert.Single(row.Products).OnHand);
    }

    [Fact]
    public async Task BR174_days_of_cover_from_28_day_average()
    {
        var rep = await app.NewRepAsync();
        var p = (await app.NewProductAsync()).Id;
        var o = await app.NewOutletAtAsync(rep.Id);
        await app.InsertReceiptAsync(rep, new DateOnly(Y, 3, 1), p, qty: 456);
        await app.InsertVisitAsync(rep.Id, o, lines: [(p, 228)], visitedAtUtc: Vn(Y, 3, 10));
        var id = await app.AddSessionAsync(Y, 3, SessionStatus.Open);
        using var _ = app.Clock.Freeze(Vn(Y, 3, 29));
        var row = (await LedgerAsync(Admin, id, new DateOnly(Y, 3, 29))).Single(r => r.RepId == rep.Id);
        Assert.Equal(228, row.OnHand);
        Assert.Equal(24.0m, row.DaysOfCover); // 228 bao / 24 ngày làm việc = 9,5 bao/ngày
        Assert.Equal(24.0m, row.Products.Single().DaysOfCover);
    }

    [Fact]
    public async Task BR174_new_receipt_visible_immediately_for_admin_supervisor_analyst()
    {
        await app.AddSessionAsync(Y, 4, SessionStatus.Open);
        var rep = await app.NewRepAsync(app.BranchAId);
        var p = (await app.NewProductAsync()).Id;
        var other = await app.NewSupervisorAsync(await app.NewBranchAsync());
        using var _ = app.Clock.Freeze(Vn(Y, 4, 10));
        var before = app.Clock.UtcNow.AddSeconds(-1).Ticks;
        await app.ReceiveAsync(rep, (p, 500));
        foreach (var phone in new[] { Admin, SupervisorA, Analyst })
        {
            var batch = await app.AsAsync<SessionStockService, SessionReceiptBatch>(phone, (svc, s) => svc.ReceiptsAsync(s, Y, 4, before));
            var r = Assert.Single(batch.Items, x => x.RepId == rep.Id);
            Assert.Equal(500, r.Qty);
            Assert.True(batch.NextTicks > before);
        }
        // Giám sát phân hiệu khác cũng thấy, vì Giám sát xem cả phòng (BR-51)
        var seen = await app.AsAsync<SessionStockService, SessionReceiptBatch>(other.PhoneNumber!, (svc, s) => svc.ReceiptsAsync(s, Y, 4, before));
        Assert.Contains(seen.Items, x => x.RepId == rep.Id);
    }

    [Fact]
    public async Task BR51_supervisor_ledger_covers_whole_department()
    {
        var id = await app.AddSessionAsync(Y, 5, SessionStatus.Open);
        var a = await app.NewRepAsync(app.BranchAId);
        var b = await app.NewRepAsync(app.BranchBId);
        var p = (await app.NewProductAsync()).Id;
        await app.InsertReceiptAsync(a, new DateOnly(Y, 5, 3), p, qty: 40);
        await app.InsertReceiptAsync(b, new DateOnly(Y, 5, 3), p, qty: 60);
        using var _ = app.Clock.Freeze(Vn(Y, 5, 10));
        var rows = await LedgerAsync(SupervisorA, id, new DateOnly(Y, 5, 10));
        Assert.Contains(rows, r => r.RepId == a.Id && r.Received == 40);
        Assert.Contains(rows, r => r.RepId == b.Id && r.Received == 60);
        Assert.Contains(await LedgerAsync(Admin, id, new DateOnly(Y, 5, 10)), r => r.RepId == b.Id);
    }

    [Fact]
    public async Task BR176_summary_elapsed_and_same_day_last_year()
    {
        Assert.Equal((13, 27), SessionStockService.WorkingDays(2026, 12, new DateOnly(2026, 12, 15)));
        var rep = await app.NewRepAsync();
        var p = (await app.NewProductAsync()).Id;
        var o = await app.NewOutletAtAsync(rep.Id);
        await app.InsertVisitAsync(rep.Id, o, lines: [(p, 5200)], visitedAtUtc: Vn(Y, 12, 9));
        await app.InsertVisitAsync(rep.Id, o, lines: [(p, 5000)], visitedAtUtc: Vn(Y - 1, 12, 10));
        await app.InsertVisitAsync(rep.Id, o, lines: [(p, 700)], visitedAtUtc: Vn(Y - 1, 12, 20)); // sau cùng ngày năm trước
        var asOf = new DateOnly(Y, 12, 15);
        var sum = await app.AsAsync<SessionStockService, SessionSummary>(Admin, (svc, s) => svc.SummaryAsync(s, Y, 12, asOf));
        var (index, total) = SessionStockService.WorkingDays(Y, 12, asOf);
        Assert.Equal(Math.Round(100m * index / total, 1, MidpointRounding.AwayFromZero), sum.ElapsedPct);
        Assert.Equal((5200, 5000, 5700), (sum.SoldQty, sum.SoldQtyLastYearSameDay, sum.SoldQtyLastYearFullMonth));
        Assert.Equal(4.0m, sum.PctVsLastYear);
        Assert.Equal(48.1m, Math.Round(100m * 13 / 27, 1));
    }
}
