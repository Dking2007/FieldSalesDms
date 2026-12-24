using FieldSalesDms.Web.Services.Archive;

namespace FieldSalesDms.Web.Jobs;

/// <summary>Job 04:30 (BR-164): so mã kiểm SHA-256 của từng tệp gói lưu trữ với mã lúc niêm phong, không cần mật khẩu. Tệp bị sửa hoặc mất → "Bị thay đổi". Idempotent.</summary>
public sealed class ArchiveIntegrityJob(ArchiveService archive, ILogger<ArchiveIntegrityJob> log) : IScheduledJob
{
    public const string JobName = "ArchiveIntegrityJob";
    public string Name => JobName;
    public TimeOnly RunAt => new(4, 30);

    public async Task RunAsync(DateOnly businessDate, CancellationToken ct)
    {
        var bad = await archive.VerifyIntegrityAsync(ct);
        if (bad > 0) log.LogWarning("ArchiveIntegrityJob {Date}: {Bad} gói lưu trữ bị thay đổi hoặc mất tệp", businessDate, bad);
    }
}
