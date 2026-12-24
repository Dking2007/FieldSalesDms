using System.Security.Claims;
using System.Text.Json;
using System.Text.RegularExpressions;
using FieldSalesDms.Web.Data;
using FieldSalesDms.Web.Data.Seed;
using FieldSalesDms.Web.Domain;
using Microsoft.EntityFrameworkCore;

namespace FieldSalesDms.Web.Services;

/// <summary>Bộ lọc A14: khoảng ngày nghiệp vụ, người thực hiện, nhóm, chữ tìm, trang.</summary>
public record AuditFilter(DateOnly From, DateOnly To, Guid? UserId = null, AuditGroup? Group = null, string? Search = null, int Page = 1, int PageSize = 25);

/// <summary>Một dòng A14 đã đổi sang chữ tiếng Việt, không có mã nội bộ.</summary>
public record AuditRow(DateTime AtLocal, string Who, string GroupLabel, string What, string Field, string? OldValue, string? NewValue, string? Reason);

/// <summary>
/// Đọc nhật ký sửa đổi cho A14. Lọc theo quyền người xem (BR-213): không có <c>kpi.view</c> thì không thấy dòng KPI (BR-118),
/// không có <c>archive.open</c> thì không thấy dòng kho lưu trữ (BR-165).
/// </summary>
public partial class AuditQueryService(AppDbContext db, PermissionService perms, IClock clock)
{
    public const int ExportLimit = 50_000;

    [GeneratedRegex("[0-9a-f]{8}(-[0-9a-f]{4}){3}-[0-9a-f]{12}")]
    private static partial Regex GuidText();

    public async Task<PagedList<AuditRow>> QueryAsync(AuditFilter f, ClaimsPrincipal viewer, CancellationToken ct = default)
    {
        var q = await FilterAsync(f, viewer, ct);
        if (q is null) return new([], 0, 1, f.PageSize);
        var page = await q.OrderByDescending(x => x.Id).ToPagedAsync(f.Page, f.PageSize);
        return new(await ToRowsAsync(page.Items, ct), page.Total, page.Page, page.PageSize);
    }

    /// <summary>Gộp khi hiển thị: các dòng liền nhau cùng người, cùng phút, cùng nội dung thành một khối. Không đổi dữ liệu; Excel vẫn đủ từng dòng.</summary>
    public static List<List<AuditRow>> Blocks(IEnumerable<AuditRow> rows)
    {
        var blocks = new List<List<AuditRow>>();
        foreach (var r in rows)
        {
            if (blocks.Count > 0 && Key(blocks[^1][0]) == Key(r)) blocks[^1].Add(r);
            else blocks.Add([r]);
        }
        return blocks;
        static (string, string, DateTime) Key(AuditRow r) => (r.Who, r.What, new DateTime(r.AtLocal.Ticks / TimeSpan.TicksPerMinute * TimeSpan.TicksPerMinute));
    }

    public async Task<byte[]> ExportAsync(AuditFilter f, ClaimsPrincipal viewer, CancellationToken ct = default)
    {
        var q = await FilterAsync(f, viewer, ct);
        var rows = q is null ? [] : await ToRowsAsync(await q.OrderByDescending(x => x.Id).Take(ExportLimit).ToListAsync(ct), ct);
        using var book = ExcelStyle.NewBook();
        var sh = book.AddWorksheet("Nhật ký");
        string[] head = ["Lúc", "Người thực hiện", "Loại", "Nội dung", "Trường", "Cũ", "Mới", "Lý do"];
        for (var i = 0; i < head.Length; i++) sh.Cell(1, i + 1).Value = head[i];
        var r = 2;
        foreach (var x in rows)
        {
            sh.Cell(r, 1).Value = x.AtLocal;
            sh.Cell(r, 1).Style.DateFormat.Format = "dd/MM/yyyy HH:mm";
            ExcelSafe.Put(sh.Cell(r, 2), x.Who);
            ExcelSafe.Put(sh.Cell(r, 3), x.GroupLabel);
            ExcelSafe.Put(sh.Cell(r, 4), x.What);
            ExcelSafe.Put(sh.Cell(r, 5), x.Field);
            ExcelSafe.Put(sh.Cell(r, 6), x.OldValue);
            ExcelSafe.Put(sh.Cell(r, 7), x.NewValue);
            ExcelSafe.Put(sh.Cell(r, 8), x.Reason);
            r++;
        }
        ExcelStyle.Table(sh, 1, head.Length);
        return ExcelStyle.Bytes(book);
    }

    /// <summary>Nhóm người xem được thấy.</summary>
    public async Task<IReadOnlyList<AuditGroup>> VisibleGroupsAsync(ClaimsPrincipal viewer)
    {
        var p = await perms.EffectiveAsync(viewer);
        return Enum.GetValues<AuditGroup>().Where(g => g switch
        {
            AuditGroup.Kpi => p.Contains(Perm.KpiView),
            AuditGroup.Archive => p.Contains(Perm.ArchiveOpen),
            _ => true,
        }).ToList();
    }

