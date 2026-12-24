using FieldSalesDms.Web.Services;

namespace FieldSalesDms.Web.Jobs;

/// <summary>
/// Hồ sơ hằng đêm (lifecycle.md mục 6): yêu cầu bổ sung quá hạn thêm 3 ngày thì báo Giám sát (BR-148).
/// Quét hồ sơ thiếu chạy thẳng khi mở màn, không lưu bảng. Chạy lại nhiều lần không đổi kết quả.
/// </summary>
public class ComplianceJob(ComplianceService compliance, ILogger<ComplianceJob> log) : IScheduledJob
{
    public string Name => "ComplianceJob";
    public TimeOnly RunAt => new(1, 30);

    public async Task RunAsync(DateOnly businessDate, CancellationToken ct)
    {
        var n = await compliance.EscalateOverdueAsync(businessDate, ct);
        log.LogInformation("ComplianceJob {Date}: {Count} yêu cầu bổ sung quá hạn báo Giám sát", businessDate, n);
    }
}
