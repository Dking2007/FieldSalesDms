using FieldSalesDms.Web.Data;
using FieldSalesDms.Web.Domain;
using FieldSalesDms.Web.Services.Insights;
using Microsoft.EntityFrameworkCore;

namespace FieldSalesDms.Web.Jobs;

/// <summary>
/// Job 02:15 (market-intelligence §5): tính lại bảng tổng hợp cho các ngày có phiếu thêm, sửa từ lần chạy xong gần nhất, cộng 35 ngày gần nhất,
/// rồi ghi lại dòng sổ cũ. Lần đầu (chưa có lần chạy nào xong) tính lại mọi ngày có phiếu. Idempotent.
/// </summary>
public sealed class SalesCubeJob(SalesCubeService cube, AppDbContext db, ILogger<SalesCubeJob> log) : IScheduledJob
{
    public const string JobName = "SalesCubeJob";
    public string Name => JobName;
    public TimeOnly RunAt => new(2, 15);

    public async Task RunAsync(DateOnly businessDate, CancellationToken ct)
    {
        var since = await db.JobRuns.AsNoTracking().Where(r => r.Name == JobName && r.Status == JobRunStatus.Finished && r.BusinessDate < businessDate)
            .OrderByDescending(r => r.StartedAtUtc).Select(r => (DateTime?)r.StartedAtUtc).FirstOrDefaultAsync(ct);
        var days = await cube.FindDirtyDaysAsync(since, businessDate, ct);
        var rows = await cube.RebuildDaysAsync(days, ct);
        var legacy = await cube.RebuildLegacyAsync(ct);
        log.LogInformation("SalesCubeJob {Date}: {Days} ngày, {Rows} dòng, {Legacy} dòng sổ cũ", businessDate, days.Count, rows, legacy);
    }
}
