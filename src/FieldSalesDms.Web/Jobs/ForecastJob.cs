using FieldSalesDms.Web.Services.Insights;

namespace FieldSalesDms.Web.Jobs;

/// <summary>
/// Job thứ Hai 03:00 (market-intelligence §5): đo sai số tuần trước rồi dự báo 8 tuần. Bộ chạy job chỉ có lịch hằng ngày nên ngày khác thứ Hai job tự thoát
/// (câu hỏi mở 11 của M7b); JobRun vẫn ghi để chạy bù đúng. Chạy sau SalesCubeJob (02:15). Không còn bước sinh đề xuất (BR-220).
/// </summary>
public sealed class ForecastJob(ForecastService forecasts, ILogger<ForecastJob> log) : IScheduledJob
{
    public string Name => "ForecastJob";
    public TimeOnly RunAt => new(3, 0);

    public async Task RunAsync(DateOnly businessDate, CancellationToken ct)
    {
        if (businessDate.DayOfWeek != DayOfWeek.Monday) return;
        var measured = await forecasts.MeasureAsync(businessDate.AddDays(-7), ct);
        var rows = await forecasts.RunAsync(businessDate, ct);
        log.LogInformation("ForecastJob {Date}: đo {Scopes} phạm vi, ghi {Rows} dòng dự báo", businessDate, measured, rows);
    }
}
