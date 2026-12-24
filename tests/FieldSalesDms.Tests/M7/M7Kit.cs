using FieldSalesDms.Tests.M4;
using FieldSalesDms.Web.Domain;
using Microsoft.EntityFrameworkCore;

namespace FieldSalesDms.Tests.M7;

/// <summary>
/// Tiện ích chung cho test M7. Khóa tháng có hiệu lực với cả CSDL dùng chung, nên test khóa tháng dùng năm 2032 (không test nào khác dùng),
/// mỗi test một tháng riêng, và xóa dòng MonthClose của mình khi xong.
/// </summary>
public static class M7Kit
{
    public const string Admin = "0912000001", Supervisor = "0912000002", Analyst = "0912000003";

    /// <summary>Giờ Việt Nam (y, m, d, h:min) đổi ra UTC.</summary>
    public static DateTime Vn(int y, int m, int d, int h = 10, int min = 0) => new DateTime(y, m, d, h, min, 0, DateTimeKind.Utc).AddHours(-7);

    /// <summary>Ghi thẳng một dòng MonthClose (mặc định Closed). Dispose thì xóa dòng đó để tháng mở lại cho test khác.</summary>
    public static async Task<IAsyncDisposable> CloseMonthAsync(this AppFixture app, int year, int month, MonthCloseStatus status = MonthCloseStatus.Closed)
    {
        await app.Db(async db =>
        {
            db.MonthCloses.Add(new MonthClose { Year = year, Month = month, Status = status, Version = 1, ClosedAtUtc = DateTime.UtcNow });
            await db.SaveChangesAsync();
            return 0;
        });
        return new Reopen(app, year, month);
    }

    /// <summary>Phiếu nhận ghi thẳng vào CSDL với ngày nghiệp vụ day (10:00 giờ Việt Nam), 10 bao productId, nhà phân phối mới cùng phân hiệu.</summary>
    public static async Task<int> InsertReceiptAsync(this AppFixture app, AppUser rep, DateOnly day, int productId, ReceiptCheckStatus status = ReceiptCheckStatus.Pending,
        string? note = null, int qty = 10)
    {
        var d = await app.NewDistributorAsync(rep.BranchId);
        var wh = await app.MainWarehouseAsync(d);
        var photo = await app.NewPhotoAsync(rep.Id);
        return await app.Db(async db =>
        {
            var r = new StockReceipt
            {
                ClientId = Guid.NewGuid(), RepId = rep.Id, DistributorId = d, DistributorWarehouseId = wh, DocumentPhotoId = photo,
                ReceivedAtUtc = Vn(day.Year, day.Month, day.Day), BusinessDate = day, CheckStatus = status, CheckNote = note,
            };
            r.Lines.Add(new StockReceiptLine { ProductId = productId, Quantity = qty });
            db.StockReceipts.Add(r);
            await db.SaveChangesAsync();
            return r.Id;
        });
    }

    /// <summary>Kiểm kê ghi thẳng vào CSDL: mỗi dòng (sản phẩm, sổ lúc kiểm, số đếm). Nộp lúc submittedAtUtc (mặc định 16:00 ngày cuối tháng).</summary>
    public static async Task<int> InsertCountAsync(this AppFixture app, AppUser rep, int year, int month, DateTime? submittedAtUtc = null, params (int Product, int Book, int Counted)[] lines)
    {
        var last = MonthClose.LastDay(year, month);
        var at = submittedAtUtc ?? Vn(year, month, last.Day, 16);
        return await app.Db(async db =>
        {
            var c = new StockCount { RepId = rep.Id, Year = year, Month = month, SubmittedAtUtc = at, BookAsOfUtc = at };
            foreach (var (p, b, n) in lines) c.Lines.Add(new StockCountLine { ProductId = p, BookQuantity = b, CountedQuantity = n });
            db.StockCounts.Add(c);
            await db.SaveChangesAsync();
            return c.Id;
        });
    }

    /// <summary>Phiếu điều chỉnh ghi thẳng vào CSDL, ngày nghiệp vụ day (10:00 giờ Việt Nam).</summary>
    public static async Task<int> InsertAdjustmentAsync(this AppFixture app, AppUser rep, DateOnly day, int productId, int qty, AdjustmentReason reason = AdjustmentReason.Damaged)
    {
        var by = await app.UserIdAsync(Analyst);
        return await app.Db(async db =>
        {
            var a = new StockAdjustment
            {
                ClientId = Guid.NewGuid(), RepId = rep.Id, AdjustedAtUtc = Vn(day.Year, day.Month, day.Day), BusinessDate = day, Reason = reason, Note = "Thử", CreatedById = by,
            };
            a.Lines.Add(new StockAdjustmentLine { ProductId = productId, Quantity = qty });
            db.StockAdjustments.Add(a);
            await db.SaveChangesAsync();
            return a.Id;
        });
    }

    public sealed record SettlementDemo(AppUser Rep, int Outlet, int P1, int P3);

    /// <summary>
    /// Chứng từ tháng 3/2024 theo demo A22 cho một chuyên viên mới: P1 đầu 60, nhận 820, bán 788 → sổ 92; P3 đầu 10, nhận 100, bán 96, hỏng −4 → sổ 10.
    /// counted: thêm kiểm kê cuối tháng P1 đếm 90 (lệch −2), P3 đếm 10.
    /// </summary>
    public static async Task<SettlementDemo> SettlementDemoAsync(this AppFixture app, bool counted = true)
    {
        var rep = await app.NewRepAsync();
        var p1 = (await app.NewProductAsync()).Id;
        var p3 = (await app.NewProductAsync()).Id;
        var outlet = await app.NewOutletAtAsync(rep.Id);
        await app.InsertReceiptAsync(rep, new DateOnly(2024, 2, 20), p1, qty: 60);
        await app.InsertReceiptAsync(rep, new DateOnly(2024, 2, 20), p3, qty: 10);
        await app.InsertReceiptAsync(rep, new DateOnly(2024, 3, 4), p1, qty: 820);
        await app.InsertReceiptAsync(rep, new DateOnly(2024, 3, 4), p3, qty: 100);
        await app.InsertVisitAsync(rep.Id, outlet, lines: [(p1, 788)], visitedAtUtc: Vn(2024, 3, 12));
        await app.InsertVisitAsync(rep.Id, outlet, lines: [(p3, 96)], visitedAtUtc: Vn(2024, 3, 13));
        await app.InsertVisitAsync(rep.Id, outlet, visitedAtUtc: Vn(2024, 3, 14)); // không bán
        await app.InsertVisitAsync(rep.Id, outlet, lines: [(p1, 5)], visitedAtUtc: Vn(2024, 3, 15), cancelled: true);
        await app.InsertAdjustmentAsync(rep, new DateOnly(2024, 3, 20), p3, -4);
        if (counted) await app.InsertCountAsync(rep, 2024, 3, null, (p1, 92, 90), (p3, 10, 10));
        return new SettlementDemo(rep, outlet, p1, p3);
    }

    internal sealed class Reopen(AppFixture app, int year, int month) : IAsyncDisposable
    {
        public async ValueTask DisposeAsync() =>
            await app.Db(db => db.MonthCloses.Where(c => c.Year == year && c.Month == month).ExecuteDeleteAsync());
    }
}
