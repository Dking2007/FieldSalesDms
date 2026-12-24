using System.Text.Json;
using FieldSalesDms.Web.Domain;
using FieldSalesDms.Web.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace FieldSalesDms.Web.Data;

/// <summary>Đặt giờ tạo, giờ sửa cho ITimestamped và ghi AuditLog trong cùng giao dịch SaveChanges cho mọi entity IAudited (BR-61). Nhật ký không sửa, không xóa được.</summary>
public class AuditInterceptor(IAuditContext audit, IClock clock) : SaveChangesInterceptor
{
    public override InterceptionResult<int> SavingChanges(DbContextEventData eventData, InterceptionResult<int> result)
    {
        if (eventData.Context is not null) Capture(eventData.Context);
        return base.SavingChanges(eventData, result);
    }

    public override ValueTask<InterceptionResult<int>> SavingChangesAsync(DbContextEventData eventData, InterceptionResult<int> result, CancellationToken ct = default)
    {
        if (eventData.Context is not null) Capture(eventData.Context);
        return base.SavingChangesAsync(eventData, result, ct);
    }

    private void Capture(DbContext db)
    {
        if (db.ChangeTracker.Entries<AuditLog>().Any(e => e.State is EntityState.Modified or EntityState.Deleted))
            throw new InvalidOperationException("Nhật ký sửa đổi chỉ được thêm, không được sửa hay xóa.");

        var now = clock.UtcNow;
        foreach (var e in db.ChangeTracker.Entries<ITimestamped>())
        {
            if (e.State == EntityState.Added) e.Entity.CreatedAtUtc = e.Entity.UpdatedAtUtc = now;
            else if (e.State == EntityState.Modified) e.Entity.UpdatedAtUtc = now;
        }

        foreach (var e in db.ChangeTracker.Entries<Outlet>().Where(e => e.State is EntityState.Added or EntityState.Modified))
            e.Entity.SearchText = TextSearch.ForOutlet(e.Entity.Name, e.Entity.OwnerName, e.Entity.Phone, e.Entity.SecondaryPhone);

        var logs = new List<AuditLog>();
        foreach (var e in db.ChangeTracker.Entries().Where(e => e.Entity is IAudited))
        {
            var action = e.State switch
            {
                EntityState.Added => AuditAction.Insert,
                EntityState.Modified => AuditAction.Update,
                EntityState.Deleted => AuditAction.Delete,
                _ => (AuditAction?)null,
            };
            if (action is null) continue;

            var props = e.Properties.Where(p => action != AuditAction.Update || (p.IsModified && !Equals(p.OriginalValue, p.CurrentValue))).ToList();
            if (action == AuditAction.Update && props.Count == 0) continue;

            logs.Add(new AuditLog
            {
                AtUtc = now,
                UserId = audit.UserId,
                Entity = e.Metadata.ClrType.Name,
                Key = ((IAudited)e.Entity).AuditKey,
                Action = action.Value,
                OldValues = action == AuditAction.Insert ? null : Json(props, p => p.OriginalValue),
                NewValues = action == AuditAction.Delete ? null : Json(props, p => p.CurrentValue),
                Reason = audit.Reason,
            });
        }
        if (logs.Count > 0) db.Set<AuditLog>().AddRange(logs);
    }

    private static string Json(IEnumerable<PropertyEntry> props, Func<PropertyEntry, object?> pick) =>
        JsonSerializer.Serialize(props.ToDictionary(p => p.Metadata.Name, p => pick(p) is Enum e ? e.ToString() : pick(p)));
}
