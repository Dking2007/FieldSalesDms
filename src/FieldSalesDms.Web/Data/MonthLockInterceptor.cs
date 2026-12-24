using FieldSalesDms.Web.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace FieldSalesDms.Web.Data;

/// <summary>
/// Khóa tháng ở tầng lưu dữ liệu (BR-75): thêm, sửa, xóa chứng từ (IMonthLocked) hoặc dòng của chứng từ thuộc tháng đã chốt sổ thì ném MonthLockedException,
/// với mọi vai trò và cả job. Sửa thì xét cả ngày cũ, để không dời được phiếu ra khỏi tháng đã chốt. Đăng ký trước AuditInterceptor.
/// Chỉ hỏi bảng MonthClose khi lần lưu có chạm chứng từ.
/// </summary>
public class MonthLockInterceptor : SaveChangesInterceptor
{
    public override InterceptionResult<int> SavingChanges(DbContextEventData eventData, InterceptionResult<int> result)
    {
        if (eventData.Context is { } db) CheckAsync(db, sync: true, default).GetAwaiter().GetResult();
        return base.SavingChanges(eventData, result);
    }

    public override async ValueTask<InterceptionResult<int>> SavingChangesAsync(DbContextEventData eventData, InterceptionResult<int> result, CancellationToken ct = default)
    {
        if (eventData.Context is { } db) await CheckAsync(db, sync: false, ct);
        return await base.SavingChangesAsync(eventData, result, ct);
    }

    private static async Task CheckAsync(DbContext db, bool sync, CancellationToken ct)
    {
        var keys = new HashSet<int>();
        foreach (var e in db.ChangeTracker.Entries().Where(e => e.State is EntityState.Added or EntityState.Modified or EntityState.Deleted).ToList())
        {
            if (e.Entity is MonthClose or AuditLog) continue;
            foreach (var d in await TouchedAsync(e, sync, ct)) keys.Add(d.Year * 100 + d.Month);
        }
        if (keys.Count == 0) return;

        var q = db.Set<MonthClose>().AsNoTracking().Where(c => c.Status == MonthCloseStatus.Closed && keys.Contains(c.Year * 100 + c.Month))
            .OrderBy(c => c.Year).ThenBy(c => c.Month).Select(c => new { c.Year, c.Month });
        var closed = sync ? q.FirstOrDefault() : await q.FirstOrDefaultAsync(ct);
        if (closed is not null) throw new MonthLockedException(closed.Year, closed.Month);
    }

    /// <summary>Ngày nghiệp vụ bị chạm: ngày hiện tại và ngày gốc (khi sửa) của chứng từ; dòng chứng từ thì ngày của phiếu cha.</summary>
    private static async Task<IReadOnlyList<DateOnly>> TouchedAsync(EntityEntry e, bool sync, CancellationToken ct)
    {
        if (e.Entity is IMonthLocked cur)
        {
            if (e.State != EntityState.Modified) return [cur.LockDate];
            var original = (IMonthLocked)e.OriginalValues.ToObject();
            return [cur.LockDate, original.LockDate];
        }
        var parent = e.References.FirstOrDefault(r => typeof(IMonthLocked).IsAssignableFrom(r.Metadata.TargetEntityType.ClrType));
        if (parent is null) return [];
        if (parent.CurrentValue is null)
        {
            if (sync) parent.Load(); else await parent.LoadAsync(ct);
        }
        return parent.CurrentValue is IMonthLocked p ? [p.LockDate] : [];
    }
}
