using FieldSalesDms.Tests.M4;
using FieldSalesDms.Web.Domain;
using FieldSalesDms.Web.Services;
using Microsoft.EntityFrameworkCore;
using static FieldSalesDms.Tests.M7.M7Kit;

namespace FieldSalesDms.Tests.M7;

/// <summary>
/// Đối chiếu tháng (BR-73) theo demo A22, tháng 3/2024: P1 đầu 60, nhận 820, bán 788 → sổ 92, đếm 90; P3 đầu 10, nhận 100, bán 96, hỏng −4 → sổ 10, đếm 10.
/// Mỗi test một chuyên viên mới nên không lẫn số; tháng 3/2024 không bị test nào chốt sổ.
/// </summary>
[Collection(nameof(AppCollection))]
public class SettlementTests(AppFixture app)
{
    private const int Y = 2024, M = 3;
    private static readonly DateTime Now = Vn(2024, 4, 5, 9);
    private static readonly string Sign = "data:image/png;base64," + Convert.ToBase64String(TestImages.Png(200, 80));

    private Task<SettlementDemo> DemoAsync() => app.SettlementDemoAsync(counted: false);

    private Task<SettlementDemo> CountedDemoAsync() => app.SettlementDemoAsync();

    private async Task<T> As<T>(Guid user, Func<SettlementService, UserScope, Task<T>> act)
    {
        using var _ = app.Clock.Freeze(Now);
        return await app.AsUser(user, act);
    }

    private async Task<T> AsAnalyst<T>(Func<SettlementService, UserScope, Task<T>> act) => await As(await app.UserIdAsync(Analyst), act);

    private Task<MonthlySettlement> DraftAsync(AppUser rep, int y = Y, int m = M) => AsAnalyst((svc, _) => svc.CreateOrRefreshDraftAsync(rep.Id, y, m));

    private Task<MonthlySettlement> ReloadAsync(int id) => app.Db(db => db.MonthlySettlements.Include(x => x.Lines).SingleAsync(x => x.Id == id));

    [Fact]
    public async Task BR73_lines_match_documents()
    {
        var d = await CountedDemoAsync();
        var st = await ReloadAsync((await DraftAsync(d.Rep)).Id);
        Assert.Equal(SettlementStatus.Draft, st.Status);
        var l1 = st.Lines.Single(l => l.ProductId == d.P1);
        Assert.Equal((60, 820, 788, 0, 92, 90, -2, 0), (l1.Opening, l1.Received, l1.Sold, l1.Adjusted, l1.BookClosing, l1.Counted, l1.Difference, l1.Corrected));
        var l3 = st.Lines.Single(l => l.ProductId == d.P3);
        Assert.Equal((10, 100, 96, -4, 10, 10, 0), (l3.Opening, l3.Received, l3.Sold, l3.Adjusted, l3.BookClosing, l3.Counted, l3.Difference));
        Assert.Equal(15_000m * (788 + 96), st.TotalRevenue);
        Assert.Equal(3, st.VisitCount); // phiếu hủy không tính, phiếu không bán vẫn tính
        Assert.Equal(2, st.ReceiptCount);
    }

    [Fact]
    public async Task BR73_book_closing_equals_book_balance_at_month_end()
    {
        var d = await CountedDemoAsync();
        var st = await DraftAsync(d.Rep);
        await AsAnalyst((svc, s) => svc.CreateCorrectionAsync(s, st.Id));
        st = await ReloadAsync(st.Id);
        var closing = await app.AsUser<StockService, IReadOnlyDictionary<int, int>>(d.Rep.Id, (svc, _) => svc.GetBookBalanceAsync(d.Rep.Id, new DateOnly(2024, 4, 1)));
        foreach (var l in st.Lines) Assert.Equal(closing.GetValueOrDefault(l.ProductId), l.BookClosing + l.Corrected);
    }

    [Fact]
    public async Task BR73_month_boundary_uses_business_date_not_saved_time()
    {
        var d = await CountedDemoAsync();
        // Lập 23:58 ngày 31/3 giờ VN, gửi lên 00:05 ngày 1/4: ngày nghiệp vụ vẫn là 31/3
        var late = await app.InsertVisitAsync(d.Rep.Id, d.Outlet, lines: [(d.P1, 10)], visitedAtUtc: new DateTime(2024, 3, 31, 17, 5, 0, DateTimeKind.Utc));
        await app.Db(db => db.Visits.Where(v => v.Id == late).ExecuteUpdateAsync(x => x.SetProperty(v => v.BusinessDate, new DateOnly(2024, 3, 31))));

        var march = await ReloadAsync((await DraftAsync(d.Rep)).Id);
        Assert.Equal(798, march.Lines.Single(l => l.ProductId == d.P1).Sold);
        var april = await AsAnalyst((svc, _) => svc.ComputeLinesAsync(d.Rep.Id, 2024, 4, null));
        Assert.Equal(march.Lines.Single(l => l.ProductId == d.P1).BookClosing, april.Single(l => l.ProductId == d.P1).Opening);
    }

