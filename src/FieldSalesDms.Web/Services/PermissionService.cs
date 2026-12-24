using System.Security.Claims;
using System.Text.Json;
using FieldSalesDms.Web.Data;
using FieldSalesDms.Web.Domain;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace FieldSalesDms.Web.Services;

public record RolePermissionChange(string Role, string Perm, bool On);

/// <summary>
/// Quyền thật của từng người = quyền của vai trò + cấp thêm còn hạn − bớt đi còn hạn (BR-213).
/// Đọc lại CSDL ở mỗi lượt gọi, nên đổi quyền hay hết hạn có hiệu lực ngay ở lần bấm sau.
/// </summary>
public class PermissionService(AppDbContext db, IAuditContext audit, IClock clock)
{
    public const string LocationPerPersonOnly = "Quyền xem vị trí chỉ cấp riêng từng người, có hạn.";
    private const int LocationMaxDays = 31;

    /// <summary>Vai trò chỉnh được trên bảng quyền. Trưởng phòng luôn có đủ, chuyên viên dùng khu điện thoại.</summary>
    public static readonly string[] EditableRoles = [AppRoles.Supervisor, AppRoles.Analyst];

    private readonly Dictionary<Guid, (string? Role, IReadOnlySet<string> Perms)> _loaded = [];
    private DateOnly Today => clock.BusinessDate(clock.UtcNow);

    public async Task<IReadOnlySet<string>> EffectiveAsync(Guid userId) => (await LoadAsync(userId)).Perms;

    public async Task<IReadOnlySet<string>> EffectiveAsync(ClaimsPrincipal user) =>
        UserId(user) is { } id ? await EffectiveAsync(id) : new HashSet<string>();

    public async Task<bool> HasAsync(ClaimsPrincipal user, string perm) => (await EffectiveAsync(user)).Contains(perm);

    public async Task<IReadOnlyList<NavMenu.Item>> MenuAsync(ClaimsPrincipal user) =>
        UserId(user) is { } id ? await MenuAsync(id) : [];

    /// <summary>Tên các mục menu người này đang thấy (khối "Xem như người này").</summary>
    public async Task<IReadOnlyList<string>> MenuForAsync(Guid userId) => (await MenuAsync(userId)).Select(i => i.Title).ToList();

    private async Task<IReadOnlyList<NavMenu.Item>> MenuAsync(Guid userId)
    {
        var (role, perms) = await LoadAsync(userId);
        return NavMenu.For(role, perms);
    }

    /// <summary>Quyền đang bật của các vai trò chỉnh được.</summary>
    public async Task<IReadOnlyDictionary<string, IReadOnlySet<string>>> RolePermissionsAsync()
    {
        var on = await (from r in db.Roles
                        join c in db.RoleClaims on r.Id equals c.RoleId
                        where c.ClaimType == Perm.ClaimType
                        select new { r.Name, c.ClaimValue }).ToListAsync();
        return EditableRoles.ToDictionary(r => r, r => (IReadOnlySet<string>)on.Where(x => x.Name == r).Select(x => x.ClaimValue!).ToHashSet());
    }

    /// <summary>Quyền cấp riêng đang có hiệu lực.</summary>
    public Task<List<UserPermission>> ActiveOverridesAsync(Guid? userId = null)
    {
        var today = Today;
        return db.UserPermissions.AsNoTracking().Include(p => p.User)
            .Where(p => (p.ExpiresOn == null || p.ExpiresOn >= today) && (userId == null || p.UserId == userId))
            .OrderByDescending(p => p.Id).ToListAsync();
    }

    public Task<string?> SetRolePermissionAsync(string role, string perm, bool on, string reason) =>
        SetRolePermissionsAsync([new(role, perm, on)], reason);

