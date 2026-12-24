using System.Data.Common;
using System.Runtime.CompilerServices;
using FieldSalesDms.Web.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Caching.Memory;

namespace FieldSalesDms.Web.Services;

/// <summary>
/// Nhớ tạm kết quả của các màn tổng hợp (Tổng quan, Điều hành, Thị trường, Diễn biến, Phân tích, Chuỗi hàng, Sản phẩm). Khóa có số phiên bản dữ liệu:
/// có phiếu hay danh mục nào vừa lưu thì số phiên bản tăng, lần mở sau tính lại ngay nên không hiện số cũ. Nhiều người mở cùng lúc thì chỉ tính một lần.
/// Chỉ dùng cho phần xem; kiểm tồn khi lưu phiếu (BR-200) không đi qua đây. Kết quả dùng chung nên nơi gọi không được sửa.
/// </summary>
// shortcut: phiên bản nằm trong bộ nhớ của một tiến trình, chạy nhiều máy chủ thì số trễ tối đa Ttl; khi đó đổi sang phiên bản lưu trong CSDL
public sealed class ReadCache(IMemoryCache cache, DataVersion version)
{
    /// <summary>Chặn trên cho phần phụ thuộc giờ trong ngày và thay đổi ngoài ứng dụng (psql).</summary>
    public static readonly TimeSpan Ttl = TimeSpan.FromSeconds(60);
    private readonly Lock _gate = new();

    public async Task<T> GetAsync<T>(UserScope s, string key, Func<Task<T>> load)
    {
        var k = (version.Current, Key(s), key);
        var mine = new Lazy<Task<T>>(load);
        Lazy<Task<T>> shared;
        lock (_gate)
        {
            if (!cache.TryGetValue(k, out shared!)) cache.Set(k, shared = mine, Ttl);
        }
        try { return await shared.Value; }
        catch
        {
            lock (_gate) if (cache.TryGetValue(k, out Lazy<Task<T>>? now) && ReferenceEquals(now, shared)) cache.Remove(k);
            if (ReferenceEquals(shared, mine)) throw;
            return await load(); // người tính trước bị ngắt giữa chừng: tự tính lại
        }
    }

    private static string Key(UserScope s) => string.Join('|', s.UserId, s.Role, s.BranchId, Ids(s.BranchIds), Ids(s.AssignedBranchIds), string.Join(',', s.Perms.Order(StringComparer.Ordinal)));
    private static string Ids(IReadOnlyList<int>? ids) => ids is null ? "*" : string.Join(',', ids);
}

public sealed class DataVersion
{
    private long _value;
    public long Current => Interlocked.Read(ref _value);
    public void Bump() => Interlocked.Increment(ref _value);
}

/// <summary>Tăng <see cref="DataVersion"/> sau mỗi lần ghi, trừ các bảng ghi liên tục mà không màn tổng hợp nào đọc (phiên đăng nhập, vị trí, nhật ký).</summary>
public sealed class DataVersionInterceptor(DataVersion version) : SaveChangesInterceptor, IDbTransactionInterceptor, IDbCommandInterceptor
{
    private static readonly HashSet<Type> Quiet = [typeof(AuditLog), typeof(UserSession), typeof(LocationPing), typeof(JobRun), typeof(AnnouncementRead)];
    private static readonly string[] QuietSql = ["\"UserSessions\"", "\"LocationPings\"", "\"LastSeenAtUtc\"", "pg_advisory"];
    private readonly ConditionalWeakTable<DbContext, object> _dirty = [];

    public override InterceptionResult<int> SavingChanges(DbContextEventData e, InterceptionResult<int> result) { Mark(e.Context); return result; }
    public override ValueTask<InterceptionResult<int>> SavingChangesAsync(DbContextEventData e, InterceptionResult<int> result, CancellationToken ct = default) { Mark(e.Context); return new(result); }
    public override int SavedChanges(SaveChangesCompletedEventData e, int result) { Done(e.Context); return result; }
    public override ValueTask<int> SavedChangesAsync(SaveChangesCompletedEventData e, int result, CancellationToken ct = default) { Done(e.Context); return new(result); }

    // Ghi trong giao dịch: người khác chỉ thấy số mới sau khi chốt giao dịch, nên tăng thêm một lần lúc đó
    public void TransactionCommitted(DbTransaction transaction, TransactionEndEventData e) => Done(e.Context, last: true);
    public Task TransactionCommittedAsync(DbTransaction transaction, TransactionEndEventData e, CancellationToken ct = default) { Done(e.Context, last: true); return Task.CompletedTask; }

    public int NonQueryExecuted(DbCommand command, CommandExecutedEventData e, int result) { Bulk(command, e.Context); return result; }
    public ValueTask<int> NonQueryExecutedAsync(DbCommand command, CommandExecutedEventData e, int result, CancellationToken ct = default) { Bulk(command, e.Context); return new(result); }

    private void Mark(DbContext? db)
    {
        if (db is not null && db.ChangeTracker.Entries().Any(x => x.State is EntityState.Added or EntityState.Modified or EntityState.Deleted && !Quiet.Contains(x.Metadata.ClrType)))
            _dirty.AddOrUpdate(db, db.ContextId);
    }

    private void Bulk(DbCommand command, DbContext? db)
    {
        if (db is null || QuietSql.Any(command.CommandText.Contains)) return;
        _dirty.AddOrUpdate(db, db.ContextId);
        Done(db);
    }

    private void Done(DbContext? db, bool last = false)
    {
        if (db is null || !_dirty.TryGetValue(db, out _)) return;
        version.Bump();
        if (last || db.Database.CurrentTransaction is null) _dirty.Remove(db);
    }
}
