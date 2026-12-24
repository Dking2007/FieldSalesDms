using FieldSalesDms.Web.Data;
using FieldSalesDms.Web.Domain;
using FieldSalesDms.Web.Services;
using Microsoft.EntityFrameworkCore;

namespace FieldSalesDms.Web.Jobs;

/// <summary>
/// Job 02:00 giờ Việt Nam (lifecycle.md §6, BR-116, 126). Idempotent theo ngày nghiệp vụ:
/// (1) KPI tạm tính tháng của hôm qua cho mọi chuyên viên; tháng trước chưa chốt thì tính lại với asOf = cuối tháng trước (phiếu nhập muộn);
/// (2) điểm vị trí quá LocationRetentionMonths tháng: dồn thành TravelDaySummary rồi xóa (chỉ giữ số liệu tổng hợp). Mỗi chuyên viên một giao dịch;
/// (3) dọn phiên đăng nhập đã đóng hoặc hết hạn lâu (SessionService.PurgeOldAsync, M8).
/// </summary>
public sealed class KpiJob(KpiService kpi, AppDbContext db, SettingService settings, TimeProvider time, ILogger<KpiJob> log) : IScheduledJob
{
    public string Name => "KpiJob";
    public TimeOnly RunAt => new(2, 0);

    public async Task RunAsync(DateOnly businessDate, CancellationToken ct)
    {
        var watch = System.Diagnostics.Stopwatch.StartNew();
        var asOf = businessDate.AddDays(-1);
        var count = await kpi.ComputeMonthForAllAsync(asOf.Year, asOf.Month, asOf, ct);
        var prev = new DateOnly(asOf.Year, asOf.Month, 1).AddDays(-1);
        if (!await kpi.IsMonthFinalAsync(prev.Year, prev.Month, ct))
            await kpi.ComputeMonthForAllAsync(prev.Year, prev.Month, prev, ct);
        var pings = await RollUpPingsAsync(businessDate, ct);
        var sessions = await SessionService.PurgeOldAsync(db, time.GetUtcNow().UtcDateTime, ct);
        log.LogInformation("KpiJob {Date}: KPI {Count} chuyên viên, dồn {Pings} điểm vị trí cũ, xóa {Sessions} phiên đăng nhập cũ, {Ms} ms",
            businessDate, count, pings, sessions, watch.ElapsedMilliseconds);
    }

    /// <summary>Điểm vị trí có ngày nghiệp vụ trước (businessDate − LocationRetentionMonths tháng) → tổng hợp theo ngày, rồi xóa. Trả số điểm đã xóa.</summary>
    public async Task<int> RollUpPingsAsync(DateOnly businessDate, CancellationToken ct)
    {
        var cutoff = businessDate.AddMonths(-await settings.GetIntAsync("LocationRetentionMonths", 24));
        var reps = await db.LocationPings.Where(p => p.BusinessDate < cutoff).Select(p => p.RepId).Distinct().ToListAsync(ct);
        var deleted = 0;
        foreach (var rep in reps)
        {
            try
            {
                await using var tx = await db.Database.BeginTransactionAsync(ct);
                var old = await db.LocationPings.AsNoTracking().Where(p => p.RepId == rep && p.BusinessDate < cutoff).ToListAsync(ct);
                var have = await db.TravelDaySummaries.Where(s => s.RepId == rep && s.BusinessDate < cutoff).Select(s => s.BusinessDate).ToListAsync(ct);
                foreach (var day in old.GroupBy(p => p.BusinessDate).Where(g => !have.Contains(g.Key)))
                {
                    var s = TravelSummary.Summarize(day);
                    db.TravelDaySummaries.Add(new TravelDaySummary
                    {
                        RepId = rep, BusinessDate = day.Key, FirstAtUtc = s.FirstAtUtc, LastAtUtc = s.LastAtUtc,
                        PlacesCount = s.PlacesCount, EstimatedMeters = s.EstimatedMeters, PingCount = s.PingCount,
                    });
                }
                await db.SaveChangesAsync(ct);
                deleted += await db.LocationPings.Where(p => p.RepId == rep && p.BusinessDate < cutoff).ExecuteDeleteAsync(ct);
                await tx.CommitAsync(ct);
            }
            catch (Exception e) when (e is not OperationCanceledException)
            {
                log.LogError(e, "Dồn điểm vị trí của chuyên viên {Rep} hỏng, bỏ qua", rep);
            }
            finally
            {
                foreach (var e in db.ChangeTracker.Entries<TravelDaySummary>().ToList()) e.State = EntityState.Detached;
            }
        }
        return deleted;
    }
}
