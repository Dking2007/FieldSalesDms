using System.Runtime.CompilerServices;
using FieldSalesDms.Tests.M4;
using FieldSalesDms.Tests.M7;
using FieldSalesDms.Web.Domain;
using FieldSalesDms.Web.Services;
using FieldSalesDms.Web.Services.Archive;
using Microsoft.Extensions.DependencyInjection;
using static FieldSalesDms.Tests.M7.M7Kit;

namespace FieldSalesDms.Tests.Archive;

/// <summary>Tiện ích test kho lưu trữ. Kho là một dòng duy nhất trong CSDL dùng chung: tạo một lần, giữ khóa khôi phục trong bộ nhớ của lần chạy test.</summary>
public static class ArchiveKit
{
    /// <summary>Năm riêng của test kho lưu trữ (không test nào khác dùng): chốt sổ tháng của năm này không khóa dữ liệu của test khác.</summary>
    public const int Year = 2055;
    public const string Password = "Bac Son luu tru 2055";

    public static Task<(ArchivePackage? Package, string? Error)> SealAsAsync(this AppFixture app, Guid userId, PeriodKey key, int? branchId, string password = Password) =>
        app.AsUser<ArchiveService, (ArchivePackage?, string?)>(userId, (a, s) => a.SealAsync(s, key, branchId, password));

    /// <summary>Chốt tháng (Year, month) bằng dòng MonthClose ghi thẳng, niêm phong gói tháng đó cho một phân hiệu mới bằng Tổng hợp, rồi mở lại tháng.</summary>
    public static async Task<ArchivePackage> SealedMonthAsync(this AppFixture app, int month, string password = Password)
    {
        await app.EnsureVaultAsync();
        var branch = await app.NewBranchAsync();
        await using (await app.CloseMonthAsync(Year, month))
        {
            var (p, error) = await app.SealAsAsync(await app.UserIdAsync(Analyst), PeriodKey.OfMonth(Year, month), branch, password);
            Assert.Null(error);
            return p!;
        }
    }

    private static readonly ConditionalWeakTable<AppFixture, string> Keys = new();
    private static readonly SemaphoreSlim Gate = new(1, 1);

    public static async Task<string> EnsureVaultAsync(this AppFixture app)
    {
        await Gate.WaitAsync();
        try
        {
            if (Keys.TryGetValue(app, out var k)) return k;
            var (key, error) = await app.AsUser<ArchiveVaultService, (string?, string?)>(await app.UserIdAsync(Admin), (v, s) => v.CreateAsync(s));
            Assert.Null(error);
            Keys.Add(app, key!);
            return key!;
        }
        finally { Gate.Release(); }
    }

    /// <summary>Gọi service không cần người đăng nhập.</summary>
    public static async Task<T> Svc<TService, T>(this AppFixture app, Func<TService, Task<T>> act) where TService : notnull
    {
        await using var scope = app.Factory.Services.CreateAsyncScope();
        return await act(scope.ServiceProvider.GetRequiredService<TService>());
    }
}
