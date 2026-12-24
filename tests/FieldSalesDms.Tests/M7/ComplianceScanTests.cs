using FieldSalesDms.Tests.M4;
using FieldSalesDms.Web.Domain;
using FieldSalesDms.Web.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using static FieldSalesDms.Tests.M7.M7Kit;

namespace FieldSalesDms.Tests.M7;

/// <summary>
/// Quét hồ sơ thiếu C1..C8 (BR-70) và bản có dấu (BR-151). Hôm nay = 15/05/2030 (thứ Tư, lịch trùng 5/2024 của bản kế hoạch).
/// Mỗi test một chuyên viên mới và lọc theo chuyên viên đó, vì CSDL dùng chung.
/// </summary>
[Collection(nameof(AppCollection))]
public class ComplianceScanTests(AppFixture app)
{
    private static readonly DateTime Now = Vn(2030, 5, 15, 10);
    private static DateOnly D(int day, int month = 5) => new(2030, month, day);
    private static readonly ComplianceQuery May = new(D(1), D(31));

    private async Task<IReadOnlyList<ComplianceItem>> ScanAsync(Guid repId, ComplianceQuery? q = null, IMonthEndStatusSource? source = null, string phone = Analyst)
    {
        using var _ = app.Clock.Freeze(Now);
        await using var scope = app.ScopeAs(await app.UserIdAsync(phone));
        var sp = scope.ServiceProvider;
        var svc = source is null ? sp.GetRequiredService<ComplianceService>() : ActivatorUtilities.CreateInstance<ComplianceService>(sp, source);
        return await svc.ScanAsync(await sp.GetRequiredService<ScopeService>().CurrentAsync(), (q ?? May) with { RepId = repId });
    }

    private async Task<int> VisitAsync(Guid repId, int outletId, DateOnly day, bool sold = true, VisitFlags flags = VisitFlags.None, bool photo = false, bool cancelled = false,
        string? explanation = null, int productId = 0)
    {
        var id = await app.InsertVisitAsync(repId, outletId, lines: sold ? [(productId, 5)] : null, visitedAtUtc: Vn(day.Year, day.Month, day.Day), cancelled: cancelled);
        Guid? photoId = photo ? await app.VisitPhotoAsync(repId, fallback: flags.HasFlag(VisitFlags.PhotoFallback)) : null;
        await app.Db(db => db.Visits.Where(v => v.Id == id).ExecuteUpdateAsync(x => x.SetProperty(v => v.Flags, flags).SetProperty(v => v.PhotoId, photoId).SetProperty(v => v.Explanation, explanation)));
        return id;
    }

    private async Task<(AppUser Rep, int ProductId)> RepAsync(int? branchId = null) => (await app.NewRepAsync(branchId), (await app.NewProductAsync()).Id);

    [Fact]
    public async Task BR70_C1_visit_without_required_photo_is_listed()
    {
        var (rep, p) = await RepAsync();
        var plain = await app.NewOutletAtAsync(rep.Id);
        var familiar = await app.NewOutletAtAsync(rep.Id, verified: true, frontPhoto: true);
        var noPhoto = await VisitAsync(rep.Id, plain, D(10), productId: p);
        await VisitAsync(rep.Id, familiar, D(10), sold: false);
        var fallback = await VisitAsync(rep.Id, plain, D(11), flags: VisitFlags.PhotoFallback, photo: true, productId: p);
        await VisitAsync(rep.Id, plain, D(12), cancelled: true, productId: p);

        var items = (await ScanAsync(rep.Id)).Where(i => i.Issue == ComplianceIssue.MissingPhoto).ToList();
        Assert.Equal(2, items.Count);
        Assert.Contains(items, i => i.EntityId == noPhoto.ToString() && i.Severity == ComplianceSeverity.Missing && i.Date == D(10) && i.EntityType == "Visit");
        Assert.Contains(items, i => i.EntityId == fallback.ToString() && i.Severity == ComplianceSeverity.Review && i.Detail.Contains("dự phòng"));
    }

