using System.Data;
using FieldSalesDms.Web.Data;
using Microsoft.EntityFrameworkCore;

namespace FieldSalesDms.Web.Services;

/// <summary>Kết quả kiểm chuỗi băm nhật ký. FirstBrokenId: dòng đầu tiên bị sửa hoặc chèn lệch (null nếu liền mạch).</summary>
public record AuditChainResult(bool Ok, long? FirstBrokenId, long LastId, string? LastHash);

/// <summary>Lần kiểm gần nhất (job đêm ghi, /health đọc ở Task 9 của M8).</summary>
public sealed class AuditChainState
{
    public AuditChainResult? Last { get; set; }
    public DateTime? CheckedAtUtc { get; set; }
}

/// <summary>Chạy deploy/sql/verify-audit-chain.sql (nhúng vào ứng dụng) để kiểm chuỗi băm do trigger PostgreSQL nối (security.md).</summary>
public class AuditChainVerifier(AppDbContext db)
{
    public static readonly string Sql = ReadSql();

    private static string ReadSql()
    {
        using var s = typeof(AuditChainVerifier).Assembly.GetManifestResourceStream("verify-audit-chain.sql")
            ?? throw new InvalidOperationException("Thiếu tệp verify-audit-chain.sql trong ứng dụng.");
        using var r = new StreamReader(s);
        return r.ReadToEnd();
    }

    public async Task<AuditChainResult> VerifyAsync(CancellationToken ct = default)
    {
        var conn = db.Database.GetDbConnection();
        var opened = conn.State != ConnectionState.Open;
        if (opened) await conn.OpenAsync(ct);
        try
        {
            await using var cmd = conn.CreateCommand();
            cmd.CommandText = Sql;
            cmd.CommandTimeout = 600;
            await using var rd = await cmd.ExecuteReaderAsync(ct);
            await rd.ReadAsync(ct);
            long? broken = rd.IsDBNull(0) ? null : rd.GetInt64(0);
            var lastId = rd.IsDBNull(1) ? 0 : rd.GetInt64(1);
            var lastHash = rd.IsDBNull(2) ? null : rd.GetString(2);
            return new AuditChainResult(broken is null, broken, lastId, lastHash);
        }
        finally { if (opened) await conn.CloseAsync(); }
    }
}