    /// <summary>Lưu nhiều ô một lần với cùng một lý do. Một ô sai thì không lưu ô nào. Trả câu lỗi, hoặc null.</summary>
    public async Task<string?> SetRolePermissionsAsync(IReadOnlyList<RolePermissionChange> changes, string? reason)
    {
        await EnsureCanManageAsync();
        foreach (var (role, perm, on) in changes)
        {
            if (Perm.Find(perm) is null || !AppRoles.All.Contains(role)) return "Không tìm thấy quyền này.";
            if (role == AppRoles.Rep) return "Chuyên viên bán hàng dùng khu điện thoại, không gán quyền văn phòng.";
            if (role == AppRoles.Admin) return Perm.IsLocked(perm) ? "Không thể bỏ quyền Phân quyền của Trưởng phòng." : "Trưởng phòng luôn có đủ các quyền.";
            if (Perm.IsLocked(perm)) return "Quyền Phân quyền chỉ Trưởng phòng có.";
            if (on && role == AppRoles.Analyst && Perm.IsLocation(perm)) return LocationPerPersonOnly;
        }
        if (string.IsNullOrWhiteSpace(reason)) return "Ghi lý do để người sau hiểu vì sao.";

        foreach (var byRole in changes.GroupBy(c => c.Role))
        {
            var roleId = await db.Roles.Where(r => r.Name == byRole.Key).Select(r => r.Id).SingleAsync();
            var claims = await db.RoleClaims.Where(c => c.RoleId == roleId && c.ClaimType == Perm.ClaimType).ToListAsync();
            Dictionary<string, bool> old = [], now = [];
            foreach (var (_, perm, on) in byRole)
            {
                var claim = claims.FirstOrDefault(c => c.ClaimValue == perm);
                if (on == claim is not null) continue;
                (old[perm], now[perm]) = (!on, on);
                if (claim is not null) db.RoleClaims.Remove(claim);
                else db.RoleClaims.Add(new IdentityRoleClaim<Guid> { RoleId = roleId, ClaimType = Perm.ClaimType, ClaimValue = perm });
            }
            if (now.Count == 0) continue;
            // IdentityRoleClaim không phải IAudited nên ghi nhật ký ở đây, cùng một lần SaveChanges
            db.AuditLogs.Add(new AuditLog
            {
                AtUtc = clock.UtcNow, UserId = audit.UserId, Entity = "RolePermission", Key = byRole.Key, Action = AuditAction.Update,
                OldValues = JsonSerializer.Serialize(old), NewValues = JsonSerializer.Serialize(now), Reason = reason.Trim(),
            });
        }
        await db.SaveChangesAsync();
        _loaded.Clear();
        return null;
    }

    /// <summary>Cấp thêm (true), bớt đi (false) hoặc trả về theo vai trò (null) cho riêng một người.</summary>
    public async Task<string?> SetUserPermissionAsync(Guid userId, string perm, bool? granted, DateOnly? expiresOn, string? reason)
    {
        await EnsureCanManageAsync();
        if (Perm.Find(perm) is null) return "Không tìm thấy quyền này.";
        if (userId == audit.UserId) return "Không tự đổi quyền của chính mình được.";
        var (role, _) = await LoadAsync(userId);
        if (role is null) return "Không tìm thấy người này.";
        if (role == AppRoles.Rep) return "Chuyên viên bán hàng dùng khu điện thoại, không gán quyền văn phòng.";
        if (Perm.IsLocked(perm)) return role == AppRoles.Admin ? "Không thể bỏ quyền Phân quyền của Trưởng phòng." : "Quyền Phân quyền chỉ Trưởng phòng có.";
        if (string.IsNullOrWhiteSpace(reason)) return "Ghi lý do để người sau hiểu vì sao.";
        if (granted is not null && expiresOn < Today) return "Ngày hết hạn phải từ hôm nay trở đi.";
        if (granted is true && Perm.IsLocation(perm) && (expiresOn is null || expiresOn > Today.AddDays(LocationMaxDays)))
            return $"Quyền xem vị trí cần có hạn, tối đa {LocationMaxDays} ngày.";

        audit.Reason = reason.Trim();
        var row = await db.UserPermissions.SingleOrDefaultAsync(p => p.UserId == userId && p.Permission == perm);
        if (granted is null)
        {
            if (row is null) return null;
            db.UserPermissions.Remove(row);
        }
        else
        {
            if (row is null) db.UserPermissions.Add(row = new UserPermission { UserId = userId, Permission = perm });
            (row.Granted, row.ExpiresOn, row.Reason) = (granted.Value, expiresOn, reason.Trim());
            (row.CreatedAtUtc, row.CreatedById) = (clock.UtcNow, audit.UserId!.Value);
        }
        await db.SaveChangesAsync();
        _loaded.Clear();
        return null;
    }

    private async Task EnsureCanManageAsync()
    {
        if (audit.UserId is not { } me || !(await EffectiveAsync(me)).Contains(Perm.RolesManage))
            throw new ForbiddenException("Chỉ Trưởng phòng được phân quyền.");
    }

    private async Task<(string? Role, IReadOnlySet<string> Perms)> LoadAsync(Guid userId)
    {
        if (_loaded.TryGetValue(userId, out var hit)) return hit;

        var role = await (from ur in db.UserRoles join r in db.Roles on ur.RoleId equals r.Id where ur.UserId == userId select new { r.Id, r.Name }).FirstOrDefaultAsync();
        var perms = new HashSet<string>();
        if (role is not null && role.Name != AppRoles.Rep)
        {
            perms.UnionWith(role.Name == AppRoles.Admin
                ? Perm.All.Select(d => d.Key)
                : await db.RoleClaims.Where(c => c.RoleId == role.Id && c.ClaimType == Perm.ClaimType).Select(c => c.ClaimValue!).ToListAsync());
            foreach (var o in await ActiveOverridesAsync(userId))
                if (o.Granted) perms.Add(o.Permission); else perms.Remove(o.Permission);
        }
        return _loaded[userId] = (role?.Name, perms);
    }

    private static Guid? UserId(ClaimsPrincipal user) =>
        Guid.TryParse(user.FindFirstValue(ClaimTypes.NameIdentifier), out var id) ? id : null;
}