    [Fact]
    public async Task BR70_C2_far_or_no_gps_without_explanation()
    {
        var (rep, p) = await RepAsync();
        var o = await app.NewOutletAtAsync(rep.Id);
        var far = await VisitAsync(rep.Id, o, D(10), flags: VisitFlags.FarFromOutlet, photo: true, productId: p);
        var noGps = await VisitAsync(rep.Id, o, D(11), flags: VisitFlags.NoGps, photo: true, productId: p);
        await VisitAsync(rep.Id, o, D(12), flags: VisitFlags.FarFromOutlet, photo: true, explanation: "Gặp chủ ở chợ", productId: p);

        var items = (await ScanAsync(rep.Id)).Where(i => i.Issue == ComplianceIssue.LocationUnexplained).ToList();
        Assert.Equal(new[] { far, noGps }.Select(x => x.ToString()).Order(), items.Select(i => i.EntityId).Order());
        Assert.All(items, i => Assert.Equal(ComplianceSeverity.Missing, i.Severity));
    }

    [Fact]
    public async Task BR70_C3_receipt_pending_over_2_days_or_needs_supplement()
    {
        var (rep, p) = await RepAsync();
        var old = await app.InsertReceiptAsync(rep, D(12), p);
        await app.InsertReceiptAsync(rep, D(14), p);
        var bad = await app.InsertReceiptAsync(rep, D(15), p, ReceiptCheckStatus.NeedsSupplement, "Ảnh mờ");
        await app.InsertReceiptAsync(rep, D(10), p, ReceiptCheckStatus.Checked);

        var items = (await ScanAsync(rep.Id)).Where(i => i.Issue == ComplianceIssue.ReceiptPending).ToList();
        Assert.Equal(new[] { bad, old }.Select(x => x.ToString()).Order(), items.Select(i => i.EntityId).Order());
        Assert.Contains(items, i => i.EntityId == bad.ToString() && i.Severity == ComplianceSeverity.Missing && i.Detail.Contains("Ảnh mờ"));
    }

    [Fact]
    public async Task BR70_C4_working_day_not_closed_or_unsigned()
    {
        var (rep, p) = await RepAsync();
        var o = await app.NewOutletAtAsync(rep.Id);
        foreach (var d in new[] { 11, 12, 13, 15 }) await VisitAsync(rep.Id, o, D(d), photo: true, productId: p);
        await app.CloseDayAsync(rep.Id, D(11));
        await app.Db(async db =>
        {
            await db.DayCloses.Where(c => c.RepId == rep.Id && c.BusinessDate == D(11)).ExecuteUpdateAsync(x => x.SetProperty(c => c.SignaturePhotoId, (Guid?)null));
            return 0;
        });
        await app.CloseDayAsync(rep.Id, D(12));
        var sig = await app.NewPhotoAsync(rep.Id, PhotoKind.Signature);
        await app.Db(db => db.DayCloses.Where(c => c.RepId == rep.Id && c.BusinessDate == D(12)).ExecuteUpdateAsync(x => x.SetProperty(c => c.SignaturePhotoId, sig)));
        await app.PlanAsync(rep.Id, D(14), [], [], PlanDayType.Off);
        await app.PlanAsync(rep.Id, D(10), [], [], PlanDayType.Field); // ngày Đi bán không phiếu vẫn phải chốt

        var items = (await ScanAsync(rep.Id)).Where(i => i.Issue == ComplianceIssue.DayNotClosed).OrderBy(i => i.Date).ToList();
        Assert.Equal([D(10), D(11), D(13)], items.Select(i => i.Date!.Value));
        Assert.Contains("chưa ký", items[1].Detail);
        Assert.Equal("2030-05-13", items[2].EntityId);
    }

