using System.Net;
using FieldSalesDms.Web.Domain;
using FieldSalesDms.Web.Services;
using ClosedXML.Excel;
using Microsoft.EntityFrameworkCore;
using static FieldSalesDms.Tests.M6.KpiScenario;

namespace FieldSalesDms.Tests.M6;

/// <summary>
/// Diễn biến (A42, BR-218) tại /admin/dien-bien. Hôm nay thứ Tư 18/11/2026; tuần cuối là tuần đã hết 09/11–15/11, khoảng 8 tuần bắt đầu 21/09.
/// Phân hiệu riêng, chuyên viên A (P1) và B (P2, P1). Tuần đầu: A bán P1 10 bao ở O1, O2; B bán P2 50 bao ở O4. Tuần cuối: A bán P1 12 bao ở O1, O2, O3;
/// B bán P2 10 bao ở O4 và P1 6 bao ở O5. Năm trước (lùi 364 ngày, tuần 10/11/2025): A bán P1 30 bao.
/// </summary>
[Collection(nameof(AppCollection))]
public class TrendTests(AppFixture app)
{
    private static readonly DateOnly Today = new(2026, 11, 18), FirstWeek = new(2026, 9, 21), LastWeek = new(2026, 11, 9);

    private sealed record Kit(int BranchId, AppUser A, AppUser B, string AreaB, Product P1, Product P2, int[] Outlets)
    {
        public string KeyA => TrendService.RepKey(A.Id);
        public string KeyB => TrendService.RepKey(B.Id);
        public string KeyBranch => "b" + BranchId;
    }

    private async Task<Kit> KitAsync()
    {
        var branch = await app.NewBranchAsync();
        var (a, b) = (await app.NewRepAsync(branch), await app.NewRepAsync(branch));
        var (_, communeA) = await app.NewAreaAsync(branch, a.Id);
        var (areaB, communeB) = await app.NewAreaAsync(branch, b.Id);
        var (p1, p2) = (await app.NewProductAsync("Diễn biến 1 " + TestData.Unique(), price: 20_000), await app.NewProductAsync("Diễn biến 2 " + TestData.Unique(), price: 30_000));
        var outlets = await Db(app, async db =>
        {
            var list = Enumerable.Range(0, 5).Select(i => new Outlet
            {
                Code = "DB" + TestData.Unique(), Name = $"Điểm diễn biến {i + 1}", CommuneId = i < 3 ? communeA : communeB, AssignedRepId = i < 3 ? a.Id : b.Id,
                IsVerified = true, LifecycleStage = LifecycleStage.Active,
            }).ToList();
            db.Outlets.AddRange(list);
            await db.SaveChangesAsync();
            return list.Select(o => o.Id).ToArray();
        });
        var areaName = await Db(app, db => db.SalesAreas.Where(x => x.Id == areaB).Select(x => x.Name).SingleAsync());
        var k = new Kit(branch, a, b, areaName, p1, p2, outlets);
        var (w0, w1) = (FirstWeek.AddDays(1), LastWeek.AddDays(1));
        await VisitAsync(a, outlets[0], w0, p1, 10);
        await VisitAsync(a, outlets[1], w0, p1, 10);
        await VisitAsync(b, outlets[3], w0, p2, 50);
        await VisitAsync(a, outlets[0], w1, p1, 12);
        await VisitAsync(a, outlets[1], w1, p1, 12);
        await VisitAsync(a, outlets[2], w1, p1, 12);
        await VisitAsync(b, outlets[3], w1, p2, 10);
        await VisitAsync(b, outlets[4], w1, p1, 6);
        await VisitAsync(a, outlets[0], new DateOnly(2025, 11, 11), p1, 30);
        return k;
    }

    private Task<int> VisitAsync(AppUser rep, int outlet, DateOnly day, Product p, int qty) => Db(app, async db =>
    {
        var at = Vn(day, 9);
        var v = new Visit
        {
            ClientId = Guid.NewGuid(), RepId = rep.Id, OutletId = outlet, StartedAtUtc = at.AddMinutes(-5), VisitedAtUtc = at, ReceivedAtUtc = at, BusinessDate = day,
            Result = VisitResult.Sold, EntryMode = EntryMode.OnSite, Status = VisitStatus.Saved,
        };
        v.Lines.Add(new VisitLine { ProductId = p.Id, Quantity = qty, UnitPrice = p.Price, Amount = p.Price * qty });
        v.TotalAmount = v.Lines.Sum(l => l.Amount);
        db.Visits.Add(v);
        await db.SaveChangesAsync();
        return v.Id;
    });

