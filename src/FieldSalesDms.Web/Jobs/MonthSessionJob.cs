using FieldSalesDms.Web.Data;
using FieldSalesDms.Web.Domain;
using FieldSalesDms.Web.Services;
using Microsoft.EntityFrameworkCore;

namespace FieldSalesDms.Web.Jobs;

/// <summary>
/// Job 00:00 giờ Việt Nam (BR-172): mở phiên tháng mới, đưa phiên cũ sang Đối chiếu tháng (EnsureCurrentAsync, idempotent);
/// tháng trước chưa chốt sổ thì tính lại tồn đầu phiên tạm (chứng từ sửa trong ngày); đo lại hướng xử lý của phiên đang chạy tới hôm qua
/// và của phiên đang đối chiếu tới ngày cuối tháng. Lỗi thì bộ chạy ghi lại và chạy lại theo JobRun.
/// </summary>
public sealed class MonthSessionJob(MonthSessionService sessions, SessionStockService openings, AppDbContext db, ILogger<MonthSessionJob> log) : IScheduledJob
{
    public string Name => "MonthSessionJob";
    public TimeOnly RunAt => new(0, 0);

    public async Task RunAsync(DateOnly businessDate, CancellationToken ct)
    {
        var cur = await sessions.EnsureCurrentAsync(ct);
        if (await openings.OpeningIsProvisionalAsync(cur.Year, cur.Month, ct)) await openings.RefreshOpeningAsync(cur.Id, ct);
        var yesterday = businessDate.AddDays(-1);
        await sessions.RefreshDirectiveActualsAsync(cur.Id, yesterday < cur.FirstDay ? cur.FirstDay : yesterday, ct);
        var (py, pm) = MonthSessionService.Prev(cur.Year, cur.Month);
        if (await db.MonthSessions.AsNoTracking().FirstOrDefaultAsync(s => s.Year == py && s.Month == pm && s.Status == SessionStatus.Closing, ct) is { } closing)
            await sessions.RefreshDirectiveActualsAsync(closing.Id, closing.LastDay, ct);
        log.LogInformation("MonthSessionJob {Date}: phiên {Month}/{Year} {Status}", businessDate, cur.Month, cur.Year, cur.Status);
    }
}
