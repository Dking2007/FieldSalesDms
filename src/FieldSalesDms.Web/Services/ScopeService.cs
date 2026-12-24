using System.Security.Claims;
using FieldSalesDms.Web.Data;
using FieldSalesDms.Web.Domain;
using Microsoft.EntityFrameworkCore;

namespace FieldSalesDms.Web.Services;

/// <summary>
/// Một người được thấy dữ liệu nào. BranchIds null nghĩa là mọi phân hiệu.
/// AssignedBranchIds: phân hiệu giao cho Giám sát, chỉ dùng làm bộ lọc mặc định và giới hạn quản lý tài khoản (BR-51), không giới hạn dữ liệu được xem.
/// </summary>
public sealed record UserScope(Guid UserId, string Role, int? BranchId, IReadOnlyList<int>? BranchIds, IReadOnlySet<string> Perms, IReadOnlyList<int>? AssignedBranchIds = null)
{
    public bool AllBranches => BranchIds is null;

    /// <summary>Phân hiệu chọn sẵn trên các bộ lọc khi người dùng chưa chọn: Giám sát được giao đúng một phân hiệu (BR-51).</summary>
    public int? DefaultBranchId => Role == AppRoles.Supervisor && AssignedBranchIds is { Count: 1 } one ? one[0] : null;

    /// <summary>Phân hiệu người này quản lý tài khoản được: Giám sát theo phân hiệu được giao (BR-51, BR-58), null là cả phòng.</summary>
    public IReadOnlyList<int>? ManagedBranchIds => Role == AppRoles.Supervisor ? AssignedBranchIds is { Count: > 0 } own ? own : null : BranchIds;
    public bool IsRep => Role == AppRoles.Rep;
    public bool Can(string perm) => Perms.Contains(perm);
    public bool IsSystem => Role == SystemRole;

    public const string SystemRole = "System";

    /// <summary>
    /// Phạm vi của job đêm (không có người đăng nhập): thấy mọi phân hiệu, không có quyền thao tác nào.
    /// Chỉ dùng trong Jobs/ và service do job gọi; trang và API luôn lấy CurrentAsync.
    /// </summary>
    public static readonly UserScope System = new(Guid.Empty, SystemRole, null, null, new HashSet<string>());
    public bool CanEditCatalog => Can(Perm.CatalogEdit);

    /// <summary>Thu hẹp theo bộ lọc phân hiệu người dùng chọn trên màn (null = giữ nguyên); phân hiệu ngoài phạm vi thì không thấy gì.</summary>
    public UserScope OnlyBranch(int? branchId) => branchId is not { } b ? this
        : this with { BranchIds = BranchIds is null || BranchIds.Contains(b) ? [b] : [] };

    public void Require(string perm, string message)
    {
        if (!Can(perm)) throw new ForbiddenException(message);
    }

    public void EnsureCanEditCatalog() => Require(Perm.CatalogEdit, "Bạn chỉ được xem danh mục.");
}

/// <summary>
/// Cửa duy nhất đọc dữ liệu nghiệp vụ (BR-50..53). Trả IQueryable đã lọc để điều kiện phạm vi nằm trong câu SQL.
/// Quyền (làm được việc gì) xem PermissionService; phạm vi (thấy dữ liệu nào) ở đây.
/// </summary>
public class ScopeService(AppDbContext db, IHttpContextAccessor http, PermissionService perms)
{
    private UserScope? _current;

    public async Task<UserScope> CurrentAsync()
    {
        if (_current is not null) return _current;
        var id = http.HttpContext?.User.FindFirstValue(ClaimTypes.NameIdentifier);
        return _current = Guid.TryParse(id, out var userId)
            ? await ForUserAsync(userId)
            : throw new ForbiddenException("Cần đăng nhập để xem dữ liệu.");
    }

    public async Task<UserScope> ForUserAsync(Guid userId)
    {
        var role = await (from ur in db.UserRoles join r in db.Roles on ur.RoleId equals r.Id where ur.UserId == userId select r.Name).FirstOrDefaultAsync()
            ?? throw new ForbiddenException("Không tìm thấy người dùng này.");
        var branchId = await db.Users.Where(u => u.Id == userId).Select(u => u.BranchId).SingleAsync();
        // Giám sát thấy cả phòng; phân hiệu được giao chỉ là bộ lọc chọn sẵn (BR-51)
        IReadOnlyList<int>? branches = role == AppRoles.Rep ? branchId is { } b ? [b] : [] : null;
        IReadOnlyList<int>? assigned = role == AppRoles.Supervisor
            ? await db.SupervisorBranches.Where(x => x.UserId == userId).OrderBy(x => x.BranchId).Select(x => x.BranchId).ToListAsync()
            : null;
        return new(userId, role, branchId, branches, await perms.EffectiveAsync(userId), assigned);
    }