    private Task<TrendView?> AsAdminAsync(string key, int? product = null, int? weeks = null) =>
        app.AsAdminAsync<TrendService, TrendView?>((t, s) => t.GetAsync(s, key, product, weeks, Today));

    [Fact]
    public async Task BR218_finished_weeks_change_first_to_last_and_same_week_last_year()
    {
        var k = await KitAsync();
        var v = (await AsAdminAsync(k.KeyA))!;
        Assert.Equal(8, v.WeekStarts.Count);
        Assert.Equal((FirstWeek, LastWeek), (v.WeekStarts[0], v.WeekStarts[^1]));
        Assert.Equal((20, 36, 16), (v.First, v.Last, v.Delta));
        Assert.Equal(80m, v.PctVsFirst);
        Assert.True(v.HasLastYear);
        Assert.Equal(20m, v.PctVsLastYear);
        var b = (await AsAdminAsync(k.KeyB, k.P1.Id))!;
        Assert.Null(b.PctVsFirst); // tuần đầu bằng 0: "mới bán", không tính phần trăm
        Assert.False(b.HasLastYear);
        Assert.Equal(26, (await AsAdminAsync(k.KeyA, weeks: 26))!.WeekStarts.Count);
        Assert.Equal(8, (await AsAdminAsync(k.KeyA, weeks: 9))!.WeekStarts.Count);
    }

    [Fact]
    public async Task BR218_drivers_by_product_and_by_rep_add_up_to_total_change()
    {
        var k = await KitAsync();
        var v = (await AsAdminAsync(k.KeyBranch))!;
        Assert.Equal((70, 52, -18), (v.First, v.Last, v.Delta));
        Assert.Equal(v.Delta, v.ByProduct.Sum(x => x.Delta));
        Assert.Equal(v.Delta, v.ByChild.Sum(x => x.Delta));
        var p2 = v.ByProduct.Single(x => x.Key == $"{k.KeyBranch}|{k.P2.Id}");
        Assert.Equal((50, 10, -40), (p2.First, p2.Last, p2.Delta));
        Assert.Equal(50m / 70, p2.ShareFirst);
        Assert.Equal(10m / 52, p2.ShareLast);
        Assert.Equal([(k.KeyB, -34), (k.KeyA, 16)], v.ByChild.Select(x => (x.Key, x.Delta)));
        Assert.Equal(v.ByChild.Select(x => x.Key).ToHashSet(), v.Mosaic.Select(c => c.Key).ToHashSet());
        Assert.Contains("rõ nhất ở", v.Summary);
    }

    [Fact]
    public async Task BR218_change_split_into_more_outlets_and_more_per_outlet()
    {
        var k = await KitAsync();
        var a = (await AsAdminAsync(k.KeyA, k.P1.Id))!;
        Assert.Equal((2, 3, 20, 36), (a.Why.BuyersFirst, a.Why.BuyersLast, a.Why.QtyFirst, a.Why.QtyLast));
        Assert.Equal((10, 6), (a.Why.ByPoints, a.Why.ByDepth)); // (3 − 2) × 20/2 = 10; phần còn lại 16 − 10
        var b = (await AsAdminAsync(k.KeyBranch))!;
        Assert.Equal((3, 5), (b.Why.BuyersFirst, b.Why.BuyersLast));
        Assert.Equal((47, -65), (b.Why.ByPoints, b.Why.ByDepth)); // 2 × 70/3 = 46,67 → 47
    }

    [Fact]
    public async Task BR195_daily_report_week_adds_up_to_trend_week()
    {
        var k = await KitAsync();
        using var _ = app.Clock.Freeze(Vn(Today, 10));
        var daily = await app.AsAdminAsync<DailyReportService, DailyReport>((d, s) => d.GetAsync(s, DailyRange.LastWeek, k.BranchId, Today));
        Assert.Equal((LastWeek, LastWeek.AddDays(6)), (daily.From, daily.To));
        var trend = (await AsAdminAsync(k.KeyBranch))!;
        Assert.Equal(trend.Last, daily.DayRows.Sum(d => d.Cell.Quantity));
        Assert.Equal(trend.Last, daily.Total.Quantity);
        var repA = daily.Groups.SelectMany(g => g.Reps).Single(r => r.RepId == k.A.Id);
        Assert.Equal((await AsAdminAsync(k.KeyA))!.Last, repA.Total.Quantity);
        var report = await app.AsAdminAsync<ReportService, SalesTotals>((r, s) => r.TotalsAsync(s, LastWeek, LastWeek.AddDays(6), k.BranchId));
        Assert.Equal(trend.Last, report.Quantity);
    }

