using FieldSalesDms.Tests.M4;
using FieldSalesDms.Web.Data;
using FieldSalesDms.Web.Domain;
using FieldSalesDms.Web.Jobs;
using FieldSalesDms.Web.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace FieldSalesDms.Tests.Insights;

/// <summary>
/// Tiện ích cho test Thị trường (M7b). Mỗi test tạo chuyên viên, sản phẩm, điểm bán riêng và chỉ kiểm số của sản phẩm mình,
/// vì bảng tổng hợp tính lại theo ngày cho mọi chuyên viên. Phiếu đặt ở năm 2034–2036 (không test nào khác dùng, không tháng nào bị chốt sổ).
/// </summary>
public static class InsightsKit
{
    public static async Task<int> OutletAsync(this AppFixture app, Guid repId, OutletType type = OutletType.Grocery, int? communeId = null)
    {
        var id = await app.NewOutletAtAsync(repId, communeId);
        // Giờ tạo theo giờ thật (kể cả khi đồng hồ test đóng băng ở năm sau), để bảng tin điểm mới của test khác không thấy điểm "tương lai"
        var now = DateTime.UtcNow;
        await app.Db(db => db.Outlets.Where(o => o.Id == id).ExecuteUpdateAsync(u => u.SetProperty(o => o.Type, type).SetProperty(o => o.CreatedAtUtc, now)));
        return id;
    }

    /// <summary>Phiếu có bán lúc 10:00 giờ Việt Nam của ngày nghiệp vụ.</summary>
    /// Giờ nhận về máy chủ đặt theo giờ thật, không để ở năm sau: bảng tin trực tiếp (M5) lọc theo giờ nhận và không được thấy phiếu "tương lai".
    public static async Task<int> SellAsync(this AppFixture app, Guid repId, int outletId, DateOnly day, params (int ProductId, int Qty)[] lines)
    {
        var id = await app.InsertVisitAsync(repId, outletId, lines: lines, visitedAtUtc: day.ToDateTime(new TimeOnly(3, 0), DateTimeKind.Utc));
        var now = DateTime.UtcNow;
        await app.Db(db => db.Visits.Where(v => v.Id == id).ExecuteUpdateAsync(u => u.SetProperty(v => v.ReceivedAtUtc, now)));
        return id;
    }

    public static async Task<T> Svc<TService, T>(this AppFixture app, Func<TService, Task<T>> act) where TService : notnull
    {
        await using var scope = app.Factory.Services.CreateAsyncScope();
        return await act(scope.ServiceProvider.GetRequiredService<TService>());
    }

    /// <summary>Chạy một job qua JobRunner như bộ lập lịch (ghi JobRun).</summary>
    public static async Task<JobRunStatus> RunJobAsync<TJob>(this AppFixture app, DateOnly businessDate) where TJob : class, IScheduledJob
    {
        await using var scope = app.Factory.Services.CreateAsyncScope();
        var sp = scope.ServiceProvider;
        var job = sp.GetServices<IScheduledJob>().OfType<TJob>().Single();
        var runner = new JobRunner(sp.GetRequiredService<AppDbContext>(), [job], sp.GetRequiredService<IClock>(), Options.Create(new JobOptions()), NullLogger<JobRunner>.Instance);
        return await runner.RunAsync(job.Name, businessDate, CancellationToken.None);
    }
}
