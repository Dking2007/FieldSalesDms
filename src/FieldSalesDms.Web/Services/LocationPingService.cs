using FieldSalesDms.Web.Data;
using FieldSalesDms.Web.Domain;
using Microsoft.EntityFrameworkCore;

namespace FieldSalesDms.Web.Services;

/// <summary>
/// Điểm vị trí (BR-120): chỉ ghi khi chuyên viên đang dùng app (lưu phiếu đơn tại chỗ, phiếu nhận, chốt ngày, mở Hôm nay),
/// trong WorkHours và WorkingWeekdays; lần mở Hôm nay tối đa một điểm mỗi LocationPingMinutes phút. Không theo dõi nền.
/// </summary>
public class LocationPingService(AppDbContext db, SettingService settings, IClock clock)
{
    /// <summary>Ghi một điểm vị trí lúc atUtc. Trả false khi không ghi (ngoài giờ, ngày nghỉ, quá dày, tọa độ sai).</summary>
    public async Task<bool> RecordAsync(Guid repId, LocationSource source, double lat, double lng, double? accuracy, DateTime atUtc, int? refId = null)
    {
        atUtc = DateTime.SpecifyKind(atUtc, DateTimeKind.Utc);
        if (lat is < -90 or > 90 || lng is < -180 or > 180 || double.IsNaN(lat) || double.IsNaN(lng)) return false;
        if (!await InWorkTimeAsync(atUtc)) return false;
        if (source == LocationSource.AppOpen)
        {
            var since = atUtc.AddMinutes(-await settings.GetIntAsync("LocationPingMinutes", 15));
            if (await db.LocationPings.AnyAsync(p => p.RepId == repId && p.Source == LocationSource.AppOpen && p.AtUtc > since && p.AtUtc <= atUtc)) return false;
        }
        db.LocationPings.Add(new LocationPing
        {
            RepId = repId, AtUtc = atUtc, BusinessDate = clock.BusinessDate(atUtc), Latitude = lat, Longitude = lng,
            AccuracyMeters = accuracy is >= 0 ? accuracy : null, Source = source, RefId = refId,
        });
        await db.SaveChangesAsync();
        return true;
    }

    /// <summary>Trong giờ làm việc (tính từ giờ, chưa tới giờ kết thúc) và ngày làm việc, theo giờ Việt Nam.</summary>
    public async Task<bool> InWorkTimeAsync(DateTime atUtc)
    {
        var local = clock.ToLocal(atUtc);
        if (!(await settings.GetWeekdaysAsync()).Contains(local.DayOfWeek)) return false;
        var (from, to) = await settings.GetWorkHoursAsync();
        var t = TimeOnly.FromDateTime(local);
        return t >= from && t < to;
    }
}
