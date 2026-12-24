using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Mvc.Testing;
using FieldSalesDms.Tests.M4;
using FieldSalesDms.Web.Domain;
using FieldSalesDms.Web.Services;
using FieldSalesDms.Web.Services.Archive;
using Microsoft.EntityFrameworkCore;
using static FieldSalesDms.Tests.M7.M7Kit;

namespace FieldSalesDms.Tests.Archive;

/// <summary>Kho lưu trữ có khóa và khóa khôi phục (BR-166). Kho là một dòng dùng chung cả CSDL test: ArchiveKit.EnsureVaultAsync tạo một lần.</summary>
[Collection(nameof(AppCollection))]
public class ArchiveVaultTests(AppFixture app)
{
    [Fact]
    public async Task BR166_vault_created_once_and_key_shown_once()
    {
        var key = await app.EnsureVaultAsync();
        var (again, error) = await app.AsUser<ArchiveVaultService, (string?, string?)>(await app.UserIdAsync(Admin), (v, s) => v.CreateAsync(s));
        Assert.Null(again);
        Assert.Equal("Kho đã được tạo.", error);

        var vault = await app.Db(db => db.ArchiveVaults.AsNoTracking().SingleAsync());
        Assert.Equal(ArchiveCrypto.Iterations, vault.KdfIterations);
        var keyBytes = Encoding.UTF8.GetBytes(key);
        foreach (var blob in new[] { vault.RecoveryKeyHash, vault.RecoveryHashSalt, vault.PublicKey, vault.EncryptedPrivateKey, vault.PrivateKeySalt })
            Assert.False(blob.AsSpan().IndexOf(keyBytes) >= 0);
        // Không chỗ nào trong CSDL chứa khóa khôi phục, kể cả nhật ký
        var logs = (await app.Db(db => db.AuditLogs.AsNoTracking().Where(a => a.Entity.StartsWith("Archive")).Select(a => new { a.NewValues, a.Reason }).ToListAsync()))
            .Select(a => (a.NewValues ?? "") + (a.Reason ?? "")).ToList();
        Assert.NotEmpty(logs);
        Assert.DoesNotContain(logs, l => l.Contains(key) || l.Contains(RecoveryKey.Format(key)));
        Assert.True(await app.Db(db => db.ArchiveAccesses.AnyAsync(a => a.Kind == ArchiveAccessKind.CreateVault && a.Success)));
    }

    [Fact]
    public async Task BR166_only_admin_creates_vault()
    {
        var analyst = await app.UserIdAsync(Analyst);
        await Assert.ThrowsAsync<ForbiddenException>(() => app.AsUser<ArchiveVaultService, (string?, string?)>(analyst, (v, s) => v.CreateAsync(s)));
    }

    [Fact]
    public void BR166_recovery_key_format()
    {
        var keys = Enumerable.Range(0, 50).Select(_ => RecoveryKey.Generate()).ToList();
        Assert.Equal(50, keys.Distinct().Count());
        foreach (var k in keys)
        {
            Assert.Equal(24, k.Length);
            Assert.All(k, c => Assert.Contains(c, RecoveryKey.Alphabet));
            Assert.DoesNotContain(k, c => c is 'I' or 'L' or 'O' or 'U');
        }
        var key = keys[0];
        var printed = RecoveryKey.Format(key);
        Assert.Matches("^[0-9A-Z]{4}(-[0-9A-Z]{4}){5}$", printed);
        Assert.True(RecoveryKey.TryNormalize(printed.ToLowerInvariant(), out var n1));
        Assert.Equal(key, n1);
        Assert.True(RecoveryKey.TryNormalize(" " + string.Join(' ', printed.Split('-')) + " ", out var n2));
        Assert.Equal(key, n2);
        // Crockford: O đọc là 0, I và L đọc là 1
        Assert.True(RecoveryKey.TryNormalize("OIL" + new string('2', 21), out var n3));
        Assert.Equal("011" + new string('2', 21), n3);
        Assert.False(RecoveryKey.TryNormalize(key[..23], out _));
        Assert.False(RecoveryKey.TryNormalize(key[..23] + "U", out _));
    }