    public IQueryable<Branch> Branches(UserScope s) =>
        s.BranchIds is null ? db.Branches : db.Branches.Where(b => s.BranchIds.Contains(b.Id));

    /// <summary>Phân hiệu người này quản lý tài khoản được (BR-51, BR-58): Giám sát được giao phân hiệu chỉ trong các phân hiệu đó.</summary>
    public IQueryable<Branch> ManagedBranches(UserScope s) =>
        s.ManagedBranchIds is { } own ? db.Branches.Where(b => own.Contains(b.Id)) : Branches(s);

    /// <summary>Chuyên viên chỉ thấy chính mình (BR-216); Giám sát, Trưởng phòng, Tổng hợp thấy cả phòng (BR-51).</summary>
    public IQueryable<AppUser> Users(UserScope s) =>
        s.IsRep ? db.Users.Where(u => u.Id == s.UserId)
        : s.BranchIds is null ? db.Users
        : db.Users.Where(u => u.BranchId != null && s.BranchIds.Contains(u.BranchId.Value));

    /// <summary>Chuyên viên còn làm việc, trong số những người được thấy.</summary>
    public IQueryable<AppUser> Reps(UserScope s) => Users(s).Where(u => u.Status != AccountStatus.Left && u.Status != AccountStatus.Locked
        && db.UserRoles.Any(ur => ur.UserId == u.Id && db.Roles.Any(r => r.Id == ur.RoleId && r.Name == AppRoles.Rep)));

    /// <summary>Xã thuộc khu vực của phân hiệu mình; xã chưa vào khu vực nào thì theo tỉnh của phân hiệu.</summary>
    public IQueryable<Commune> Communes(UserScope s) => s.BranchIds is null ? db.Communes
        : db.Communes.Where(c => db.SalesAreaCommunes.Any(x => x.CommuneId == c.Id && x.SalesArea.IsActive && s.BranchIds.Contains(x.SalesArea.BranchId))
            || (!db.SalesAreaCommunes.Any(x => x.CommuneId == c.Id && x.SalesArea.IsActive) && db.Branches.Any(b => s.BranchIds.Contains(b.Id) && b.ProvinceId == c.ProvinceId)));

    /// <summary>Điểm bán chưa bị gộp. Chuyên viên: điểm mình phụ trách (BR-50); người có BranchIds: điểm ở các xã của các phân hiệu đó.</summary>
    public IQueryable<Outlet> Outlets(UserScope s)
    {
        var q = db.Outlets.Where(o => o.MergedIntoId == null);
        if (s.IsRep) return q.Where(o => o.AssignedRepId == s.UserId);
        return s.BranchIds is null ? q : q.Where(o => Communes(s).Any(c => c.Id == o.CommuneId));
    }

    /// <summary>Chuyên viên chỉ thấy nhà phân phối đang hoạt động của phân hiệu mình, để chọn khi lập phiếu nhận (BR-187).</summary>
    public IQueryable<Distributor> Distributors(UserScope s) =>
        s.IsRep ? db.Distributors.Where(d => d.Status == DistributorStatus.Active && d.BranchId == s.BranchId)
        : s.BranchIds is null ? db.Distributors
        : db.Distributors.Where(d => s.BranchIds.Contains(d.BranchId));

    /// <summary>Chuyên viên chỉ thấy khu vực mình đang phụ trách (BR-181).</summary>
    public IQueryable<SalesArea> SalesAreas(UserScope s) =>
        s.IsRep ? db.SalesAreas.Where(a => a.Assignments.Any(x => x.RepId == s.UserId && x.ToDate == null))
        : s.BranchIds is null ? db.SalesAreas
        : db.SalesAreas.Where(a => s.BranchIds.Contains(a.BranchId));

    public IQueryable<T> ByRep<T>(UserScope s, IQueryable<T> q) where T : class, IRepOwned =>
        s.IsRep ? q.Where(x => x.RepId == s.UserId)
        : s.BranchIds is null ? q
        : q.Where(x => db.Users.Any(u => u.Id == x.RepId && u.BranchId != null && s.BranchIds.Contains(u.BranchId.Value)));

    public bool CanSeeBranch(UserScope s, int branchId) => s.BranchIds is null || s.BranchIds.Contains(branchId);

    /// <summary>Người này được thấy chứng từ của chuyên viên repId không: chuyên viên chỉ chính mình, vai trò văn phòng cả phòng (BR-50..54).</summary>
    public Task<bool> CanSeeRepAsync(UserScope s, Guid repId) => Users(s).AnyAsync(u => u.Id == repId);
}