    [Fact]
    public async Task BR219_BR197_BR169_options_name_area_and_product_with_two_evidence_numbers()
    {
        var k = await KitAsync();
        var v = (await AsAdminAsync(k.KeyBranch))!;
        Assert.InRange(v.Options.Count, 1, TrendAdvisor.MaxOptions);
        var drop = v.Options[0];
        Assert.Equal($"Nhập thêm {k.P2.Name} cho {k.AreaB}", drop.Title); // B còn 0 bao trên tay
        Assert.Equal(20, drop.Gain); // lấy lại một nửa của 40 bao đã mất
        foreach (var o in v.Options)
        {
            Assert.Equal(2, o.Evidence.Count);
            Assert.All(o.Evidence, e => Assert.Matches(@"\d", e.Value));
            Assert.DoesNotContain(k.A.FullName, o.Title);
            Assert.DoesNotContain(k.B.FullName, o.Title);
            foreach (var word in new[] { "khuyến mại", "khuyến mãi", "quảng cáo", "tặng", "giảm giá", "giao cho", "nhắc" })
                Assert.DoesNotContain(word, o.Title + o.How, StringComparison.OrdinalIgnoreCase);
        }
    }

    [Fact]
    public void BR218_advisor_drop_with_enough_stock_suggests_revisiting_outlets()
    {
        AdvisorCell Cell(int onHand) => new("r1", "Khu vực Đông", 7, "Sản phẩm A", 100, 60, 10, 6, onHand, 10);
        var low = Assert.Single(TrendAdvisor.Options([Cell(20)], [], null, null), o => o.Id.StartsWith("a-"));
        Assert.Equal("Nhập thêm Sản phẩm A cho Khu vực Đông", low.Title);
        Assert.Equal([("Sản phẩm A mỗi tuần", "100 → 60 bao"), ("Còn trên tay", "20 bao, đủ 2 ngày")], low.Evidence);
        var ok = TrendAdvisor.Options([Cell(100)], [], null, null)[0];
        Assert.Equal("Ghé lại các điểm đã bớt lấy Sản phẩm A ở Khu vực Đông", ok.Title);
        Assert.Equal(("Điểm có mua mỗi tuần", "10 → 6"), ok.Evidence[1]);
        Assert.Equal(20, ok.Gain);
        Assert.Empty(TrendAdvisor.Options([new AdvisorCell("r1", "Khu vực Đông", 7, "Sản phẩm A", 100, 85, 10, 9, 100, 10)], [], null, null)); // giảm 15 bao: chưa đáng chú ý
    }

    [Fact]
    public void BR168_forecast_has_band_and_flags_unreliable_fit()
    {
        var flat = TrendAdvisor.Forecast([100, 100, 100, 100, 100, 100, 100, 100])!;
        Assert.Equal([100m, 100m, 100m, 100m], flat.Values);
        Assert.All(flat.Low.Zip(flat.High), x => Assert.True(x.First < 100 && x.Second > 100));
        Assert.False(flat.Unreliable);
        var rising = TrendAdvisor.Forecast([10, 20, 30, 40, 50, 60])!;
        Assert.True(rising.Values[0] > 60 && rising.Values[3] > rising.Values[0]);
        Assert.True(TrendAdvisor.Forecast([10, 200, 5, 300, 0, 250])!.Unreliable);
        Assert.Null(TrendAdvisor.Forecast([0, 0, 0, 0, 0, 0]));
    }