    [Fact]
    public async Task BR73_count_on_day_2_rolls_back_to_month_end()
    {
        var d = await DemoAsync();
        await app.InsertVisitAsync(d.Rep.Id, d.Outlet, lines: [(d.P1, 30)], visitedAtUtc: Vn(2024, 4, 1, 9));
        await app.InsertReceiptAsync(d.Rep, new DateOnly(2024, 4, 1), d.P1, qty: 50);
        // Kiểm kê 2/4 lúc 10:00: sổ lúc kiểm 92 − 30 + 50 = 112, đếm 110
        await app.InsertCountAsync(d.Rep, Y, M, Vn(2024, 4, 2, 10), (d.P1, 112, 110), (d.P3, 10, 10));
        var l1 = (await ReloadAsync((await DraftAsync(d.Rep)).Id)).Lines.Single(l => l.ProductId == d.P1);
        Assert.Equal((92, 90, -2), (l1.BookClosing, l1.Counted, l1.Difference));
    }

    [Fact]
    public async Task BR73_correction_dated_month_end_updates_on_hand_now_and_next_opening()
    {
        var d = await CountedDemoAsync();
        await app.CloseDayAsync(d.Rep.Id, new DateOnly(2024, 4, 1));
        await app.CloseDayAsync(d.Rep.Id, new DateOnly(2024, 4, 2));
        var before = (await app.OnHandAsync(d.Rep.Id))[d.P1];
        var st = await DraftAsync(d.Rep);

        var (adj, error) = await AsAnalyst((svc, s) => svc.CreateCorrectionAsync(s, st.Id));
        Assert.Null(error);
        var saved = await app.Db(db => db.StockAdjustments.Include(a => a.Lines).SingleAsync(a => a.Id == adj!.Id));
        Assert.Equal(new DateTime(2024, 3, 31, 16, 59, 59, DateTimeKind.Utc), saved.AdjustedAtUtc);
        Assert.Equal(new DateOnly(2024, 3, 31), saved.BusinessDate);
        Assert.Equal((AdjustmentReason.CountCorrection, st.Id), (saved.Reason, saved.MonthlySettlementId));
        Assert.Equal(-2, Assert.Single(saved.Lines).Quantity);

        var l1 = (await ReloadAsync(st.Id)).Lines.Single(l => l.ProductId == d.P1);
        Assert.Equal((92, -2, -2, 0), (l1.BookClosing, l1.Difference, l1.Corrected, l1.Remaining));
        Assert.Equal(before - 2, (await app.OnHandAsync(d.Rep.Id))[d.P1]);
        var april = await AsAnalyst((svc, _) => svc.ComputeLinesAsync(d.Rep.Id, 2024, 4, null));
        Assert.Equal(90, april.Single(l => l.ProductId == d.P1).Opening);

        // Lập lần hai không còn gì để điều chỉnh
        Assert.Equal(SettlementService.NothingToCorrect, (await AsAnalyst((svc, s) => svc.CreateCorrectionAsync(s, st.Id))).Error);
    }

    [Fact]
    public async Task BR73_cannot_send_to_rep_with_uncorrected_difference()
    {
        var d = await CountedDemoAsync();
        var st = await DraftAsync(d.Rep);
        Assert.Equal("Còn chênh lệch chưa điều chỉnh.", await AsAnalyst((svc, s) => svc.SendToRepAsync(s, st.Id)));
        Assert.Equal(SettlementStatus.Draft, (await ReloadAsync(st.Id)).Status);
    }

    [Fact]
    public async Task BR73_cannot_send_to_rep_without_explanation()
    {
        var d = await CountedDemoAsync();
        var st = await DraftAsync(d.Rep);
        await AsAnalyst((svc, s) => svc.CreateCorrectionAsync(s, st.Id));
        Assert.Equal("Cần giải trình chênh lệch.", await AsAnalyst((svc, s) => svc.SendToRepAsync(s, st.Id)));
        Assert.Null(await AsAnalyst((svc, s) => svc.SaveExplanationAsync(s, st.Id, "Rơi vỡ 2 bao khi vận chuyển")));
        Assert.Null(await AsAnalyst((svc, s) => svc.SendToRepAsync(s, st.Id)));
        Assert.Equal(SettlementStatus.WaitingRep, (await ReloadAsync(st.Id)).Status);
    }