    private async Task<IQueryable<AuditLog>?> FilterAsync(AuditFilter f, ClaimsPrincipal viewer, CancellationToken ct)
    {
        var visible = await VisibleGroupsAsync(viewer);
        if (f.Group is { } wanted && !visible.Contains(wanted)) return null;
        var from = clock.StartOfDayUtc(f.From);
        var to = clock.StartOfDayUtc(f.To.AddDays(1));
        var q = db.AuditLogs.AsNoTracking().Where(x => x.AtUtc >= from && x.AtUtc < to);

        var hidden = Enum.GetValues<AuditGroup>().Except(visible).SelectMany(AuditLabels.EntitiesOf).ToList();
        if (hidden.Count > 0) q = q.Where(x => !hidden.Contains(x.Entity));
        if (f.Group is { } g)
        {
            if (g == AuditGroup.Document) { var grouped = AuditLabels.AllGrouped.ToList(); q = q.Where(x => !grouped.Contains(x.Entity)); }
            else { var list = AuditLabels.EntitiesOf(g).ToList(); q = q.Where(x => list.Contains(x.Entity)); }
        }
        if (f.UserId is { } uid) q = q.Where(x => x.UserId == uid);
        if (!string.IsNullOrWhiteSpace(f.Search))
        {
            var s = f.Search.Trim();
            var pattern = "%" + s.Replace("\\", "\\\\").Replace("%", "\\%").Replace("_", "\\_") + "%";
            // Tìm theo lý do, theo tên người thực hiện và theo nhãn mục cấu hình (mã cấu hình không hiện cho người dùng)
            var userIds = await db.Users.Where(u => EF.Functions.ILike(u.FullName, pattern)).Select(u => (Guid?)u.Id).ToListAsync(ct);
            var keys = DefaultSettings.All.Where(d => d.Label.Contains(s, StringComparison.CurrentCultureIgnoreCase)).Select(d => d.Key).ToList();
            q = q.Where(x => (x.Reason != null && EF.Functions.ILike(x.Reason, pattern)) || userIds.Contains(x.UserId)
                || (x.Entity == nameof(Setting) && keys.Contains(x.Key)) || EF.Functions.ILike(x.Key, pattern));
        }
        return q;
    }

    private async Task<List<AuditRow>> ToRowsAsync(IReadOnlyList<AuditLog> logs, CancellationToken ct)
    {
        // Id người dùng nằm ở người sửa, ở khóa và trong giá trị cũ, mới; gom lại để hiện họ tên
        var ids = logs.SelectMany(l => GuidText().Matches($"{l.UserId} {l.Key} {l.OldValues} {l.NewValues}")).Select(m => Guid.Parse(m.Value)).Distinct().ToList();
        var names = await db.Users.Where(u => ids.Contains(u.Id)).ToDictionaryAsync(u => u.Id, u => u.FullName, ct);
        return logs.Select(l =>
        {
            var (field, old, now) = AuditLabels.Change(l, names);
            var obj = Subject(l, names);
            var what = $"{AuditLabels.Verb(l.Action)} {Lower(AuditLabels.Entity(l.Entity))}{(obj.Length > 0 ? ": " + obj : "")}";
            return new AuditRow(clock.ToLocal(l.AtUtc), l.UserId is { } id && names.TryGetValue(id, out var n) ? n : "Hệ thống",
                AuditLabels.GroupLabel(AuditLabels.GroupOf(l.Entity)), what, field, old, now, l.Reason);
        }).ToList();
    }

    private static string Lower(string s) => s.Length > 1 && char.IsLower(s[1]) ? char.ToLowerInvariant(s[0]) + s[1..] : s;

    /// <summary>Tên đối tượng bị sửa: nhãn cấu hình, tên vai trò, họ tên, tên trong giá trị, hoặc số chứng từ.</summary>
    private static string Subject(AuditLog l, IReadOnlyDictionary<Guid, string> names)
    {
        if (l.Entity == nameof(Setting)) return DefaultSettings.Find(l.Key)?.Label ?? "";
        if (l.Entity == "RolePermission") return AppRoles.Display(l.Key);
        if (l.Entity is PhotoService.LimitError or "UserSession" || l.Entity.StartsWith("Archive", StringComparison.Ordinal)) return "";
        if (Guid.TryParse(l.Key, out var k)) return names.GetValueOrDefault(k, "");
        foreach (var json in new[] { l.NewValues, l.OldValues })
        {
            if (json is null) continue;
            using var doc = JsonDocument.Parse(json);
            foreach (var prop in new[] { "Name", "Subject", "Title", "FullName" })
                if (doc.RootElement.ValueKind == JsonValueKind.Object && doc.RootElement.TryGetProperty(prop, out var v) && v.ValueKind == JsonValueKind.String && v.GetString() is { Length: > 0 } t)
                    return t;
        }
        if (l.Entity == nameof(ReportTemplate)) return ReportTemplateService.Title(l.Key);
        return long.TryParse(l.Key, out _) ? "số " + l.Key : "";
    }
}
