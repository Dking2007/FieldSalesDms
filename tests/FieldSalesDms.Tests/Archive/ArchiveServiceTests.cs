using System.Security.Cryptography;
using System.Text;
using FieldSalesDms.Tests.M4;
using FieldSalesDms.Tests.M6;
using FieldSalesDms.Tests.M7;
using FieldSalesDms.Web.Domain;
using FieldSalesDms.Web.Services;
using FieldSalesDms.Web.Services.Archive;
using Microsoft.EntityFrameworkCore;
using static FieldSalesDms.Tests.Archive.ArchiveKit;
using static FieldSalesDms.Tests.M7.M7Kit;

namespace FieldSalesDms.Tests.Archive;

/// <summary>Niêm phong kỳ đã chốt sổ thành gói mã hóa (BR-164, 165, 76). Năm 2055, mỗi test một tháng riêng và một phân hiệu mới.</summary>
[Collection(nameof(AppCollection))]
public class ArchiveServiceTests(AppFixture app)
{
    [Fact]
    public async Task BR164_seal_closed_month_creates_package_without_password_in_db()
    {
        var p = await app.SealedMonthAsync(1);
        var path = Path.GetFullPath(Path.Combine(app.ArchivePath, p.FilePath));
        Assert.True(File.Exists(path));
        Assert.StartsWith(Path.GetFullPath(app.ArchivePath), path);
        Assert.Equal(Convert.ToHexStringLower(SHA256.HashData(await File.ReadAllBytesAsync(path))), p.CipherSha256);
        Assert.Equal(new FileInfo(path).Length, p.SizeBytes);
        Assert.Equal(ArchivePeriodKind.Month, p.PeriodKind);
        Assert.Equal(new DateOnly(Year, 1, 1), p.PeriodStart);
        Assert.Equal((16, 4, 48, 600_000), (p.Salt.Length, p.Nonce.Length, p.WrappedDek.Length, p.KdfIterations));
        Assert.True(p.FileCount >= 2);

        var pw = Encoding.UTF8.GetBytes(Password);
        var row = await app.Db(db => db.ArchivePackages.AsNoTracking().SingleAsync(x => x.Id == p.Id));
        foreach (var blob in new[] { row.Salt, row.Nonce, row.WrappedDek, row.WrapNonce, row.RecoveryWrappedDek, await File.ReadAllBytesAsync(path) })
            Assert.True(blob.AsSpan().IndexOf(pw) < 0);
        var logs = (await app.Db(db => db.AuditLogs.AsNoTracking().Where(a => a.Entity.StartsWith("Archive")).Select(a => new { a.NewValues, a.Reason }).ToListAsync()))
            .Select(a => a.NewValues + a.Reason).ToList();
        Assert.DoesNotContain(logs, l => l.Contains(Password));
        Assert.True(await app.Db(db => db.ArchiveAccesses.AnyAsync(a => a.PackageId == p.Id && a.Kind == ArchiveAccessKind.Seal && a.Success)));
        // Tệp gói không phải zip đọc được: phần đầu là định dạng riêng, phần còn lại là bản mã
        Assert.Equal("BSARCH01"u8.ToArray(), (await File.ReadAllBytesAsync(path))[..8]);
    }

    [Fact]
    public async Task BR164_cannot_seal_open_month()
    {
        await app.EnsureVaultAsync();
        var (p, error) = await app.SealAsAsync(await app.UserIdAsync(Analyst), PeriodKey.OfMonth(Year, 2), await app.NewBranchAsync());
        Assert.Null(p);
        Assert.Equal("Tháng này chưa chốt sổ, chưa niêm phong được.", error);
        var (_, week) = await app.SealAsAsync(await app.UserIdAsync(Analyst), PeriodKey.Parse($"{Year}-W10")!, null);
        Assert.Equal("Chỉ niêm phong được tháng, quý hoặc năm.", week);
    }

