using FieldSalesDms.Web.Data;
using FieldSalesDms.Web.Domain;
using FieldSalesDms.Web.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace FieldSalesDms.Web.Jobs;

/// <summary>
/// Chạy một job cho một ngày nghiệp vụ, giữ pg_try_advisory_lock để hai tiến trình không chạy trùng, ghi kết quả vào JobRun.
/// Job dùng cùng scope và cùng AppDbContext.
/// </summary>
public class JobRunner(AppDbContext db, IEnumerable<IScheduledJob> jobs, IClock clock, IOptions<JobOptions> opt, ILogger<JobRunner> log)
{
    private readonly JobOptions _o = opt.Value;

    /// <summary>Gọi trực tiếp là chạy lại có chủ đích (kể cả ngày đã Finished). Không lấy được khóa thì không chạy, trả trạng thái đang có.</summary>
    public async Task<JobRunStatus> RunAsync(string name, DateOnly businessDate, CancellationToken ct)
    {
        var job = jobs.SingleOrDefault(j => j.Name == name) ?? throw new ArgumentException($"Không có job {name}.", nameof(name));
        var key = JobSchedule.LockKey(name);
        await db.Database.OpenConnectionAsync(ct);
        try
        {
            if (!await db.Database.SqlQuery<bool>($"SELECT pg_try_advisory_lock({key}) AS \"Value\"").SingleAsync(ct))
            {
                log.LogInformation("Job {Job} {Date}: tiến trình khác đang giữ khóa, bỏ qua", name, businessDate);
                return await db.JobRuns.Where(r => r.Name == name && r.BusinessDate == businessDate).Select(r => (JobRunStatus?)r.Status).SingleOrDefaultAsync(ct) ?? JobRunStatus.Running;
            }
            try
            {
                return await RunLockedAsync(job, businessDate, ct);
            }
            finally
            {
                await db.Database.SqlQuery<bool>($"SELECT pg_advisory_unlock({key}) AS \"Value\"").SingleAsync(CancellationToken.None);
            }
        }
        finally
        {
            await db.Database.CloseConnectionAsync();
        }
    }

    private async Task<JobRunStatus> RunLockedAsync(IScheduledJob job, DateOnly date, CancellationToken ct)
    {
        var run = await db.JobRuns.SingleOrDefaultAsync(r => r.Name == job.Name && r.BusinessDate == date, ct);
        if (run is null) db.JobRuns.Add(run = new JobRun { Name = job.Name, BusinessDate = date });
        (run.Status, run.Attempts, run.StartedAtUtc, run.FinishedAtUtc, run.Error) = (JobRunStatus.Running, run.Attempts + 1, clock.UtcNow, null, null);
        await db.SaveChangesAsync(ct);
        var id = run.Id;
        try
        {
            await job.RunAsync(date, ct);
            run.Status = JobRunStatus.Finished;
            run.FinishedAtUtc = clock.UtcNow;
            await db.SaveChangesAsync(ct);
            return JobRunStatus.Finished;
        }
        catch (Exception e) when (e is not OperationCanceledException || !ct.IsCancellationRequested)
        {
            log.LogError(e, "Job {Job} {Date} hỏng", job.Name, date);
            db.ChangeTracker.Clear(); // bỏ phần job ghi dở
            var failed = await db.JobRuns.SingleAsync(r => r.Id == id, CancellationToken.None);
            failed.Status = JobRunStatus.Failed;
            failed.Error = e.Message.Length > 2000 ? e.Message[..2000] : e.Message;
            await db.SaveChangesAsync(CancellationToken.None);
            return JobRunStatus.Failed;
        }
    }

    /// <summary>Chạy mọi job cho mọi ngày đến hạn (chạy bù cũ trước). Trả số lượt đã chạy.</summary>
    public async Task<int> RunDueAsync(CancellationToken ct)
    {
        var count = 0;
        foreach (var job in jobs)
        {
            foreach (var date in await DueDatesAsync(job, ct))
            {
                await RunAsync(job.Name, date, ct);
                count++;
            }
        }
        return count;
    }

    /// <summary>Ngày đến hạn của job lúc này. Dòng Running quá StaleRunningMinutes coi như hỏng.</summary>
    public async Task<IReadOnlyList<DateOnly>> DueDatesAsync(IScheduledJob job, CancellationToken ct = default, int? maxAttempts = null)
    {
        var now = clock.UtcNow;
        var from = clock.BusinessDate(now).AddDays(-_o.CatchUpDays);
        var rows = await db.JobRuns.AsNoTracking().Where(r => r.Name == job.Name && r.BusinessDate >= from).ToListAsync(ct);
        var stale = now.AddMinutes(-_o.StaleRunningMinutes);
        var runs = rows.ToDictionary(r => r.BusinessDate,
            r => (r.Status == JobRunStatus.Running && r.StartedAtUtc < stale ? JobRunStatus.Failed : r.Status, r.Attempts));
        return JobSchedule.DueDates(clock.ToLocal(now), job.RunAt, _o.CatchUpDays, runs, maxAttempts ?? _o.MaxAttempts);
    }
}
