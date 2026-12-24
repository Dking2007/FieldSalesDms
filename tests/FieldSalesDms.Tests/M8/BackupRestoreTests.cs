using System.Text.Json;
using FieldSalesDms.Web.Data;
using FieldSalesDms.Web.Domain;
using FieldSalesDms.Web.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace FieldSalesDms.Tests.M8;

/// <summary>
/// M8 Task 10, Review Focus 4: bản sao lưu khôi phục được thật. Chạy đúng script <c>deploy/backup/dump-verify.sh</c> mà backup.sh dùng
/// (pg_dump trên snapshot, khôi phục thử vào CSDL tạm, so bản kê và chuỗi băm) bên trong container PostgreSQL của bộ test.
/// </summary>
[Collection(nameof(AppCollection))]
public class BackupRestoreTests(AppFixture app)
{
    private static string RepoRoot()
    {
        var d = new DirectoryInfo(AppContext.BaseDirectory);
        while (d is not null && !File.Exists(Path.Combine(d.FullName, "FieldSalesDms.sln"))) d = d.Parent;
        return d?.FullName ?? throw new InvalidOperationException("Không thấy thư mục gốc repo");
    }

    private string Db => new NpgsqlConnectionStringBuilder(app.ConnectionString).Database!;

    private string Cs(string db) => new NpgsqlConnectionStringBuilder(app.ConnectionString) { Database = db }.ConnectionString;

    /// <summary>Chép script và SQL vào container, trả thư mục làm việc mới.</summary>
    private async Task<string> StageAsync()
    {
        var root = RepoRoot();
        var dir = "/tmp/bk-" + TestData.Unique();
        await app.Postgres.CopyAsync(await File.ReadAllBytesAsync(Path.Combine(root, "deploy/backup/dump-verify.sh")), $"{dir}/dump-verify.sh", Convert.ToUInt32("755", 8));
        foreach (var f in new[] { "manifest.sql", "verify-audit-chain.sql" })
            await app.Postgres.CopyAsync(await File.ReadAllBytesAsync(Path.Combine(root, "deploy/sql", f)), $"{dir}/sql/{f}");
        await Exec("mkdir", "-p", $"{dir}/w");
        return dir;
    }

    private async Task<DotNet.Testcontainers.Containers.ExecResult> Exec(params string[] cmd) =>
        await app.Postgres.ExecAsync(["env", "PGUSER=postgres", .. cmd]);

    private async Task<string> ManifestAsync(string db)
    {
        await using var c = new NpgsqlConnection(Cs(db));
        await c.OpenAsync();
        await using var cmd = new NpgsqlCommand(await File.ReadAllTextAsync(Path.Combine(RepoRoot(), "deploy/sql/manifest.sql")), c);
        return (string)(await cmd.ExecuteScalarAsync())!;
    }

    private async Task<AuditChainResult> VerifyAsync(string db)
    {
        await using var c = new NpgsqlConnection(Cs(db));
        await c.OpenAsync();
        await using var cmd = new NpgsqlCommand(AuditChainVerifier.Sql, c);
        await using var rd = await cmd.ExecuteReaderAsync();
        await rd.ReadAsync();
        long? broken = rd.IsDBNull(0) ? null : rd.GetInt64(0);
        return new AuditChainResult(broken is null, broken, rd.IsDBNull(1) ? 0 : rd.GetInt64(1), rd.IsDBNull(2) ? null : rd.GetString(2));
    }

