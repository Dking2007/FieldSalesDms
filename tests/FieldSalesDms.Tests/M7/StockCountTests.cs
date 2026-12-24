using System.Net;
using FieldSalesDms.Tests.M4;
using FieldSalesDms.Web.Domain;
using FieldSalesDms.Web.Services;
using Microsoft.EntityFrameworkCore;
using static FieldSalesDms.Tests.M7.M7Kit;

namespace FieldSalesDms.Tests.M7;

/// <summary>Kiểm kê cuối tháng (BR-72) và tồn sổ sách theo ngày nghiệp vụ (BR-21). Tháng 11/2026: mở 30/11 (thứ Hai), hạn 02/12.</summary>
[Collection(nameof(AppCollection))]
public class StockCountTests(AppFixture app)
{
    private const int Y = 2026, M = 11;
    private static readonly string Sign = "data:image/png;base64," + Convert.ToBase64String(TestImages.Png(200, 80));

    private async Task<(AppUser Rep, int Product)> RepWithStockAsync()
    {
        var rep = await app.NewRepAsync();
        var p = (await app.NewProductAsync()).Id;
        var outlet = await app.NewOutletAtAsync(rep.Id);
        await app.InsertReceiptAsync(rep, new DateOnly(Y, M, 3), p, qty: 100);
        await app.InsertVisitAsync(rep.Id, outlet, lines: [(p, 40)], visitedAtUtc: Vn(Y, M, 10));
        return (rep, p);
    }

    private async Task<T> AsRepAt<T>(AppUser rep, DateTime at, Func<SettlementService, UserScope, Task<T>> act)
    {
        using var _ = app.Clock.Freeze(at);
        return await app.AsUser(rep.Id, act);
    }

    [Fact]
    public async Task BR72_window_opens_last_working_day_and_closes_day_2()
    {
        var (rep, p) = await RepWithStockAsync();
        var (opens, deadline) = await AsRepAt(rep, Vn(Y, M, 28), (svc, _) => svc.GetCountWindowAsync(Y, M));
        Assert.Equal((new DateOnly(2026, 11, 30), new DateOnly(2026, 12, 2)), (opens, deadline));
        // Tháng 05/2026 kết thúc Chủ nhật 31 → mở thứ Bảy 30
        Assert.Equal(new DateOnly(2026, 5, 30), (await AsRepAt(rep, Vn(Y, M, 28), (svc, _) => svc.GetCountWindowAsync(2026, 5))).Opens);

        var early = await AsRepAt(rep, Vn(Y, M, 28), (svc, s) => svc.SubmitCountAsync(s, Y, M, new Dictionary<int, int> { [p] = 60 }, new Dictionary<int, int> { [p] = 60 }, Sign));
        Assert.Equal("Chưa tới ngày kiểm kê (từ 30/11)", early.Error);
        var form = await AsRepAt(rep, Vn(Y, M, 28), (svc, _) => svc.GetCountFormAsync(rep.Id, Y, M));
        Assert.False(form.CanSubmit);
    }

    [Fact]
    public async Task BR72_form_prefills_book_quantity()
    {
        var (rep, p) = await RepWithStockAsync();
        var form = await AsRepAt(rep, Vn(Y, M, 30, 16), (svc, _) => svc.GetCountFormAsync(rep.Id, Y, M));
        Assert.True(form.CanSubmit);
        Assert.Equal(60, Assert.Single(form.Lines, l => l.ProductId == p).BookQuantity);

        var (count, error) = await AsRepAt(rep, Vn(Y, M, 30, 16), (svc, s) => svc.SubmitCountAsync(s, Y, M, new Dictionary<int, int> { [p] = 58 }, new Dictionary<int, int> { [p] = 60 }, Sign));
        Assert.Null(error);
        Assert.False(count!.IsLate);
        var line = await app.Db(db => db.StockCountLines.SingleAsync(l => l.StockCountId == count.Id));
        Assert.Equal((60, 58), (line.BookQuantity, line.CountedQuantity));
        Assert.NotNull(count.SignaturePhotoId);

        // Nộp lần hai bị từ chối
        var again = await AsRepAt(rep, Vn(Y, M, 30, 17), (svc, s) => svc.SubmitCountAsync(s, Y, M, new Dictionary<int, int> { [p] = 60 }, new Dictionary<int, int> { [p] = 60 }, Sign));
        Assert.Equal("Đã nộp kiểm kê tháng 11/2026.", again.Error);
    }