    [Fact]
    public async Task BR73_full_flow_draft_waiting_signed_approved()
    {
        var d = await CountedDemoAsync();
        var st = await DraftAsync(d.Rep);
        Assert.Null(await AsAnalyst((svc, s) => svc.RequestExplanationAsync(s, st.Id, null)));
        var req = await app.Db(db => db.SupplementRequests.SingleAsync(r => r.RepId == d.Rep.Id && r.CheckCode == ComplianceIssue.SettlementOpen));
        Assert.Equal(("MonthlySettlement", "2024-03"), (req.EntityType, req.EntityId));
        Assert.Equal(SettlementService.RequestAlreadyOpen, await AsAnalyst((svc, s) => svc.RequestExplanationAsync(s, st.Id, null)));

        Assert.Null(await As(d.Rep.Id, (svc, s) => svc.SaveExplanationAsync(s, st.Id, "Hỏng 2 bao do mưa")));
        Assert.Equal(SupplementStatus.Responded, (await app.Db(db => db.SupplementRequests.SingleAsync(r => r.Id == req.Id))).Status);
        await AsAnalyst((svc, s) => svc.CreateCorrectionAsync(s, st.Id));
        Assert.Equal(SettlementService.NotWaitingRep, await As(d.Rep.Id, (svc, s) => svc.SignAsync(s, st.Id, Sign)));
        Assert.Null(await AsAnalyst((svc, s) => svc.SendToRepAsync(s, st.Id)));
        Assert.Equal(SettlementService.NotSigned, await AsAnalyst((svc, s) => svc.ApproveAsync(s, st.Id)));
        Assert.Equal(SettlementService.NeedSettlementSignature, await As(d.Rep.Id, (svc, s) => svc.SignAsync(s, st.Id, null)));
        Assert.Null(await As(d.Rep.Id, (svc, s) => svc.SignAsync(s, st.Id, Sign)));
        var signed = await ReloadAsync(st.Id);
        Assert.Equal(SettlementStatus.Signed, signed.Status);
        Assert.NotNull(signed.RepSignaturePhotoId);

        Assert.Null(await AsAnalyst((svc, s) => svc.ApproveAsync(s, st.Id)));
        var approved = await ReloadAsync(st.Id);
        Assert.Equal(SettlementStatus.Approved, approved.Status);
        Assert.Equal(64, approved.ApprovedLinesHash!.Length);
        Assert.True(await AsAnalyst((svc, _) => svc.IsStillValidAsync(st.Id)));
        Assert.Equal(SupplementStatus.Closed, (await app.Db(db => db.SupplementRequests.SingleAsync(r => r.Id == req.Id))).Status);

        // Sửa phiếu sau khi duyệt: bản duyệt không còn khớp
        await app.InsertVisitAsync(d.Rep.Id, d.Outlet, lines: [(d.P3, 1)], visitedAtUtc: Vn(2024, 3, 28));
        Assert.False(await AsAnalyst((svc, _) => svc.IsStillValidAsync(st.Id)));
    }

    [Fact]
    public async Task BR73_other_rep_cannot_sign_and_supervisor_cannot_approve()
    {
        var d = await CountedDemoAsync();
        var st = await DraftAsync(d.Rep);
        var other = await app.NewRepAsync();
        await Assert.ThrowsAsync<ForbiddenException>(() => As(other.Id, (svc, s) => svc.SignAsync(s, st.Id, Sign)));
        await Assert.ThrowsAsync<ForbiddenException>(async () => await As(await app.UserIdAsync(Supervisor), (svc, s) => svc.ApproveAsync(s, st.Id)));
    }

    [Fact]
    public async Task BR73_document_change_after_send_resets_to_draft()
    {
        var d = await CountedDemoAsync();
        var st = await DraftAsync(d.Rep);
        await AsAnalyst((svc, s) => svc.CreateCorrectionAsync(s, st.Id));
        await AsAnalyst((svc, s) => svc.SaveExplanationAsync(s, st.Id, "Hỏng 2 bao"));
        await AsAnalyst((svc, s) => svc.SendToRepAsync(s, st.Id));
        await As(d.Rep.Id, (svc, s) => svc.SignAsync(s, st.Id, Sign));
        Assert.Equal(SettlementStatus.Signed, (await ReloadAsync(st.Id)).Status);

        // Tổng hợp sửa phiếu đơn tháng 3 (có lý do, BR-41)
        await app.Db(db => db.VisitLines.Where(l => l.Visit.RepId == d.Rep.Id && l.ProductId == d.P3).ExecuteUpdateAsync(x => x.SetProperty(l => l.Quantity, 95)));
        await DraftAsync(d.Rep);
        var reset = await ReloadAsync(st.Id);
        Assert.Equal(SettlementStatus.Draft, reset.Status);
        Assert.Null(reset.RepSignaturePhotoId);
        Assert.Equal(95, reset.Lines.Single(l => l.ProductId == d.P3).Sold);
        var key = reset.AuditKey;
        Assert.True(await app.Db(db => db.AuditLogs.AnyAsync(a => a.Key == key && a.Reason == SettlementService.ChangedAfterSend)));
    }

