using FieldSalesDms.Tests.M4;
using FieldSalesDms.Web.Data;
using FieldSalesDms.Web.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using static FieldSalesDms.Tests.M6b.M6bKit;

namespace FieldSalesDms.Tests.M6b;

/// <summary>
/// Tạo phiên tháng chịu được hai lượt cùng lúc (BR-171): thanh phiên (EnsureCurrentAsync) và chốt sổ (trong giao dịch của MonthCloseService) cùng tạo một phiên
/// thì không lượt nào lỗi trùng khóa. Tháng 6/2048, không test nào khác dùng.
/// </summary>
[Collection(nameof(AppCollection))]
public class MonthSessionConcurrencyTests(AppFixture app)
{
    [Fact]
    public async Task BR171_session_created_once_when_month_close_races_with_session_bar()
    {
        using var _ = app.Clock.Freeze(Vn(2048, 6, 10));

        // Lượt 1 (như thanh phiên) tạo phiên trong giao dịch chưa xong
        await using var bar = app.Factory.Services.CreateAsyncScope();
        var barDb = bar.ServiceProvider.GetRequiredService<AppDbContext>();
        await using var barTx = await barDb.Database.BeginTransactionAsync();
        await bar.ServiceProvider.GetRequiredService<MonthSessionService>().EnsureCurrentAsync();

        // Lượt 2 (như chốt sổ) cần cùng phiên trong giao dịch của mình
        var close = Task.Run(async () =>
        {
            await using var scope = app.Factory.Services.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            await using var tx = await db.Database.BeginTransactionAsync();
            await scope.ServiceProvider.GetRequiredService<MonthSessionService>().OnMonthReopenedAsync(2048, 6);
            await tx.CommitAsync();
        });
        await Task.Delay(700); // lượt 2 đã đọc "chưa có phiên" và đang chờ
        await barTx.CommitAsync();
        await close; // không ném lỗi trùng khóa

        var count = await app.Db(db => db.MonthSessions.CountAsync(s => s.Year == 2048 && s.Month == 6));
        Assert.Equal(1, count);
    }
}