    [Fact]
    public async Task BR72_book_changed_since_form_opened_rejects_submit()
    {
        var (rep, p) = await RepWithStockAsync();
        var form = await AsRepAt(rep, Vn(Y, M, 30, 16), (svc, _) => svc.GetCountFormAsync(rep.Id, Y, M));
        Assert.Equal(60, form.Lines.Single(l => l.ProductId == p).BookQuantity);
        var outlet = await app.NewOutletAtAsync(rep.Id);
        await app.InsertVisitAsync(rep.Id, outlet, lines: [(p, 5)], visitedAtUtc: Vn(Y, M, 30, 16, 30));

        var (count, error) = await AsRepAt(rep, Vn(Y, M, 30, 17), (svc, s) => svc.SubmitCountAsync(s, Y, M, new Dictionary<int, int> { [p] = 60 }, new Dictionary<int, int> { [p] = 60 }, Sign));
        Assert.Null(count);
        Assert.Equal(SettlementService.BookChanged, error);
        Assert.False(await app.Db(db => db.StockCounts.AnyAsync(c => c.RepId == rep.Id)));
    }

    [Fact]
    public async Task BR72_late_submit_is_accepted_and_flagged()
    {
        var (rep, p) = await RepWithStockAsync();
        var (count, error) = await AsRepAt(rep, Vn(2026, 12, 3), (svc, s) => svc.SubmitCountAsync(s, Y, M, new Dictionary<int, int> { [p] = 60 }, new Dictionary<int, int> { [p] = 60 }, Sign));
        Assert.Null(error);
        Assert.True(count!.IsLate);
    }

    [Fact]
    public async Task BR72_signature_required()
    {
        var (rep, p) = await RepWithStockAsync();
        var (count, error) = await AsRepAt(rep, Vn(Y, M, 30, 16), (svc, s) => svc.SubmitCountAsync(s, Y, M, new Dictionary<int, int> { [p] = 60 }, new Dictionary<int, int> { [p] = 60 }, null));
        Assert.Null(count);
        Assert.Equal(SettlementService.NeedSignature, error);
    }

    [Fact]
    public async Task BR21_book_balance_by_business_date()
    {
        var rep = await app.NewRepAsync();
        var p = (await app.NewProductAsync()).Id;
        var outlet = await app.NewOutletAtAsync(rep.Id);
        await app.InsertReceiptAsync(rep, new DateOnly(Y, M, 3), p, qty: 100);
        await app.InsertVisitAsync(rep.Id, outlet, lines: [(p, 40)], visitedAtUtc: Vn(Y, M, 10));
        await app.InsertVisitAsync(rep.Id, outlet, lines: [(p, 7)], visitedAtUtc: Vn(2026, 12, 1));
        // Phiếu nhập bù: lập ngày 01/12 nhưng ngày nghiệp vụ 30/11 → vẫn vào tháng 11
        var late = await app.InsertReceiptAsync(rep, new DateOnly(Y, M, 30), p, qty: 5);
        await app.Db(db => db.StockReceipts.Where(r => r.Id == late).ExecuteUpdateAsync(x => x.SetProperty(r => r.ReceivedAtUtc, Vn(2026, 12, 1, 8))));

        var bal = await app.AsUser<StockService, IReadOnlyDictionary<int, int>>(rep.Id, (svc, _) => svc.GetBookBalanceAsync(rep.Id, new DateOnly(2026, 12, 1)));
        Assert.Equal(65, bal[p]);
        var start = await app.AsUser<StockService, IReadOnlyDictionary<int, int>>(rep.Id, (svc, _) => svc.GetBookBalanceAsync(rep.Id, new DateOnly(Y, M, 1)));
        Assert.False(start.ContainsKey(p));
    }

    [Fact]
    public async Task F14_page_prefills_and_submits()
    {
        var (rep, p) = await RepWithStockAsync();
        using var _ = app.Clock.Freeze(Vn(Y, M, 30, 16));
        var c = await app.ClientAsync(rep.PhoneNumber!);
        Assert.Contains("href=\"/field/kiem-ke\"", await c.GetStringAsync("/field/hang"));
        var html = WebUtility.HtmlDecode(await c.GetStringAsync("/field/kiem-ke?thang=2026-11"));
        Assert.Contains("Kiểm kê T11", html);
        Assert.Contains("Hạn nộp 02/12 · chỉ sửa chỗ lệch", html);
        Assert.Contains($"name=\"Counted[{p}]\" value=\"60\"", html);
        Assert.Contains("Ký và nộp", html);

        var r = await TestHttp.PostFormAsync(c, "/field/kiem-ke?thang=2026-11",
            new() { [$"Counted[{p}]"] = "58", [$"Book[{p}]"] = "60", ["Signature"] = Sign, ["thang"] = "2026-11" });
        Assert.Equal(HttpStatusCode.Redirect, r.StatusCode);
        var done = WebUtility.HtmlDecode(await c.GetStringAsync(r.Headers.Location!.OriginalString));
        Assert.Contains("Đã nộp kiểm kê tháng 11/2026.", done);
        Assert.Contains("lệch −2", done);
    }
}
