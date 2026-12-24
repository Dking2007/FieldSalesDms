using FieldSalesDms.Web.Data;
using Microsoft.EntityFrameworkCore;

namespace FieldSalesDms.Web.Services;

/// <summary>
/// Chứng từ làm đổi tồn của một chuyên viên lưu lần lượt (BR-200): khóa theo chuyên viên, tự nhả khi giao dịch kết thúc.
/// Gọi sau BeginTransaction và trước khi đọc tồn.
/// </summary>
public static class RepLock
{
    public static async Task AcquireAsync(AppDbContext db, Guid repId, CancellationToken ct = default)
    {
        if (db.Database.CurrentTransaction is null)
            throw new InvalidOperationException("Khóa theo chuyên viên phải nằm trong một giao dịch.");
        var key = repId.ToString();
        await db.Database.ExecuteSqlAsync($"SELECT pg_advisory_xact_lock(hashtextextended({key}, 0))", ct);
    }
}
