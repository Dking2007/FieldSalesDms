using FieldSalesDms.Web.Domain;
using FieldSalesDms.Tests.M4;
using Microsoft.EntityFrameworkCore;

namespace FieldSalesDms.Tests.M5;

/// <summary>Chứng từ chuỗi hàng ghi thẳng vào CSDL cho test Chuỗi hàng, Truy xuất hàng, Báo cáo tùy chọn. Mỗi test dùng sản phẩm riêng để không lẫn số của test khác.</summary>
public static class ChainKit
{
    private const string AdminPhone = "0912000001";

    public static async Task ShipAsync(this AppFixture app, int distributorId, int productId, DateOnly on, int qty, string? docNo = null)
    {
        var by = await app.UserIdAsync(AdminPhone);
        await app.Db(async db =>
        {
            db.DistributorShipments.Add(new DistributorShipment { DistributorId = distributorId, ShippedOn = on, CompanyDocNo = docNo ?? "PX-" + TestData.Unique(), CreatedById = by, Lines = { new() { ProductId = productId, Quantity = qty } } });
            return await db.SaveChangesAsync();
        });
    }

    public static async Task ReportAsync(this AppFixture app, int distributorId, int productId, DateOnly from, DateOnly to, int qty)
    {
        var by = await app.UserIdAsync(AdminPhone);
        await app.Db(async db =>
        {
            db.DistributorSalesReports.Add(new DistributorSalesReport { DistributorId = distributorId, FromDate = from, ToDate = to, ReceivedOn = to.AddDays(1), CreatedById = by, Lines = { new() { ProductId = productId, Quantity = qty } } });
            return await db.SaveChangesAsync();
        });
    }

    public static Task OpeningAsync(this AppFixture app, int distributorId, int productId, DateOnly asOf, int qty) => app.Db(async db =>
    {
        db.DistributorOpeningStocks.Add(new DistributorOpeningStock { DistributorId = distributorId, ProductId = productId, AsOf = asOf, Quantity = qty });
        return await db.SaveChangesAsync();
    });

    /// <summary>Phiếu nhận ghi thẳng (không qua StockService), lúc atUtc, ở kho chính của nhà phân phối. Trả mã dòng phiếu.</summary>
    public static async Task<int> ReceiptAsync(this AppFixture app, Guid repId, int distributorId, DateTime atUtc, params (int ProductId, int Qty)[] lines)
    {
        var wh = await app.MainWarehouseAsync(distributorId);
        var photo = await app.NewPhotoAsync(repId);
        return await app.Db(async db =>
        {
            var r = new StockReceipt
            {
                ClientId = Guid.NewGuid(), RepId = repId, DistributorId = distributorId, DistributorWarehouseId = wh, DocumentPhotoId = photo,
                ReceivedAtUtc = atUtc, BusinessDate = DateOnly.FromDateTime(atUtc.AddHours(7)),
            };
            foreach (var (p, q) in lines) r.Lines.Add(new StockReceiptLine { ProductId = p, Quantity = q });
            db.StockReceipts.Add(r);
            await db.SaveChangesAsync();
            return r.Lines[0].Id;
        });
    }

    /// <summary>Phiếu điều chỉnh ghi thẳng, số dương là thêm, âm là bớt.</summary>
    public static async Task AdjustAsync(this AppFixture app, Guid repId, int productId, int qty, DateTime atUtc)
    {
        var by = await app.UserIdAsync("0912000003");
        await app.Db(async db =>
        {
            var a = new StockAdjustment
            {
                ClientId = Guid.NewGuid(), RepId = repId, AdjustedAtUtc = atUtc, BusinessDate = DateOnly.FromDateTime(atUtc.AddHours(7)),
                Reason = AdjustmentReason.CountCorrection, Note = "Đếm lại", CreatedById = by,
            };
            a.Lines.Add(new StockAdjustmentLine { ProductId = productId, Quantity = qty });
            db.StockAdjustments.Add(a);
            return await db.SaveChangesAsync();
        });
    }

    /// <summary>Phiếu bán ghi thẳng lúc atUtc (không kiểm tồn).</summary>
    public static Task<int> SellAsync(this AppFixture app, Guid repId, int outletId, DateTime atUtc, params (int ProductId, int Qty)[] lines) =>
        app.InsertVisitAsync(repId, outletId, lines: lines, visitedAtUtc: atUtc);

    public static Task<int> ProvinceIdAsync(this AppFixture app, string name) => app.Db(db => db.Provinces.Where(p => p.Name == name).Select(p => p.Id).SingleAsync());

    /// <summary>Giờ Việt Nam đổi ra UTC.</summary>
    public static DateTime Vn(int year, int month, int day, int hour = 10, int minute = 0) => new DateTime(year, month, day, hour, minute, 0, DateTimeKind.Utc).AddHours(-7);
}
