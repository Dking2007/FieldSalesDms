namespace FieldSalesDms.Web.Jobs;

/// <summary>Một việc chạy mỗi đêm (M5 OutletStatsJob, M6 KpiJob, M7 ComplianceJob, RetentionJob…). Đăng ký bằng AddScheduledJob&lt;T&gt;().</summary>
public interface IScheduledJob
{
    /// <summary>Khóa ổn định trong JobRun, ví dụ "OutletStatsJob"; không đổi sau khi phát hành.</summary>
    string Name { get; }

    /// <summary>Giờ Việt Nam bắt đầu chạy cho ngày nghiệp vụ đó, ví dụ new(1, 0).</summary>
    TimeOnly RunAt { get; }

    /// <summary>Phải idempotent: chạy lại cùng ngày ra cùng kết quả. Dùng chung scope và AppDbContext với JobRunner; truy vấn bằng UserScope.System.</summary>
    Task RunAsync(DateOnly businessDate, CancellationToken ct);
}

public static class JobRegistration
{
    public static IServiceCollection AddScheduledJob<T>(this IServiceCollection s) where T : class, IScheduledJob => s.AddScoped<IScheduledJob, T>();
}
