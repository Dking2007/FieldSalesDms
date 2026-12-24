using FieldSalesDms.Web.Services;

namespace FieldSalesDms.Web.Jobs;

/// <summary>
/// Job 01:00 (BR-103, 130, 139): tính lại hạng, doanh thu 90 ngày, lần ghé, lần mua, chu kỳ, giai đoạn, thói quen, tín hiệu, độ ổn định của mọi điểm bán.
/// Chạy với phạm vi hệ thống (OutletLifecycleService.RecomputeAllAsync dùng UserScope.System). Idempotent theo ngày nghiệp vụ.
/// </summary>
public sealed class OutletStatsJob(OutletLifecycleService svc, ILogger<OutletStatsJob> log) : IScheduledJob
{
    public string Name => "OutletStatsJob";
    public TimeOnly RunAt => new(1, 0);

    public async Task RunAsync(DateOnly businessDate, CancellationToken ct)
    {
        var watch = System.Diagnostics.Stopwatch.StartNew();
        var count = await svc.RecomputeAllAsync(businessDate, ct);
        log.LogInformation("OutletStatsJob {Date}: {Count} điểm bán trong {Ms} ms", businessDate, count, watch.ElapsedMilliseconds);
    }
}