    [Fact]
    public async Task BR218_watch_list_auto_pins_then_saves_per_account()
    {
        var k = await KitAsync();
        var (sup, other) = (await app.NewSupervisorAsync(k.BranchId), await app.NewSupervisorAsync(k.BranchId));
        var v = (await app.AsAsync<TrendService, TrendView?>(sup.Id, (t, s) => t.GetAsync(s, null, null, null, Today)))!;
        Assert.Equal(k.KeyBranch, v.Key); // Giám sát một phân hiệu mở thẳng phân hiệu của mình
        Assert.Equal([k.KeyBranch, k.KeyA, k.KeyB], v.Pinned.Select(x => x.Key)); // tự ghim: nơi mặc định và nơi con bán nhiều nhất
        Assert.Contains(v.Falling, x => x.Key == $"{k.KeyB}|{k.P2.Id}");
        Assert.Contains(v.Rising, x => x.Key == $"{k.KeyA}|{k.P1.Id}");
        Assert.True(await app.AsAsync<TrendService, bool>(sup.Id, (t, s) => t.TogglePinAsync(s, k.KeyB, k.P2.Id, Today)));
        var after = (await app.AsAsync<TrendService, TrendView?>(sup.Id, (t, s) => t.GetAsync(s, k.KeyB, k.P2.Id, null, Today)))!;
        Assert.True(after.IsPinned);
        Assert.Contains(after.Pinned, x => x.Key == $"{k.KeyB}|{k.P2.Id}");
        var mine = (await app.AsAsync<TrendService, TrendView?>(other.Id, (t, s) => t.GetAsync(s, k.KeyB, k.P2.Id, null, Today)))!;
        Assert.False(mine.IsPinned);
        Assert.False(await app.AsAsync<TrendService, bool>(sup.Id, (t, s) => t.TogglePinAsync(s, "b999999", null, Today)));
    }

    [Fact]
    public async Task BR51_supervisor_opens_other_branch_and_its_reps_and_can_go_up_to_whole_department()
    {
        var (k1, k2) = (await KitAsync(), await KitAsync());
        var sup = await app.NewSupervisorAsync(k1.BranchId);
        Assert.NotNull(await app.AsAsync<TrendService, TrendView?>(sup.Id, (t, s) => t.GetAsync(s, k2.KeyBranch, null, null, Today)));
        Assert.NotNull(await app.AsAsync<TrendService, TrendView?>(sup.Id, (t, s) => t.GetAsync(s, k2.KeyA, null, null, Today)));
        Assert.Equal("all", (await app.AsAsync<TrendService, TrendView?>(sup.Id, (t, s) => t.GetAsync(s, "all", null, null, Today)))!.Key);
        var c = await app.ClientAsync(sup.PhoneNumber!);
        Assert.Equal(HttpStatusCode.OK, (await c.GetAsync($"/admin/dien-bien?k={k2.KeyA}")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await c.GetAsync($"/admin/dien-bien?k={k1.KeyA}")).StatusCode);
        Assert.Contains("/admin/dien-bien?k=all", System.Net.WebUtility.HtmlDecode(await c.GetStringAsync($"/admin/dien-bien?k={k1.KeyBranch}")));
    }

    [Fact]
    public async Task BR218_page_breadcrumb_drills_down_links_from_other_screens_and_excel_has_week_rows()
    {
        var k = await KitAsync();
        using var _ = app.Clock.Freeze(Vn(Today, 10));
        var c = await app.ClientAsync(M6Kit.Admin);
        var html = WebUtility.HtmlDecode(await c.GetStringAsync($"/admin/dien-bien?k={k.KeyA}"));
        Assert.Contains("Toàn phòng", html);
        Assert.Contains($"/admin/dien-bien?k={k.KeyBranch}", html);
        Assert.DoesNotContain("giao việc", html, StringComparison.OrdinalIgnoreCase);
        // Bấm từ bản đồ điều hành và từ xu hướng sản phẩm của Tổng quan sang đúng nơi
        Assert.Contains($"/admin/dien-bien?k={k.KeyBranch}", await c.GetStringAsync($"/admin/dieu-hanh/phan-hieu/{k.BranchId}"));
        Assert.Contains("/admin/dien-bien?sp=", WebUtility.HtmlDecode(await c.GetStringAsync("/admin/tong-quan")));
        var res = await c.GetAsync($"/admin/dien-bien?k={k.KeyBranch}&handler=Excel");
        Assert.Equal(HttpStatusCode.OK, res.StatusCode);
        using var book = new XLWorkbook(await res.Content.ReadAsStreamAsync());
        var sheet = book.Worksheet(1);
        Assert.Equal("Tuần", sheet.Cell(5, 1).GetString());
        var cols = sheet.Row(5).CellsUsed().ToDictionary(x => x.GetString(), x => x.Address.ColumnNumber);
        Assert.Equal(70, sheet.Cell(6, cols["Tổng"]).GetValue<int>());
        Assert.Equal(52, sheet.Cell(13, cols["Tổng"]).GetValue<int>());
        Assert.Equal(5, sheet.Cell(13, cols["Điểm có mua"]).GetValue<int>());
        Assert.Equal("Cộng", sheet.Cell(14, 1).GetString());
    }
}