    [Fact]
    public async Task BR166_wrong_recovery_key_rejected()
    {
        var key = await app.EnsureVaultAsync();
        var dek = ArchiveCrypto.NewDek();
        var vault = await app.Db(db => db.ArchiveVaults.AsNoTracking().SingleAsync());
        var wrapped = ArchiveVaultService.WrapForRecovery(vault, dek);

        var other = RecoveryKey.Generate();
        await Assert.ThrowsAsync<ArchiveAccessDeniedException>(() => app.Svc<ArchiveVaultService, byte[]>(v => v.UnwrapWithRecoveryAsync(other, wrapped)));
        await Assert.ThrowsAsync<ArchiveAccessDeniedException>(() => app.Svc<ArchiveVaultService, byte[]>(v => v.UnwrapWithRecoveryAsync("không phải khóa", wrapped)));
        Assert.Equal(dek, await app.Svc<ArchiveVaultService, byte[]>(v => v.UnwrapWithRecoveryAsync(RecoveryKey.Format(key).ToLowerInvariant(), wrapped)));
    }

    [Fact]
    public async Task BR166_create_vault_page_warns_and_shows_key_once()
    {
        // CSDL riêng: kho của CSDL dùng chung đã được tạo
        const string phone = "0911999001";
        await using var factory = app.NewApp("Development", ("Seed:DevUsers:0:Phone", phone), ("Seed:DevUsers:0:Password", AppFixture.Password),
            ("Seed:DevUsers:0:Role", AppRoles.Admin), ("Seed:DevUsers:0:Name", "Trưởng phòng Kho"));
        var c = factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false, BaseAddress = TestHttp.Https });
        await TestHttp.LoginAsync(c, phone);
        await TestHttp.EnableTwoFactorAsync(c, phone); // BR-205: Trưởng phòng phải bật hai lớp trước

        var first = WebUtility.HtmlDecode(await c.GetStringAsync("/admin/luu-tru/kho"));
        Assert.Contains("Quên mật khẩu và mất khóa khôi phục thì không mở được gói", first);
        Assert.Contains("Tạo kho và in khóa khôi phục", first);

        var noAck = await TestHttp.PostFormAsync(c, "/admin/luu-tru/kho?handler=CreateVault", new(), "/admin/luu-tru/kho");
        Assert.Contains("Hãy đánh dấu đã hiểu cảnh báo", WebUtility.HtmlDecode(await noAck.Content.ReadAsStringAsync()));

        var created = await TestHttp.PostFormAsync(c, "/admin/luu-tru/kho?handler=CreateVault", new() { ["hieu"] = "true" }, "/admin/luu-tru/kho");
        Assert.Equal(HttpStatusCode.OK, created.StatusCode);
        Assert.Contains("no-store", created.Headers.CacheControl?.ToString());
        var html = WebUtility.HtmlDecode(await created.Content.ReadAsStringAsync());
        Assert.Contains("Chỉ hiện một lần.", html);
        Assert.Contains("Tôi đã in và cất khóa khôi phục", html);
        var key = Regex.Match(html, "[0-9A-Z]{4}(-[0-9A-Z]{4}){5}").Value;
        Assert.True(RecoveryKey.TryNormalize(key, out _));

        var after = WebUtility.HtmlDecode(await c.GetStringAsync("/admin/luu-tru/kho"));
        Assert.DoesNotContain(key, after);
        Assert.Contains("Kho gói lưu trữ có khóa", after);
        var again = await TestHttp.PostFormAsync(c, "/admin/luu-tru/kho?handler=CreateVault", new() { ["hieu"] = "true" }, "/admin/luu-tru/kho");
        Assert.Contains("Kho đã được tạo.", WebUtility.HtmlDecode(await again.Content.ReadAsStringAsync()));
    }
}
