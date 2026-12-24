using FieldSalesDms.Web.Data;
using FieldSalesDms.Web.Domain;
using FieldSalesDms.Web.Jobs;
using FieldSalesDms.Web.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace FieldSalesDms.Tests.M8;

/// <summary>Chuỗi băm nhật ký sửa đổi nối bằng trigger PostgreSQL (security.md, Review Focus 3 của M8).</summary>
[Collection(nameof(AppCollection))]
public class AuditChainTests(AppFixture app)
{
    private async Task<AuditChainResult> Verify()
    {
        using var scope = app.Factory.Services.CreateScope();
        return await scope.ServiceProvider.GetRequiredService<AuditChainVerifier>().VerifyAsync();
    }

    private async Task<long> LastId()
    {
        using var scope = app.Factory.Services.CreateScope();
        return await scope.ServiceProvider.GetRequiredService<AppDbContext>().AuditLogs.MaxAsync(a => a.Id);
    }

    private async Task<NpgsqlConnection> Owner()
    {
        var c = new NpgsqlConnection(app.ConnectionString);
        await c.OpenAsync();
        return c;
    }

    [Fact]
    public async Task Security_audit_chain_links_rows()
    {
        var from = await LastId();
        string before;
        using (var scope = app.Factory.Services.CreateScope())
            before = (await scope.ServiceProvider.GetRequiredService<SettingService>().GetAsync("LiveRefreshSeconds"))!;
        try
        {
            foreach (var v in new[] { "20", "25", "30" })
            {
                using var scope = app.Factory.Services.CreateScope();
                Assert.Null(await scope.ServiceProvider.GetRequiredService<SettingService>().UpdateAsync("LiveRefreshSeconds", v, "Thử chuỗi băm", isAdmin: true));
            }
            using var s2 = app.Factory.Services.CreateScope();
            var rows = await s2.ServiceProvider.GetRequiredService<AppDbContext>().AuditLogs.AsNoTracking().Where(a => a.Id > from).OrderBy(a => a.Id).ToListAsync();
            Assert.True(rows.Count >= 3);
            Assert.All(rows, r => Assert.Matches("^[0-9a-f]{64}$", r.Hash!));
            for (var i = 1; i < rows.Count; i++) Assert.Equal(rows[i - 1].Hash, rows[i].PrevHash);
            var result = await Verify();
            Assert.True(result.Ok, $"Đứt ở {result.FirstBrokenId}");
            Assert.Equal(rows[^1].Id, result.LastId);
            Assert.Equal(rows[^1].Hash, result.LastHash);
        }
        finally
        {
            using var scope = app.Factory.Services.CreateScope();
            await scope.ServiceProvider.GetRequiredService<AppDbContext>().Settings.Where(s => s.Key == "LiveRefreshSeconds")
                .ExecuteUpdateAsync(x => x.SetProperty(s => s.Value, before));
        }
    }

    [Fact]
    public async Task Security_audit_chain_serial_under_concurrent_saves()
    {
        var from = await LastId();
        // 20 giao dịch song song, mỗi giao dịch giữ một lúc trước khi ghi xong, để các lần nối chuỗi chắc chắn chồng nhau
        await Task.WhenAll(Enumerable.Range(0, 20).Select(i => Task.Run(async () =>
        {
            using var scope = app.Factory.Services.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            await using var tx = await db.Database.BeginTransactionAsync();
            db.AuditLogs.Add(new AuditLog { AtUtc = DateTime.UtcNow, Entity = nameof(Setting), Key = "Song song " + i, Action = AuditAction.Update, NewValues = $$"""{"Value":"{{i}}"}""" });
            await db.SaveChangesAsync();
            await Task.Delay(Random.Shared.Next(5, 40));
            await tx.CommitAsync();
        })));

        using var s2 = app.Factory.Services.CreateScope();
        var rows = await s2.ServiceProvider.GetRequiredService<AppDbContext>().AuditLogs.AsNoTracking().Where(a => a.Id > from).OrderBy(a => a.Id).ToListAsync();
        Assert.Equal(20, rows.Count(r => r.Key.StartsWith("Song song ", StringComparison.Ordinal)));
        for (var i = 1; i < rows.Count; i++) Assert.Equal(rows[i - 1].Hash, rows[i].PrevHash);
        var result = await Verify();
        Assert.True(result.Ok, $"Đứt ở {result.FirstBrokenId}");
    }

