using FieldSalesDms.Web.Services;

namespace FieldSalesDms.Web.Jobs;

/// <summary>
/// Job 03:15: kiểm chuỗi băm nhật ký sửa đổi, ghi kết quả cho /health, và ghi Id + băm cuối ra tệp mốc
/// <c>{AuditChain:AnchorPath}/{yyyy-MM-dd}.txt</c> (mặc định <c>audit-anchor</c>; bản vận hành <c>/var/lib/fieldsalesdms/audit-anchor</c>) để sao lưu mang theo và đối chiếu ngoài máy.
/// Chuỗi đứt thì báo lỗi để JobRun ghi lại. Idempotent: chạy lại cùng ngày ghi đè tệp mốc.
/// </summary>
public sealed class AuditChainJob(AuditChainVerifier verifier, AuditChainState state, IClock clock, IConfiguration config, IWebHostEnvironment env, ILogger<AuditChainJob> log) : IScheduledJob
{
    public const string JobName = "AuditChainJob";
    public string Name => JobName;
    public TimeOnly RunAt => new(3, 15);

    public async Task RunAsync(DateOnly businessDate, CancellationToken ct)
    {
        var r = await verifier.VerifyAsync(ct);
        state.Last = r;
        state.CheckedAtUtc = clock.UtcNow;
        var dir = Path.GetFullPath(Path.Combine(env.ContentRootPath, config["AuditChain:AnchorPath"] ?? "audit-anchor"));
        Directory.CreateDirectory(dir);
        await File.WriteAllTextAsync(Path.Combine(dir, $"{businessDate:yyyy-MM-dd}.txt"),
            $"checked_at_utc={clock.UtcNow:O}\nlast_id={r.LastId}\nlast_hash={r.LastHash}\nok={(r.Ok ? "true" : "false")}\nfirst_broken_id={r.FirstBrokenId}\n", ct);
        if (!r.Ok)
        {
            log.LogError("AuditChainJob {Date}: chuỗi băm nhật ký đứt từ dòng {Id}", businessDate, r.FirstBrokenId);
            throw new InvalidOperationException($"Chuỗi băm nhật ký sửa đổi bị đứt từ dòng {r.FirstBrokenId}.");
        }
    }
}