    [Fact]
    public async Task BR70_C5_weekly_plan_not_submitted_after_deadline()
    {
        var (rep, _) = await RepAsync();
        await app.PlanAsync(rep.Id, D(6), [], []); // tuần 6/5 đã trình
        await app.Db(async db =>
        {
            db.WeeklyPlans.Add(new WeeklyPlan { RepId = rep.Id, WeekStart = D(20), Status = PlanStatus.Draft });
            await db.SaveChangesAsync();
            return 0;
        });

        var items = (await ScanAsync(rep.Id)).Where(i => i.Issue == ComplianceIssue.PlanNotSubmitted).ToList();
        var only = Assert.Single(items); // tuần 13/5 chưa có kế hoạch (hạn CN 12/5); tuần 20/5 chưa tới hạn
        Assert.Equal(("WeeklyPlan", "2030-05-13", D(13)), (only.EntityType, only.EntityId, only.Date));
    }

    [Fact]
    public async Task BR70_C6_outlet_missing_phone_coords_verification_or_license()
    {
        var (rep, _) = await RepAsync();
        async Task<int> Outlet(string? phone = "0912345678", bool coords = true, bool verified = true, DateOnly? license = null, LifecycleStage stage = LifecycleStage.Active)
        {
            var id = await app.NewOutletAtAsync(rep.Id, phone: phone, lat: coords ? 21.0 : null, lng: coords ? 105.0 : null, verified: verified);
            await app.Db(db => db.Outlets.Where(o => o.Id == id).ExecuteUpdateAsync(x => x.SetProperty(o => o.RetailLicenseNo, "GP-9")
                .SetProperty(o => o.RetailLicenseExpiry, license ?? new DateOnly(2032, 1, 1)).SetProperty(o => o.LifecycleStage, stage)));
            return id;
        }
        var noPhone = await Outlet(phone: null);
        var noCoords = await Outlet(coords: false);
        var unverified = await Outlet(verified: false);
        var expiring = await Outlet(license: D(10, 6));
        await Outlet();
        await Outlet(phone: null, stage: LifecycleStage.Closed);

        var items = (await ScanAsync(rep.Id)).Where(i => i.Issue == ComplianceIssue.OutletIncomplete).ToList();
        Assert.Equal(new[] { noPhone, noCoords, unverified, expiring }.Select(x => x.ToString()).Order(), items.Select(i => i.EntityId).Order());
        Assert.Contains(items, i => i.EntityId == noPhone.ToString() && i.Detail.Contains("số điện thoại"));
        Assert.Contains(items, i => i.EntityId == expiring.ToString() && i.Detail.Contains("10/06/2030"));
    }

    [Fact]
    public async Task BR70_C7_stock_count_missing_after_deadline()
    {
        var (rep, _) = await RepAsync();
        var item = Assert.Single(await ScanAsync(rep.Id, May with { Issue = ComplianceIssue.StockCountMissing }));
        Assert.Equal(("StockCount", "2030-04"), (item.EntityType, item.EntityId));

        // Ngày 2/5 vẫn còn hạn: chưa liệt kê
        using (app.Clock.Freeze(Vn(2030, 5, 2, 20)))
        {
            await using var scope = app.ScopeAs(await app.UserIdAsync(Analyst));
            var sp = scope.ServiceProvider;
            var early = await sp.GetRequiredService<ComplianceService>().ScanAsync(await sp.GetRequiredService<ScopeService>().CurrentAsync(),
                new ComplianceQuery(D(1), D(2), RepId: rep.Id, Issue: ComplianceIssue.StockCountMissing));
            Assert.Empty(early);
        }

        await app.Db(async db =>
        {
            db.StockCounts.Add(new StockCount { RepId = rep.Id, Year = 2030, Month = 4, SubmittedAtUtc = Vn(2030, 5, 3), BookAsOfUtc = Vn(2030, 5, 3), IsLate = true });
            await db.SaveChangesAsync();
            return 0;
        });
        Assert.Empty(await ScanAsync(rep.Id, May with { Issue = ComplianceIssue.StockCountMissing }));
    }

