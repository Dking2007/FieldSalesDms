using FieldSalesDms.Web.Data;
using FieldSalesDms.Web.Domain;
using FieldSalesDms.Web.Jobs;
using FieldSalesDms.Web.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using FieldSalesDms.Tests.M4;
using Npgsql;

namespace FieldSalesDms.Tests.M5;

/// <summary>Bộ chạy job đêm: ngày đến hạn, chạy bù, khóa giữa các tiến trình, ghi JobRun (ops-security 2.9).</summary>
[Collection(nameof(AppCollection))]
public class JobRunnerTests(AppFixture app)
{
    private static readonly TimeOnly OneAm = new(1, 0);
    private static DateOnly D(int day) => new(2026, 12, day);
    private static Dictionary<DateOnly, (JobRunStatus, int)> None() => [];

    [Fact]
    public void Job_due_dates_none_before_run_time()
    {
        var due = JobSchedule.DueDates(new DateTime(2026, 12, 15, 0, 30, 0), OneAm, 3, None(), 3);
        Assert.Equal([D(12), D(13), D(14)], due);
    }

    [Fact]
    public void Job_catch_up_runs_missing_dates_oldest_first_and_skips_finished()
    {
        var runs = new Dictionary<DateOnly, (JobRunStatus, int)> { [D(13)] = (JobRunStatus.Finished, 1), [D(14)] = (JobRunStatus.Failed, 1) };
        var due = JobSchedule.DueDates(new DateTime(2026, 12, 15, 1, 5, 0), OneAm, 3, runs, 3);
        Assert.Equal([D(12), D(14), D(15)], due);
    }

    [Fact]
    public void Job_failed_date_stops_after_max_attempts()
    {
        var runs = new Dictionary<DateOnly, (JobRunStatus, int)> { [D(14)] = (JobRunStatus.Failed, 3) };
        var due = JobSchedule.DueDates(new DateTime(2026, 12, 15, 1, 5, 0), OneAm, 3, runs, 3);
        Assert.DoesNotContain(D(14), due);
        Assert.Contains(D(15), due);
    }

    [Fact]
    public void Job_lock_key_is_stable_across_processes() =>
        Assert.Equal(3643533807377373770L, JobSchedule.LockKey("OutletStatsJob"));

    private sealed class FakeJob(string name, bool fail = false) : IScheduledJob
    {
        public List<DateOnly> Ran { get; } = [];
        public string Name => name;
        public TimeOnly RunAt => OneAm;
        public Task RunAsync(DateOnly businessDate, CancellationToken ct)
        {
            Ran.Add(businessDate);
            return fail ? throw new InvalidOperationException("Hỏng giữa chừng") : Task.CompletedTask;
        }
    }

    private JobRunner Runner(IServiceScope scope, IScheduledJob job) =>
        new(scope.ServiceProvider.GetRequiredService<AppDbContext>(), [job], app.Clock, Options.Create(new JobOptions()), NullLogger<JobRunner>.Instance);

    [Fact]
    public async Task Job_runner_records_finished_and_is_idempotent()
    {
        var job = new FakeJob("Fake" + TestData.Unique());
        using var _ = app.Clock.Freeze(new DateTime(2026, 12, 14, 18, 5, 0, DateTimeKind.Utc)); // 01:05 ngày 15/12 giờ Việt Nam
        using (var scope = app.Factory.Services.CreateScope())
        {
            Assert.Equal(JobRunStatus.Finished, await Runner(scope, job).RunAsync(job.Name, D(15), default));
            Assert.Equal(JobRunStatus.Finished, await Runner(scope, job).RunAsync(job.Name, D(15), default));
        }
        var run = await app.Db(db => db.JobRuns.SingleAsync(r => r.Name == job.Name));
        Assert.Equal((JobRunStatus.Finished, 2, D(15)), (run.Status, run.Attempts, run.BusinessDate));
        Assert.NotNull(run.FinishedAtUtc);

        using (var scope = app.Factory.Services.CreateScope())
            await Runner(scope, job).RunDueAsync(default);
        Assert.Equal(2, job.Ran.Count(d => d == D(15)));
        Assert.Equal([D(12), D(13), D(14)], job.Ran.Where(d => d != D(15)).ToList());
    }

    [Fact]
    public async Task Job_runner_marks_failed_with_error()
    {
        var job = new FakeJob("Fake" + TestData.Unique(), fail: true);
        using (var scope = app.Factory.Services.CreateScope())
            Assert.Equal(JobRunStatus.Failed, await Runner(scope, job).RunAsync(job.Name, D(15), default));
        var run = await app.Db(db => db.JobRuns.SingleAsync(r => r.Name == job.Name));
        Assert.Equal(JobRunStatus.Failed, run.Status);
        Assert.Contains("Hỏng giữa chừng", run.Error);
    }

    [Fact]
    public async Task Job_second_runner_skips_when_lock_held()
    {
        var job = new FakeJob("Fake" + TestData.Unique());
        using var scope = app.Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        await using var other = new NpgsqlConnection(db.Database.GetConnectionString());
        await other.OpenAsync();
        await using (var cmd = new NpgsqlCommand($"SELECT pg_advisory_lock({JobSchedule.LockKey(job.Name)})", other)) await cmd.ExecuteScalarAsync();

        await Runner(scope, job).RunAsync(job.Name, D(15), default);
        Assert.Empty(job.Ran);
        Assert.False(await app.Db(d => d.JobRuns.AnyAsync(r => r.Name == job.Name)));
    }

    [Fact]
    public async Task Job_stale_running_row_counts_as_failed_and_is_retried()
    {
        var job = new FakeJob("Fake" + TestData.Unique());
        using var _ = app.Clock.Freeze(new DateTime(2026, 12, 14, 18, 5, 0, DateTimeKind.Utc));
        await app.Db(db =>
        {
            db.JobRuns.Add(new JobRun { Name = job.Name, BusinessDate = D(15), Status = JobRunStatus.Running, Attempts = 1, StartedAtUtc = app.Clock.UtcNow.AddHours(-5) });
            return db.SaveChangesAsync();
        });
        using (var scope = app.Factory.Services.CreateScope())
            await Runner(scope, job).RunDueAsync(default);
        Assert.Contains(D(15), job.Ran);
        var run = await app.Db(db => db.JobRuns.SingleAsync(r => r.Name == job.Name && r.BusinessDate == D(15)));
        Assert.Equal((JobRunStatus.Finished, 2), (run.Status, run.Attempts));
    }
}
