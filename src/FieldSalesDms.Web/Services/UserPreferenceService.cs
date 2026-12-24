using FieldSalesDms.Web.Data;
using FieldSalesDms.Web.Domain;
using Microsoft.EntityFrameworkCore;

namespace FieldSalesDms.Web.Services;

/// <summary>Khóa của UserPreference (BR-98, BR-199).</summary>
public static class PrefKeys
{
    public const string LastCommuneId = "LastCommuneId";
    public const string LastOutletType = "LastOutletType";
    public const string LastNoSaleReasonId = "LastNoSaleReasonId";
    public const string LastDistributorId = "LastDistributorId";
    /// <summary>Giờ lập (UTC, dạng "O") của phiếu cũ nhất còn chờ gửi trên máy; không có khóa này là không còn phiếu chờ. M6/M7 báo Giám sát khi quá PendingAlertHours.</summary>
    public const string OutboxOldestPendingAt = "OutboxOldestPendingAt";
}

/// <summary>Ghi nhớ lựa chọn gần nhất phía máy chủ (BR-98). save = false thì chỉ đưa vào DbContext để lưu cùng giao dịch của nơi gọi.</summary>
public class UserPreferenceService(AppDbContext db)
{
    public async Task<string?> GetAsync(Guid userId, string key) =>
        await db.UserPreferences.AsNoTracking().Where(p => p.UserId == userId && p.Key == key).Select(p => p.Value).FirstOrDefaultAsync();

    public async Task<int?> GetIntAsync(Guid userId, string key) => int.TryParse(await GetAsync(userId, key), out var v) ? v : null;

    public async Task SetAsync(Guid userId, string key, string value, bool save = true)
    {
        var p = db.UserPreferences.Local.FirstOrDefault(x => x.UserId == userId && x.Key == key)
            ?? await db.UserPreferences.FirstOrDefaultAsync(x => x.UserId == userId && x.Key == key);
        if (p is null) db.UserPreferences.Add(new UserPreference { UserId = userId, Key = key, Value = value });
        else p.Value = value;
        if (save) await db.SaveChangesAsync();
    }

    public async Task RemoveAsync(Guid userId, string key) =>
        await db.UserPreferences.Where(x => x.UserId == userId && x.Key == key).ExecuteDeleteAsync();
}