    [Fact]
    public async Task BR70_C8_settlement_not_signed_or_approved()
    {
        var (waiting, _) = await RepAsync();
        var (approved, _) = await RepAsync();
        var source = new FixedMonthEnd([new(waiting.Id, 2030, 4, SettlementStatus.WaitingRep, 11), new(approved.Id, 2030, 4, SettlementStatus.Approved, 12)]);

        var item = Assert.Single(await ScanAsync(waiting.Id, May with { Issue = ComplianceIssue.SettlementOpen }, source));
        Assert.Equal(("MonthlySettlement", "2030-04", ComplianceSeverity.Missing), (item.EntityType, item.EntityId, item.Severity));
        Assert.Empty(await ScanAsync(approved.Id, May with { Issue = ComplianceIssue.SettlementOpen }, source));
    }

    [Fact]
    public async Task BR151_signed_report_missing_only_when_setting_on()
    {
        var (rep, _) = await RepAsync();
        var q = May with { Issue = ComplianceIssue.SignedReportMissing };
        Assert.Empty(await ScanAsync(rep.Id, q));
        await SetAsync("RequireSignedMonthlyReport", "true");
        try
        {
            var item = Assert.Single(await ScanAsync(rep.Id, q));
            Assert.Equal(("SignedReport", "2030-04"), (item.EntityType, item.EntityId));
            Assert.Equal("Chưa có báo cáo có dấu", ComplianceText.Label(item.Issue));
            Assert.Empty(await ScanAsync(rep.Id, q, new FixedMonthEnd([], signed: [rep.Id])));
        }
        finally { await SetAsync("RequireSignedMonthlyReport", "false"); }
    }

    [Fact]
    public async Task BR51_supervisor_scan_covers_whole_department()
    {
        var (branchA, branchB) = (await app.NewBranchAsync(), await app.NewBranchAsync());
        var sup = await app.NewSupervisorAsync(branchA);
        var (repA, p) = await RepAsync(branchA);
        var (repB, _) = await RepAsync(branchB);
        await VisitAsync(repA.Id, await app.NewOutletAtAsync(repA.Id), D(10), productId: p);
        await VisitAsync(repB.Id, await app.NewOutletAtAsync(repB.Id), D(10), productId: p);

        Assert.NotEmpty(await ScanAsync(repA.Id, phone: sup.PhoneNumber!));
        Assert.NotEmpty(await ScanAsync(repB.Id, phone: sup.PhoneNumber!));
        Assert.NotEmpty(await ScanAsync(repB.Id));
    }

    [Fact]
    public void BR70_labels_follow_glossary_without_codes()
    {
        Assert.Equal("Thiếu ảnh check-in", ComplianceText.Label(ComplianceIssue.MissingPhoto));
        Assert.Equal("Đối chiếu tháng chưa ký / chưa duyệt", ComplianceText.Label(ComplianceIssue.SettlementOpen));
        Assert.All(Enum.GetValues<ComplianceIssue>(), i => Assert.DoesNotMatch(@"\bC\d\b", ComplianceText.Label(i)));
    }

    private Task SetAsync(string key, string value) =>
        app.Db(db => db.Settings.Where(s => s.Key == key).ExecuteUpdateAsync(x => x.SetProperty(s => s.Value, value)));

    private sealed class FixedMonthEnd(IReadOnlyList<SettlementState> settlements, IReadOnlyCollection<Guid>? signed = null) : IMonthEndStatusSource
    {
        public Task<IReadOnlyList<SettlementState>> SettlementsAsync(int year, int month, CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyList<SettlementState>>(settlements.Where(x => x.Year == year && x.Month == month).ToList());

        public Task<IReadOnlySet<Guid>> SignedReportRepsAsync(int year, int month, CancellationToken ct = default) =>
            Task.FromResult<IReadOnlySet<Guid>>((signed ?? []).ToHashSet());
    }
}