    [Fact]
    public async Task BR164_quarter_needs_three_closed_months()
    {
        await app.EnsureVaultAsync();
        var (analyst, branch, q4) = (await app.UserIdAsync(Analyst), await app.NewBranchAsync(), PeriodKey.Parse($"{Year}-Q4")!);
        await using var oct = await app.CloseMonthAsync(Year, 10);
        await using var nov = await app.CloseMonthAsync(Year, 11);
        var (_, error) = await app.SealAsAsync(analyst, q4, branch);
        Assert.Equal($"Quý 4/{Year} chưa chốt sổ đủ 3 tháng, chưa niêm phong được.", error);
        Assert.DoesNotContain(await app.Svc<ArchiveService, IReadOnlyList<PeriodKey>>(a => a.SealablePeriodsAsync()), k => k == q4);

        await using var dec = await app.CloseMonthAsync(Year, 12);
        Assert.Contains(await app.Svc<ArchiveService, IReadOnlyList<PeriodKey>>(a => a.SealablePeriodsAsync()), k => k == q4);
        var c = await app.ClientAsync(Analyst);
        var a29 = $"/admin/luu-tru?ky={q4}&phanHieu={branch}";
        Assert.Contains("Niêm phong kỳ này", System.Net.WebUtility.HtmlDecode(await c.GetStringAsync(a29)));
        var (p, ok) = await app.SealAsAsync(analyst, q4, branch);
        Assert.DoesNotContain("Niêm phong kỳ này", System.Net.WebUtility.HtmlDecode(await c.GetStringAsync(a29)));
        Assert.Null(ok);
        Assert.Equal((ArchivePeriodKind.Quarter, new DateOnly(Year, 10, 1)), (p!.PeriodKind, p.PeriodStart));
        var (_, again) = await app.SealAsAsync(analyst, q4, branch);
        Assert.Equal("Kỳ này đã có gói lưu trữ đang hiệu lực.", again);
    }

    [Fact]
    public async Task BR164_password_min_10_chars()
    {
        await app.EnsureVaultAsync();
        await using var _ = await app.CloseMonthAsync(Year, 3);
        var (p, error) = await app.SealAsAsync(await app.UserIdAsync(Analyst), PeriodKey.OfMonth(Year, 3), await app.NewBranchAsync(), "123456789");
        Assert.Null(p);
        Assert.Equal("Mật khẩu phải có ít nhất 10 ký tự.", error);
    }

    [Fact]
    public async Task BR165_only_analyst_seals()
    {
        await app.EnsureVaultAsync();
        await using var _ = await app.CloseMonthAsync(Year, 4);
        var branch = await app.NewBranchAsync();
        foreach (var phone in new[] { Admin, Supervisor })
        {
            var id = await app.UserIdAsync(phone);
            await Assert.ThrowsAsync<ForbiddenException>(() => app.SealAsAsync(id, PeriodKey.OfMonth(Year, 4), branch));
        }
        var sup = await app.NewSupervisorAsync(app.BranchAId);
        await app.GrantAsync(sup.Id, Perm.ArchiveOpen);
        await Assert.ThrowsAsync<ForbiddenException>(() => app.SealAsAsync(sup.Id, PeriodKey.OfMonth(Year, 4), branch));
    }

    [Fact]
    public async Task BR76_reopen_supersedes_month_and_quarter_packages()
    {
        await app.EnsureVaultAsync();
        var (analyst, admin, branch) = (await app.UserIdAsync(Analyst), await app.UserIdAsync(Admin), await app.NewBranchAsync());
        await using var apr = await app.CloseMonthAsync(Year, 4);
        await using var may = await app.CloseMonthAsync(Year, 5);
        await using var jun = await app.CloseMonthAsync(Year, 6);
        var m4 = (await app.SealAsAsync(analyst, PeriodKey.OfMonth(Year, 4), branch)).Package!;
        var m5 = (await app.SealAsAsync(analyst, PeriodKey.OfMonth(Year, 5), branch)).Package!;
        var q2 = (await app.SealAsAsync(analyst, PeriodKey.Parse($"{Year}-Q2")!, branch)).Package!;

        Assert.Null(await app.AsUser<MonthCloseService, string?>(admin, (m, s) => m.ReopenAsync(s, Year, 5, "Sửa phiếu sai")));
        var superseded = await app.Db(db => db.ArchivePackages.AsNoTracking().Where(p => p.Id == m4.Id || p.Id == m5.Id || p.Id == q2.Id)
            .ToDictionaryAsync(p => p.Id, p => p.SupersededAtUtc != null));
        Assert.False(superseded[m4.Id]);
        Assert.True(superseded[m5.Id]);
        Assert.True(superseded[q2.Id]);

        var rows = await app.AsUser<ArchiveService, IReadOnlyList<ArchivePackageRow>>(analyst, (a, s) => a.ListAsync(s));
        Assert.Equal(ArchivePackageState.Superseded, rows.Single(r => r.Id == m5.Id).State);
        Assert.Equal(ArchivePackageState.Intact, rows.Single(r => r.Id == m4.Id).State);
        // Chốt lại tháng 5 thì niêm phong lại được (gói cũ không còn hiệu lực)
        await app.Db(db => db.MonthCloses.Where(c => c.Year == Year && c.Month == 5).ExecuteUpdateAsync(x => x.SetProperty(c => c.Status, MonthCloseStatus.Closed)));
        Assert.Null((await app.SealAsAsync(analyst, PeriodKey.OfMonth(Year, 5), branch)).Error);
    }
}
