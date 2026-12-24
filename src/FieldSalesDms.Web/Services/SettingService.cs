using System.Globalization;
using FieldSalesDms.Web.Data;
using FieldSalesDms.Web.Data.Seed;
using FieldSalesDms.Web.Domain;
using Microsoft.EntityFrameworkCore;

namespace FieldSalesDms.Web.Services;

/// <summary>Đọc và sửa cấu hình. Mọi lần sửa đi qua AuditInterceptor nên có nhật ký (BR-61).</summary>
public class SettingService(AppDbContext db, IAuditContext audit, IClock clock)
{
    private static readonly CultureInfo Vi = CultureInfo.GetCultureInfo("vi-VN");

    public Task<List<Setting>> ListAsync() => db.Settings.AsNoTracking().OrderBy(s => s.Key).ToListAsync();

    public async Task<string?> GetAsync(string key) => (await db.Settings.AsNoTracking().FirstOrDefaultAsync(s => s.Key == key))?.Value;

    public async Task<int> GetIntAsync(string key, int fallback) =>
        int.TryParse(await GetAsync(key), NumberStyles.Integer, Vi, out var v) ? v : fallback;

    public async Task<bool> GetBoolAsync(string key, bool fallback) =>
        bool.TryParse(await GetAsync(key), out var v) ? v : fallback;

    /// <summary>Danh sách số cách nhau bởi dấu phẩy, ví dụ "5,10,20,50". Có ô không đọc được thì trả fallback.</summary>
    public async Task<int[]> GetIntListAsync(string key, int[] fallback)
    {
        var parts = (await GetAsync(key) ?? "").Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
        var values = parts.Select(p => int.TryParse(p, NumberStyles.Integer, Vi, out var v) ? v : (int?)null).ToList();
        return values.Count == 0 || values.Any(v => v is null) ? fallback : values.Select(v => v!.Value).ToArray();
    }

    /// <summary>Số thập phân kiểu Việt Nam, ví dụ "0,4".</summary>
    public async Task<decimal> GetDecimalAsync(string key, decimal fallback) =>
        decimal.TryParse(await GetAsync(key), NumberStyles.Number, Vi, out var v) ? v : fallback;

    /// <summary>Giờ làm việc "06:00-20:00" (BR-120). Đọc không được thì 06:00–20:00.</summary>
    public async Task<(TimeOnly From, TimeOnly To)> GetWorkHoursAsync()
    {
        var parts = (await GetAsync("WorkHours") ?? "").Split('-', StringSplitOptions.TrimEntries);
        return parts.Length == 2 && TimeOnly.TryParseExact(parts[0], "HH:mm", out var from) && TimeOnly.TryParseExact(parts[1], "HH:mm", out var to) && from < to
            ? (from, to) : (new TimeOnly(6, 0), new TimeOnly(20, 0));
    }

    /// <summary>Ngày làm việc trong tuần "1-6" (1 = Thứ Hai … 7 = Chủ nhật), có thể ghép "1-5,7". Đọc không được thì Thứ Hai đến Thứ Bảy.</summary>
    public async Task<HashSet<DayOfWeek>> GetWeekdaysAsync()
    {
        var days = new HashSet<DayOfWeek>();
        foreach (var part in (await GetAsync("WorkingWeekdays") ?? "").Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
        {
            var range = part.Split('-', StringSplitOptions.TrimEntries);
            if (!int.TryParse(range[0], out var a) || !int.TryParse(range[^1], out var b) || range.Length > 2 || a < 1 || b > 7 || a > b) return Default();
            for (var i = a; i <= b; i++) days.Add((DayOfWeek)(i % 7));
        }
        return days.Count > 0 ? days : Default();

        static HashSet<DayOfWeek> Default() => [DayOfWeek.Monday, DayOfWeek.Tuesday, DayOfWeek.Wednesday, DayOfWeek.Thursday, DayOfWeek.Friday, DayOfWeek.Saturday];
    }

    /// <summary>Sửa một khóa. Trả về thông báo lỗi tiếng Việt, hoặc null nếu thành công.</summary>
    public async Task<string?> UpdateAsync(string key, string value, string? reason, bool isAdmin)
    {
        var s = await db.Settings.FirstOrDefaultAsync(x => x.Key == key);
        if (s is null) return "Không tìm thấy mục cấu hình này.";
        if (s.AdminOnly && !isAdmin) return "Chỉ Trưởng phòng sửa được mục này.";
        value = value.Trim();
        if (DefaultSettings.Find(key) is { } meta && SettingRules.Validate(meta, value) is { } invalid) return invalid;
        if (value == s.Value) return null;
        s.Value = value;
        s.UpdatedAtUtc = clock.UtcNow;
        audit.Reason = string.IsNullOrWhiteSpace(reason) ? null : reason.Trim();
        await db.SaveChangesAsync();
        return null;
    }

    /// <summary>Đưa một khóa về giá trị mặc định trong DefaultSettings, có nhật ký như lần sửa thường.</summary>
    public Task<string?> ResetAsync(string key, string? reason, bool isAdmin) =>
        DefaultSettings.Find(key) is { } meta
            ? UpdateAsync(key, meta.Value, string.IsNullOrWhiteSpace(reason) ? "Về mặc định" : reason, isAdmin)
            : Task.FromResult<string?>("Không tìm thấy mục cấu hình này.");
}
