using FieldSalesDms.Web.Data;
using FieldSalesDms.Web.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;

namespace FieldSalesDms.Web.Services;

/// <summary>
/// Số đỏ trên menu = số việc đang chờ mình (navigation.md mục 1). Giám sát: "Việc cần làm" mang tổng số việc của TodoService.
/// Tổng hợp: "Hồ sơ cần xử lý" là số hồ sơ còn thiếu trong tháng, "Duyệt phiếu nhận" là số phiếu chờ. Giữ 60 giây theo từng người.
/// </summary>
public class MenuBadgeService(TodoService todo, ComplianceService compliance, AppDbContext db, IMemoryCache cache, ScopeService scope, IClock clock)
{
    public static readonly TimeSpan CacheFor = TimeSpan.FromSeconds(60);
    private static readonly IReadOnlyDictionary<string, int> None = new Dictionary<string, int>();

    public static string Key(Guid userId) => $"badge:{userId}";

    public async Task<IReadOnlyDictionary<string, int>> ForCurrentUserAsync()
    {
        var s = await scope.CurrentAsync();
        if (s.Role is not (AppRoles.Supervisor or AppRoles.Analyst)) return None;
        return await cache.GetOrCreateAsync(Key(s.UserId), async e =>
        {
            e.AbsoluteExpirationRelativeToNow = CacheFor;
            return s.Role == AppRoles.Supervisor ? new Dictionary<string, int> { ["/admin"] = await todo.CountAsync() } : await AnalystAsync(s);
        }) ?? None;
    }

    private async Task<IReadOnlyDictionary<string, int>> AnalystAsync(UserScope s)
    {
        var today = clock.BusinessDate(clock.UtcNow);
        var counts = new Dictionary<string, int>();
        if (s.Can(Perm.ComplianceManage))
            counts["/admin/ho-so"] = (await compliance.ScanAsync(s, new ComplianceQuery(new DateOnly(today.Year, today.Month, 1), today))).Count(i => i.Severity == ComplianceSeverity.Missing);
        if (s.Can(Perm.ReceiptsCheck))
            counts["/admin/duyet-phieu-nhan"] = await scope.ByRep(s, db.StockReceipts).CountAsync(r => !r.IsDeleted && r.CheckStatus == ReceiptCheckStatus.Pending);
        return counts;
    }
}
