using FieldSalesDms.Web.Data;
using FieldSalesDms.Web.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace FieldSalesDms.Tests;

[Collection(nameof(AppCollection))]
public class StockSchemaTests(AppFixture app)
{
    /// <summary>Phiếu nhận ghi thẳng vào CSDL, kèm ảnh mới của chính chuyên viên.</summary>
    private static StockReceipt NewReceipt(AppDbContext db, Guid rep, Guid clientId, int distributor, int warehouse, int product, int qty)
    {
        var photo = new Photo { Id = Guid.NewGuid(), RepId = rep, Kind = PhotoKind.ReceiptDocument, RelativePath = $"t/{Guid.NewGuid():N}.jpg", ContentType = "image/jpeg", BusinessDate = new(2026, 12, 15), UploadedAtUtc = DateTime.UtcNow };
        db.Photos.Add(photo);
        var r = new StockReceipt
        {
            ClientId = clientId, RepId = rep, DistributorId = distributor, DistributorWarehouseId = warehouse, DocumentPhotoId = photo.Id,
            ReceivedAtUtc = DateTime.UtcNow, BusinessDate = new(2026, 12, 15),
        };
        r.Lines.Add(new StockReceiptLine { ProductId = product, Quantity = qty });
        db.StockReceipts.Add(r);
        return r;
    }

    [Fact]
    public async Task BR199_receipt_client_id_is_unique_per_rep()
    {
        var (repA, repB) = (await app.NewRepAsync(), await app.NewRepAsync());
        var d = await app.NewDistributorAsync();
        var w = await app.MainWarehouseAsync(d);
        var p = await app.NewProductAsync();
        var client = Guid.NewGuid();

        using (var scope = app.Factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            NewReceipt(db, repA.Id, client, d, w, p.Id, 10);
            await db.SaveChangesAsync();
        }
        using (var scope = app.Factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            NewReceipt(db, repA.Id, client, d, w, p.Id, 10);
            await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
        }
        using (var scope = app.Factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            NewReceipt(db, repB.Id, client, d, w, p.Id, 10);
            await db.SaveChangesAsync();
        }
    }

    [Fact]
    public async Task BR62_receipt_line_quantity_must_be_positive()
    {
        var rep = await app.NewRepAsync();
        var d = await app.NewDistributorAsync();
        var p = await app.NewProductAsync();
        using var scope = app.Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        NewReceipt(db, rep.Id, Guid.NewGuid(), d, await app.MainWarehouseAsync(d), p.Id, 0);
        await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
    }

    [Fact]
    public async Task BR62_adjustment_line_quantity_cannot_be_zero()
    {
        var rep = await app.NewRepAsync();
        var p = await app.NewProductAsync();
        using var scope = app.Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var a = new StockAdjustment { ClientId = Guid.NewGuid(), RepId = rep.Id, CreatedById = rep.Id, AdjustedAtUtc = DateTime.UtcNow, BusinessDate = new(2026, 12, 15), Reason = AdjustmentReason.Other, Note = "Thử" };
        a.Lines.Add(new StockAdjustmentLine { ProductId = p.Id, Quantity = 0 });
        db.StockAdjustments.Add(a);
        await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
    }

    [Fact]
    public async Task BR61_new_receipt_audit_key_uses_client_id_not_zero_id()
    {
        var rep = await app.NewRepAsync();
        var d = await app.NewDistributorAsync();
        var p = await app.NewProductAsync();
        var client = Guid.NewGuid();
        var prefix = client.ToString("N")[..8];
        using var scope = app.Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        NewReceipt(db, rep.Id, client, d, await app.MainWarehouseAsync(d), p.Id, 10);
        await db.SaveChangesAsync();

        var keys = await db.AuditLogs.Where(l => l.Entity == nameof(StockReceipt) && l.Key.Contains(prefix)).Select(l => l.Key).ToListAsync();
        Assert.Single(keys);
        Assert.NotEqual("0", keys[0]);
        Assert.True(await db.AuditLogs.AnyAsync(l => l.Entity == nameof(StockReceiptLine) && l.Key.Contains(prefix)));
    }
}