    [Fact]
    public async Task BR73_opening_provisional_when_previous_month_not_approved()
    {
        var d = await CountedDemoAsync();
        Assert.True((await DraftAsync(d.Rep)).IsProvisionalOpening);
        // Tháng 2 đã duyệt → tồn đầu tháng 3 không còn "tạm"
        await app.Db(async db =>
        {
            db.MonthlySettlements.Add(new MonthlySettlement { RepId = d.Rep.Id, Year = 2024, Month = 2, Status = SettlementStatus.Approved, CreatedAtUtc = Now, UpdatedAtUtc = Now });
            return await db.SaveChangesAsync();
        });
        Assert.False((await DraftAsync(d.Rep)).IsProvisionalOpening);
    }

    [Fact]
    public async Task BR115_approve_triggers_kpi_recompute()
    {
        var d = await CountedDemoAsync();
        var st = await DraftAsync(d.Rep);
        Assert.Null(await app.AsUser<IStockAccuracySource, IReadOnlyList<(int Book, int Counted)>?>(d.Rep.Id, (src, _) => src.GetApprovedLinesAsync(d.Rep.Id, Y, M, default)));
        await AsAnalyst((svc, s) => svc.CreateCorrectionAsync(s, st.Id));
        await AsAnalyst((svc, s) => svc.SaveExplanationAsync(s, st.Id, "Hỏng 2 bao"));
        await AsAnalyst((svc, s) => svc.SendToRepAsync(s, st.Id));
        await As(d.Rep.Id, (svc, s) => svc.SignAsync(s, st.Id, Sign));
        Assert.Null(await AsAnalyst((svc, s) => svc.ApproveAsync(s, st.Id)));

        var k12 = await app.Db(db => db.KpiResults.SingleAsync(r => r.RepId == d.Rep.Id && r.Year == Y && r.Month == M && r.KpiCode == "K12"));
        Assert.Null(k12.MissingReason);
        Assert.Equal(Math.Round(KpiFormulas.StockAccuracy([(92, 90), (10, 10)]), 2), k12.Actual); // (1 − 2/102) × 100 = 98,04
    }

    [Fact]
    public async Task BR73_draft_created_when_stock_count_submitted()
    {
        var rep = await app.NewRepAsync();
        var p = (await app.NewProductAsync()).Id;
        var outlet = await app.NewOutletAtAsync(rep.Id);
        await app.InsertReceiptAsync(rep, new DateOnly(2026, 11, 3), p, qty: 100);
        await app.InsertVisitAsync(rep.Id, outlet, lines: [(p, 40)], visitedAtUtc: Vn(2026, 11, 10));
        using var _ = app.Clock.Freeze(Vn(2026, 11, 30, 16));
        var (_, error) = await app.AsUser<SettlementService, (StockCount?, string?)>(rep.Id,
            (svc, s) => svc.SubmitCountAsync(s, 2026, 11, new Dictionary<int, int> { [p] = 58 }, new Dictionary<int, int> { [p] = 60 }, Sign));
        Assert.Null(error);
        var st = await app.Db(db => db.MonthlySettlements.Include(x => x.Lines).SingleAsync(x => x.RepId == rep.Id && x.Year == 2026 && x.Month == 11));
        Assert.Equal(SettlementStatus.Draft, st.Status);
        Assert.Equal((60, 58, -2), (st.Lines[0].BookClosing, st.Lines[0].Counted, st.Lines[0].Difference));
    }

    [Fact]
    public async Task BR70_C8_reads_real_settlements()
    {
        var d = await CountedDemoAsync();
        var st = await DraftAsync(d.Rep);
        var states = await app.AsUser<IMonthEndStatusSource, IReadOnlyList<SettlementState>>(d.Rep.Id, (src, _) => src.SettlementsAsync(Y, M));
        Assert.Contains(states, x => x.RepId == d.Rep.Id && x.Status == SettlementStatus.Draft && x.SettlementId == st.Id);
    }
}
