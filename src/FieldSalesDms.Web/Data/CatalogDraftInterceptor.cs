using FieldSalesDms.Web.Domain;
using FieldSalesDms.Web.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace FieldSalesDms.Web.Data;

/// <summary>
/// Đổi giá hoặc kích hoạt sản phẩm mới → thêm bản nháp thông báo trong cùng lần lưu (BR-83, BR-84), bắt mọi đường sửa (màn danh mục, sửa giá trên bảng, nhập Excel).
/// Đăng ký trước AuditInterceptor để bản nháp cũng có nhật ký.
/// </summary>
public class CatalogDraftInterceptor(IClock clock) : SaveChangesInterceptor
{
    public override InterceptionResult<int> SavingChanges(DbContextEventData eventData, InterceptionResult<int> result)
    {
        if (eventData.Context is AppDbContext db) Capture(db);
        return base.SavingChanges(eventData, result);
    }

    public override ValueTask<InterceptionResult<int>> SavingChangesAsync(DbContextEventData eventData, InterceptionResult<int> result, CancellationToken ct = default)
    {
        if (eventData.Context is AppDbContext db) Capture(db);
        return base.SavingChangesAsync(eventData, result, ct);
    }

    private void Capture(AppDbContext db)
    {
        var today = clock.BusinessDate(clock.UtcNow);
        foreach (var e in db.ChangeTracker.Entries<Product>().ToList())
        {
            var p = e.Entity;
            if (e.State == EntityState.Added)
            {
                if (p.LaunchDate is not null) AddNewProductDraft(db, p, today);
                continue;
            }
            if (e.State != EntityState.Modified) continue;

            var price = e.Property(x => x.Price);
            if (price.IsModified && price.OriginalValue != price.CurrentValue) PriceDraft(db, p, price.OriginalValue, price.CurrentValue, today);

            var launch = e.Property(x => x.LaunchDate);
            var status = e.Property(x => x.Status);
            var activated = (launch.OriginalValue is null && launch.CurrentValue is not null)
                || (status.OriginalValue == ProductStatus.Draft && status.CurrentValue == ProductStatus.New);
            if (activated && !HasNewProductNotice(db, p.Id)) AddNewProductDraft(db, p, today);
        }
    }

    private static void PriceDraft(AppDbContext db, Product p, decimal oldPrice, decimal newPrice, DateOnly today)
    {
        var draft = db.Announcements.Local.FirstOrDefault(a => a.ProductId == p.Id && a.Type == AnnouncementType.PriceChange && a.Status == AnnouncementStatus.Draft)
            ?? db.Announcements.FirstOrDefault(a => a.ProductId == p.Id && a.Type == AnnouncementType.PriceChange && a.Status == AnnouncementStatus.Draft && a.IsAutoDraft);
        if (draft is null)
        {
            db.Announcements.Add(AnnouncementDrafts.PriceChange(p, oldPrice, newPrice, today));
            return;
        }
        // Giá cũ giữ là giá trước lần đổi đầu tiên (điểm bán chưa từng biết giá giữa chừng)
        AnnouncementDrafts.FillPriceChange(draft, p, OldPriceOf(draft) ?? oldPrice, newPrice, today);
    }

    /// <summary>Giá cũ ghi trong bản nháp đang có ("đổi từ 15.000đ thành …").</summary>
    private static decimal? OldPriceOf(Announcement a)
    {
        var i = a.Body.IndexOf("đổi từ ", StringComparison.Ordinal);
        if (i < 0) return null;
        var rest = a.Body[(i + 7)..];
        var end = rest.IndexOf('đ');
        return end > 0 && decimal.TryParse(rest[..end].Replace(".", ""), out var v) ? v : null;
    }

    private static bool HasNewProductNotice(AppDbContext db, int productId) =>
        db.Announcements.Local.Any(a => a.ProductId == productId && a.Type == AnnouncementType.NewProduct)
        || db.Announcements.Any(a => a.ProductId == productId && a.Type == AnnouncementType.NewProduct);

    private static void AddNewProductDraft(AppDbContext db, Product p, DateOnly today)
    {
        var draft = AnnouncementDrafts.NewProduct(p, today);
        draft.Product = p; // sản phẩm mới chưa có Id, EF tự điền khóa
        db.Announcements.Add(draft);
    }
}