    [Fact]
    public async Task Security_audit_chain_detects_row_edited_in_database()
    {
        using (var scope = app.Factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            db.AuditLogs.Add(new AuditLog { AtUtc = DateTime.UtcNow, Entity = nameof(Setting), Key = "Sửa lén", Action = AuditAction.Update, Reason = "gốc" });
            db.AuditLogs.Add(new AuditLog { AtUtc = DateTime.UtcNow, Entity = nameof(Setting), Key = "Sau dòng sửa lén", Action = AuditAction.Update });
            await db.SaveChangesAsync();
        }
        long id;
        using (var scope = app.Factory.Services.CreateScope())
            id = await scope.ServiceProvider.GetRequiredService<AppDbContext>().AuditLogs.Where(a => a.Key == "Sửa lén").MaxAsync(a => a.Id);

        await using var c = await Owner();
        async Task Exec(string sql) { await using var cmd = new NpgsqlCommand(sql, c); await cmd.ExecuteNonQueryAsync(); }
        await Exec("""ALTER TABLE "AuditLogs" DISABLE TRIGGER audit_log_no_change""");
        try
        {
            await Exec($"""UPDATE "AuditLogs" SET "Reason" = 'sửa lén' WHERE "Id" = {id}""");
            var r = await Verify();
            Assert.False(r.Ok);
            Assert.Equal(id, r.FirstBrokenId);
        }
        finally
        {
            // Trả lại như cũ để CSDL dùng chung vẫn liền mạch cho test khác
            await Exec($"""UPDATE "AuditLogs" SET "Reason" = 'gốc' WHERE "Id" = {id}""");
            await Exec("""ALTER TABLE "AuditLogs" ENABLE TRIGGER audit_log_no_change""");
        }
        Assert.True((await Verify()).Ok);
    }

    [Fact]
    public async Task Security_audit_update_blocked_at_database()
    {
        await using var c = await Owner();
        foreach (var sql in new[] { """UPDATE "AuditLogs" SET "Reason" = 'x' WHERE "Id" = (SELECT min("Id") FROM "AuditLogs")""",
                                     """DELETE FROM "AuditLogs" WHERE "Id" = (SELECT min("Id") FROM "AuditLogs")""",
                                     """TRUNCATE "AuditLogs" """ })
        {
            await using var cmd = new NpgsqlCommand(sql, c);
            var e = await Assert.ThrowsAsync<PostgresException>(() => cmd.ExecuteNonQueryAsync());
            Assert.Contains("chỉ được thêm", e.MessageText);
        }
        // Xóa theo hạn lưu (RetentionJob) phải bật cờ trong giao dịch; ở đây chỉ thử rồi quay lui
        await using var tx = await c.BeginTransactionAsync();
        await using (var set = new NpgsqlCommand("SET LOCAL fieldsales.retention = 'on'", c, tx)) await set.ExecuteNonQueryAsync();
        await using (var del = new NpgsqlCommand("""DELETE FROM "AuditLogs" WHERE "Id" = (SELECT min("Id") FROM "AuditLogs")""", c, tx))
            Assert.Equal(1, await del.ExecuteNonQueryAsync());
        await tx.RollbackAsync();
    }

    [Fact]
    public async Task Security_audit_chain_job_writes_anchor_file()
    {
        var day = new DateOnly(2026, 12, 1);
        using var scope = app.Factory.Services.CreateScope();
        var runner = scope.ServiceProvider.GetRequiredService<JobRunner>();
        await runner.RunAsync(AuditChainJob.JobName, day, CancellationToken.None);
        var text = await File.ReadAllTextAsync(Path.Combine(app.AnchorPath, "2026-12-01.txt"));
        Assert.Contains("ok=true", text);
        Assert.Matches("last_hash=[0-9a-f]{64}", text);
        Assert.True(scope.ServiceProvider.GetRequiredService<AuditChainState>().Last!.Ok);
    }
}
