using FieldSalesDms.Web.Services.Insights;

namespace FieldSalesDms.Web.Jobs;

/// <summary>
/// Job ngày 1 hằng tháng 04:00 (market-intelligence §5): phân nhóm điểm bán và tính khả năng thôi mua cho tháng vừa hết.
/// Ngày khác ngày 1 job tự thoát (câu hỏi mở 11). Không có bản tin tháng (BR-220).
/// </summary>
public sealed class InsightMonthlyJob(SegmentService segments, ChurnService churn, ILogger<InsightMonthlyJob> log) : IScheduledJob
{
    public string Name => "InsightMonthlyJob";
    public TimeOnly RunAt => new(4, 0);

    public async Task RunAsync(DateOnly businessDate, CancellationToken ct)
    {
        if (businessDate.Day != 1) return;
        var last = businessDate.AddDays(-1);
        var seg = await segments.RunMonthlyAsync(last.Year, last.Month, ct);
        var scored = await churn.RunMonthlyAsync(last, ct);
        log.LogInformation("InsightMonthlyJob {Date}: {Seg} điểm được phân nhóm, {Churn} điểm có khả năng thôi mua", businessDate, seg, scored);
    }
}
