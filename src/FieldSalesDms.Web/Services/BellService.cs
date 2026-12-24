using FieldSalesDms.Web.Domain;
using Microsoft.Extensions.Caching.Memory;

namespace FieldSalesDms.Web.Services;

/// <summary>Một dòng trong chuông thanh trên: một nhóm việc đang chờ và số lượng.</summary>
public sealed record BellItem(string Icon, string Tone, string Title, string Detail, string Href, int Count);

/// <summary>
/// Chuông ở thanh trên chỉ gom lại những việc đã có sẵn chỗ khác, không phải hệ thống thông báo mới:
/// nhóm việc của "Việc cần làm" (TodoService, chỉ đọc, không giao việc cho ai — BR-219) và phiếu nhận chờ kiểm tra (BR-23).
/// Bộ phận tổng hợp chỉ thấy phần việc của mình (yêu cầu bổ sung quá hạn, phiếu nhận). Giữ 60 giây theo từng người như số đỏ trên menu.
/// </summary>
public class BellService(TodoService todo, StockService stock, ScopeService scope, IMemoryCache cache)
{
    public static string Key(Guid userId) => $"bell:{userId}";

    private static readonly IReadOnlyDictionary<TodoKind, (string Icon, string Tone)> Looks = new Dictionary<TodoKind, (string, string)>
    {
        [TodoKind.AtRiskOutlets] = ("alert", "#B91C1C"),
        [TodoKind.UnverifiedOutlets] = ("store", "#15803D"),
        [TodoKind.PendingChangeRequests] = ("pen", "#C2410C"),
        [TodoKind.PendingClosures] = ("x", "#B91C1C"),
        [TodoKind.ArchiveSuggestions] = ("book", "#64748B"),
        [TodoKind.PlansNotSubmitted] = ("cal", "#B45309"),
        [TodoKind.AreasWithoutPrimary] = ("pin", "#7C3AED"),
        [TodoKind.UnreadRequiredNotices] = ("bell", "#2A55BD"),
        [TodoKind.OverdueSupplements] = ("clock", "#B45309"),
    };

    public async Task<IReadOnlyList<BellItem>> ForCurrentUserAsync()
    {
        var s = await scope.CurrentAsync();
        if (s.Role is not (AppRoles.Admin or AppRoles.Supervisor or AppRoles.Analyst)) return [];
        return await cache.GetOrCreateAsync(Key(s.UserId), async e =>
        {
            e.AbsoluteExpirationRelativeToNow = MenuBadgeService.CacheFor;
            return await BuildAsync(s);
        }) ?? [];
    }

    public async Task<IReadOnlyList<BellItem>> BuildAsync(UserScope s)
    {
        var items = new List<BellItem>();
        if (s.Can(Perm.ReceiptsCheck))
        {
            var pending = await stock.PendingReceiptsAsync(s);
            if (pending.Count > 0)
                items.Add(new("receipt", "#B45309", "Phiếu nhận chờ kiểm tra", $"Mới nhất: {pending[0].RepName}, {pending[0].DistributorName}", "/admin/duyet-phieu-nhan", pending.Count));
        }
        var groups = await todo.ForSupervisorAsync();
        if (s.Role == AppRoles.Analyst) groups = groups.Where(g => g.Kind == TodoKind.OverdueSupplements).ToList();
        foreach (var g in groups)
        {
            var (icon, tone) = Looks[g.Kind];
            items.Add(new(icon, tone, g.Title, g.Top.FirstOrDefault()?.Title ?? "", g.Href, g.Count));
        }
        return items;
    }
}
