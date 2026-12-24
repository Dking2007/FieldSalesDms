using FieldSalesDms.Web.Data;
using FieldSalesDms.Web.Domain;
using FieldSalesDms.Web.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.DependencyInjection;

namespace FieldSalesDms.Tests;

/// <summary>Nhớ tạm kết quả các màn tổng hợp: không bao giờ hiện số cũ sau khi lưu, không lẫn số giữa hai người khác phạm vi.</summary>
[Collection(nameof(AppCollection))]
public class ReadCacheTests(AppFixture app)
{
    private static UserScope Scope(int branch) => new(Guid.Empty, AppRoles.Supervisor, branch, [branch], new HashSet<string>());

    [Fact]
    public async Task Many_readers_share_one_load_until_data_changes()
    {
        var version = new DataVersion();
        var cache = new ReadCache(new MemoryCache(new MemoryCacheOptions()), version);
        var loads = 0;
        async Task<int> Load() { await Task.Delay(30); return Interlocked.Increment(ref loads); }
        Assert.All(await Task.WhenAll(Enumerable.Range(0, 20).Select(_ => cache.GetAsync(Scope(1), "x", Load))), v => Assert.Equal(1, v));
        Assert.Equal(2, await cache.GetAsync(Scope(2), "x", Load)); // phạm vi khác
        version.Bump();
        Assert.Equal(3, await cache.GetAsync(Scope(1), "x", Load));
    }

    [Fact]
    public async Task A_failed_load_is_not_remembered()
    {
        var cache = new ReadCache(new MemoryCache(new MemoryCacheOptions()), new DataVersion());
        await Assert.ThrowsAsync<InvalidOperationException>(() => cache.GetAsync<int>(Scope(1), "x", () => throw new InvalidOperationException()));
        Assert.Equal(7, await cache.GetAsync(Scope(1), "x", () => Task.FromResult(7)));
    }

    [Fact]
    public async Task Saving_business_data_bumps_the_version_and_commit_bumps_again()
    {
        var version = app.Factory.Services.GetRequiredService<DataVersion>();
        await using var scope = app.Factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var v0 = version.Current;
        await db.Products.ToListAsync();
        Assert.Equal(v0, version.Current);

        await using (var tx = await db.Database.BeginTransactionAsync())
        {
            await db.Products.Where(p => p.Id < 0).ExecuteUpdateAsync(u => u.SetProperty(p => p.Name, "x"));
            var inside = version.Current;
            Assert.True(inside > v0);
            await tx.CommitAsync();
            Assert.True(version.Current > inside);
        }
    }
}
