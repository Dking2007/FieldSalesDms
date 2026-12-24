using Microsoft.Extensions.Options;

namespace FieldSalesDms.Web.Jobs;

/// <summary>Chạy bù ngay khi khởi động, sau đó mỗi TickSeconds gọi JobRunner.RunDueAsync trong scope mới. Không để lỗi làm chết dịch vụ nền.</summary>
public sealed class JobScheduler(IServiceScopeFactory scopes, IOptions<JobOptions> opt, ILogger<JobScheduler> log) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var o = opt.Value;
        if (!o.Enabled) return;
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await using var scope = scopes.CreateAsyncScope();
                await scope.ServiceProvider.GetRequiredService<JobRunner>().RunDueAsync(stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { return; }
            catch (Exception e) { log.LogError(e, "Bộ chạy job đêm gặp lỗi, thử lại ở lượt sau"); }

            try { await Task.Delay(TimeSpan.FromSeconds(Math.Max(5, o.TickSeconds)), stoppingToken); }
            catch (OperationCanceledException) { return; }
        }
    }
}