    [Fact]
    public async Task Backup_dump_restores_into_clean_database_with_same_counts_and_audit_chain()
    {
        using (var scope = app.Factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            for (var i = 0; i < 3; i++)
                db.AuditLogs.Add(new AuditLog { AtUtc = DateTime.UtcNow, Entity = nameof(Setting), Key = "Sao lưu thử " + i, Action = AuditAction.Update, Reason = "thử sao lưu" });
            await db.SaveChangesAsync();
        }
        var dir = await StageAsync();

        // Đúng lệnh backup.sh chạy: dump trên snapshot + tự khôi phục thử + so bản kê + kiểm chuỗi băm
        var run = await Exec("sh", $"{dir}/dump-verify.sh", Db, $"{dir}/w", $"{dir}/sql");
        Assert.True(run.ExitCode == 0, run.Stderr + run.Stdout);
        Assert.Contains("khớp số dòng mọi bảng", run.Stdout);
        Assert.Equal(0, (await Exec("test", "-s", $"{dir}/w/db.dump")).ExitCode);
        Assert.NotEqual(0, (await Exec("test", "-e", $"{dir}/w/dump.rc")).ExitCode);
        // CSDL thử đã được xóa
        Assert.DoesNotContain("_verify_", (await Exec("psql", "-At", "-c", "SELECT string_agg(datname, ',') FROM pg_database")).Stdout);

        // Khôi phục độc lập vào một CSDL sạch, như restore.sh làm trên máy khác
        var restored = "restored_" + TestData.Unique();
        Assert.Equal(0, (await Exec("createdb", restored)).ExitCode);
        var r = await Exec("pg_restore", "--no-owner", "--no-privileges", "--exit-on-error", "-d", restored, $"{dir}/w/db.dump");
        Assert.True(r.ExitCode == 0, r.Stderr);

        var dumped = (await Exec("cat", $"{dir}/w/manifest-db.json")).Stdout.Trim();
        Assert.Equal(dumped, await ManifestAsync(restored));
        using var json = JsonDocument.Parse(dumped);
        var counts = json.RootElement.GetProperty("counts");
        Assert.True(counts.GetProperty("AuditLogs").GetInt64() >= 3);
        Assert.True(counts.GetProperty("Settings").GetInt64() > 0);

        var source = await VerifyAsync(Db);
        var copy = await VerifyAsync(restored);
        Assert.True(copy.Ok);
        Assert.Equal(json.RootElement.GetProperty("audit_last_hash").GetString(), copy.LastHash);
        Assert.True(source.LastId >= copy.LastId); // bộ test có thể ghi thêm sau lúc sao lưu

        // Bản dump có dòng nhật ký bị sửa thẳng: script dừng, mã lỗi khác 0
        await using (var c = new NpgsqlConnection(Cs(restored)))
        {
            await c.OpenAsync();
            await new NpgsqlCommand("""
                ALTER TABLE "AuditLogs" DISABLE TRIGGER audit_log_no_change;
                UPDATE "AuditLogs" SET "Reason" = 'sửa lén' WHERE "Id" = (SELECT "Id" FROM "AuditLogs" ORDER BY "Id" DESC OFFSET 1 LIMIT 1);
                ALTER TABLE "AuditLogs" ENABLE TRIGGER audit_log_no_change;
                """, c).ExecuteNonQueryAsync();
        }
        var bad = await Exec("sh", $"{dir}/dump-verify.sh", restored, $"{dir}/w", $"{dir}/sql");
        Assert.NotEqual(0, bad.ExitCode);
        Assert.Contains("đứt", bad.Stderr);

        await Exec("dropdb", restored);
        await Exec("rm", "-rf", dir);
    }

    [Fact]
    public async Task Backup_manifest_sql_counts_match_ef_counts()
    {
        using var json = JsonDocument.Parse(await ManifestAsync(Db));
        var counts = json.RootElement.GetProperty("counts");
        using var scope = app.Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        Assert.Equal(await db.AuditLogs.LongCountAsync(), counts.GetProperty("AuditLogs").GetInt64());
        Assert.Equal(await db.Settings.LongCountAsync(), counts.GetProperty("Settings").GetInt64());
        Assert.Equal(await db.Users.LongCountAsync(), counts.GetProperty("AspNetUsers").GetInt64());
        Assert.Equal(await db.Provinces.LongCountAsync(), counts.GetProperty("Provinces").GetInt64());
        Assert.Equal(await db.Visits.LongCountAsync(), counts.GetProperty("Visits").GetInt64());
        Assert.True(counts.TryGetProperty("__EFMigrationsHistory", out _));
        Assert.Equal(await db.AuditLogs.MaxAsync(a => a.Id), json.RootElement.GetProperty("audit_last_id").GetInt64());
        Assert.Equal(await db.AuditLogs.OrderByDescending(a => a.Id).Select(a => a.Hash).FirstAsync(), json.RootElement.GetProperty("audit_last_hash").GetString());
    }
}
