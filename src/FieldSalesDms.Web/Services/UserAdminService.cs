using System.Security.Cryptography;
using System.Text.Json;
using System.Text.RegularExpressions;
using FieldSalesDms.Web.Data;
using FieldSalesDms.Web.Domain;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace FieldSalesDms.Web.Services;

public record UserRow(Guid Id, string FullName, string Phone, string Role, string Branches, AccountStatus Status, DateTime? LastSeenAtUtc);

/// <summary>Null ở Role và SupervisorBranchIds nghĩa là giữ như cũ. SalesAreaId chỉ dùng lúc tạo.</summary>
public record UserInput(string? FullName, string? Phone, string? Role, int? BranchId, int? SalesAreaId, DateOnly? StartDate, int[]? SupervisorBranchIds);

/// <summary>TempPassword null khi nạp hàng loạt: cấp mật khẩu lúc bàn giao.</summary>
public record CreatedUser(Guid Id, string? TempPassword);

/// <summary>Tài khoản người dùng (BR-58, BR-203, BR-209). Trưởng phòng quản lý mọi người; người khác không đụng được tài khoản Trưởng phòng.</summary>
public partial class UserAdminService(AppDbContext db, UserManager<AppUser> users, ScopeService scope, SalesAreaService areas, IAuditContext audit, IClock clock)
{
    private const string Letters = "abcdefghjkmnpqrstuvwxyz23456789"; // bỏ 0, o, 1, l, i vì dễ đọc nhầm

    /// <summary>Các bước của buổi bàn giao (BR-209), đúng thứ tự làm.</summary>
    public static readonly string[] HandoverSteps =
    [
        "Cài ứng dụng kết nối, đưa máy vào mạng nội bộ, đặt tên máy",
        "Mở trang, thêm ra màn hình chính, cho phép vị trí và camera",
        "Chuyên viên đăng nhập bằng mật khẩu tạm và tự gõ mật khẩu mới",
        "Đọc phần giải thích về vị trí và ký văn bản",
        "Lập thử một phiếu ở chế độ tập, rồi xóa",
    ];

    [GeneratedRegex(@"^rep-\d{2}$")]
    private static partial Regex DeviceName();

    public static string NewTempPassword() => RandomNumberGenerator.GetString(Letters, 10);

    /// <summary>Những tài khoản người này được quản lý. Giám sát được giao phân hiệu: chỉ chuyên viên và Giám sát nằm gọn trong phân hiệu được giao (BR-51 giữ giới hạn này cho quản lý tài khoản).</summary>
    private IQueryable<AppUser> Manageable(UserScope s)
    {
        s.Require(Perm.UsersManage, "Bạn không có quyền quản lý tài khoản.");
        if (s.Role == AppRoles.Admin) return db.Users;
        var q = db.Users.Where(u => !db.UserRoles.Any(ur => ur.UserId == u.Id && db.Roles.Any(r => r.Id == ur.RoleId && r.Name == AppRoles.Admin)));
        var own = s.ManagedBranchIds;
        return own is null ? q : q.Where(u => (u.BranchId != null && own.Contains(u.BranchId.Value))
            || (db.SupervisorBranches.Any(x => x.UserId == u.Id) && !db.SupervisorBranches.Any(x => x.UserId == u.Id && !own.Contains(x.BranchId))));
    }

    private static string NotYours(UserScope s) => s.ManagedBranchIds is null ? "Bạn không quản lý được tài khoản này." : "Người này không thuộc phân hiệu bạn phụ trách.";

    /// <summary>Vai trò người này được cấp. Tổng hợp xem cả phòng nên Giám sát theo phân hiệu không tạo được, để không tự mở rộng phạm vi.</summary>
    public static string[] RolesFor(UserScope s) =>
        s.Role == AppRoles.Admin ? AppRoles.All : s.ManagedBranchIds is null ? [AppRoles.Rep, AppRoles.Supervisor, AppRoles.Analyst] : [AppRoles.Rep, AppRoles.Supervisor];

    // shortcut: đọc hết người dùng rồi lọc trong bộ nhớ, đủ cho vài trăm người; nhiều hơn thì thêm cột SearchText
    public async Task<PagedList<UserRow>> ListAsync(UserScope s, string? q, int page, int pageSize = 25)
    {
        var roles = await (from ur in db.UserRoles join r in db.Roles on ur.RoleId equals r.Id select new { ur.UserId, r.Name }).ToDictionaryAsync(x => x.UserId, x => x.Name!);
        var supervised = (await (from x in db.SupervisorBranches join b in db.Branches on x.BranchId equals b.Id orderby b.Name select new { x.UserId, b.Name }).ToListAsync()).ToLookup(x => x.UserId, x => x.Name);
        var tokens = TextSearch.Tokens(q);
        var digits = new string((q ?? "").Where(char.IsAsciiDigit).ToArray());
        var rows = (await Manageable(s).AsNoTracking().Include(u => u.Branch).OrderBy(u => u.FullName).ToListAsync())
            .Where(u => tokens.All(TextSearch.Fold(u.FullName).Contains) || (digits.Length >= 3 && u.UserName!.Contains(digits)))
            .Select(u => new UserRow(u.Id, u.FullName, u.UserName!, roles.GetValueOrDefault(u.Id, ""),
                u.Branch?.Name ?? (supervised[u.Id].Any() ? string.Join(", ", supervised[u.Id]) : roles.GetValueOrDefault(u.Id) == AppRoles.Rep ? "" : "Toàn phòng"), u.Status, u.LastSeenAtUtc))
            .ToList();
        page = Math.Clamp(page, 1, Math.Max(1, (rows.Count + pageSize - 1) / pageSize));
        return new(rows.Skip((page - 1) * pageSize).Take(pageSize).ToList(), rows.Count, page, pageSize);
    }

    /// <summary>Tài khoản cùng vai trò, phân hiệu phụ trách và lần bàn giao gần nhất; null khi không được quản lý.</summary>
    public async Task<(AppUser User, string Role, int[] Supervises, AccountHandover? Handover)?> FindAsync(UserScope s, Guid id)
    {
        var u = await Manageable(s).AsNoTracking().Include(x => x.Branch).SingleOrDefaultAsync(x => x.Id == id);
        return u is null ? null : (u, await RoleAsync(id), await SupervisesAsync(id),
            await db.AccountHandovers.AsNoTracking().Include(h => h.HandedOverBy).Where(h => h.UserId == id).OrderByDescending(h => h.Id).FirstOrDefaultAsync());
    }

    public async Task<ServiceResult<CreatedUser>> CreateAsync(UserScope s, UserInput input, bool withPassword = true)
    {
        s.Require(Perm.UsersManage, "Bạn không có quyền quản lý tài khoản.");
        var role = input.Role ?? "";
        var errors = await ValidateAsync(s, null, input, role);
        if (errors.Count > 0) return ServiceResult<CreatedUser>.Fail(errors);

        var temp = withPassword ? NewTempPassword() : null;
        var phone = PhoneNumber.Normalize(input.Phone)!;
        var user = new AppUser
        {
            UserName = phone, PhoneNumber = phone, FullName = input.FullName!.Trim(), StartDate = input.StartDate, CreatedAtUtc = clock.UtcNow,
            BranchId = role == AppRoles.Rep ? input.BranchId : null, Status = role == AppRoles.Rep ? AccountStatus.PendingHandover : AccountStatus.Active,
        };
        // Nạp từ file thì đã có giao dịch của cả lô, hỏng thì nơi gọi bỏ cả lô
        await using var tx = db.Database.CurrentTransaction is null ? await db.Database.BeginTransactionAsync() : null;
        if (Error(temp is null ? await users.CreateAsync(user) : await users.CreateAsync(user, temp)) is { } failed) return ServiceResult<CreatedUser>.Fail(failed);
        await users.AddToRoleAsync(user, role);
        if (role == AppRoles.Supervisor)
            db.SupervisorBranches.AddRange(WantedBranches(s, input).Select(b => new SupervisorBranch { UserId = user.Id, BranchId = b }));
        await db.SaveChangesAsync();
        await LogAsync(user, AuditAction.Insert, null, "Tạo tài khoản");
        await db.SaveChangesAsync();

        if (role == AppRoles.Rep && input.SalesAreaId is { } area
            && await areas.AssignAsync(s, area, user.Id, AreaRole.Primary, input.StartDate ?? clock.BusinessDate(clock.UtcNow)) is { } assignError)
        {
            if (tx is not null) await tx.RollbackAsync();
            db.ChangeTracker.Clear();
            return ServiceResult<CreatedUser>.Fail("SalesAreaId", assignError);
        }
        if (tx is not null) await tx.CommitAsync();
        return ServiceResult<CreatedUser>.Success(new(user.Id, temp));
    }

    public async Task<ServiceResult<Guid>> UpdateAsync(UserScope s, Guid id, UserInput input)
    {
        var user = await Manageable(s).SingleOrDefaultAsync(u => u.Id == id);
        if (user is null) return ServiceResult<Guid>.Fail(NotYours(s));
        var (oldRole, oldBranches) = (await RoleAsync(id), await SupervisesAsync(id));
        var role = input.Role ?? oldRole;
        var branches = role != AppRoles.Supervisor ? []
            : role != oldRole ? WantedBranches(s, input)
            : input.SupervisorBranchIds is null ? oldBranches : Chosen(input);
        var today = clock.BusinessDate(clock.UtcNow);

        var errors = await ValidateAsync(s, user, input, role);
        var branchId = role == AppRoles.Rep ? input.BranchId : null;
        var moved = role != oldRole || branchId != user.BranchId;
        if (id == s.UserId && (moved || !branches.Order().SequenceEqual(oldBranches.Order())))
            errors[""] = "Bạn không tự đổi phạm vi của mình được.";
        else if (moved && await db.SalesAreaAssignments.Where(a => a.RepId == id && (a.ToDate == null || a.ToDate >= today)).Select(a => a.SalesArea.Name).FirstOrDefaultAsync() is { } area)
            errors[role == oldRole ? "BranchId" : "Role"] = $"Người này đang phụ trách {area}. Bàn giao khu vực trước.";
        else if (s.Role != AppRoles.Admin && oldRole == AppRoles.Supervisor && role == oldRole && !branches.Order().SequenceEqual(oldBranches.Order()))
            errors["SupervisorBranchIds"] = "Chỉ Trưởng phòng đổi được phân hiệu phụ trách.";
        if (errors.Count > 0) return ServiceResult<Guid>.Fail(errors);

        var before = await SnapshotAsync(user);
        await using var tx = await db.Database.BeginTransactionAsync();
        var phone = PhoneNumber.Normalize(input.Phone)!;
        (user.FullName, user.StartDate, user.BranchId, user.Branch) = (input.FullName!.Trim(), input.StartDate, branchId, null);
        if (role != oldRole)
        {
            user.Status = role == AppRoles.Rep ? AccountStatus.PendingHandover : AccountStatus.Active;
            await users.RemoveFromRoleAsync(user, oldRole);
            await users.AddToRoleAsync(user, role);
        }
        if (phone != user.UserName) (user.UserName, user.PhoneNumber) = (phone, phone);
        if (Error(await users.UpdateAsync(user)) is { } failed) return ServiceResult<Guid>.Fail(failed);
        // Phiên đang mở giữ vai trò cũ trong cookie nên phải đăng nhập lại
        if (role != oldRole)
        {
            await users.UpdateSecurityStampAsync(user);
            await SessionService.RevokeAllQuietlyAsync(db, id, s.UserId, clock.UtcNow);
        }
        db.SupervisorBranches.RemoveRange(await db.SupervisorBranches.Where(x => x.UserId == id && !branches.Contains(x.BranchId)).ToListAsync());
        db.SupervisorBranches.AddRange(branches.Except(oldBranches).Select(b => new SupervisorBranch { UserId = id, BranchId = b }));
        await db.SaveChangesAsync();
        await LogAsync(user, AuditAction.Update, before, audit.Reason);
        await db.SaveChangesAsync();
        await tx.CommitAsync();
        return ServiceResult<Guid>.Success(id);
    }

    /// <summary>Cấp mật khẩu tạm, đăng xuất mọi máy (BR-203). Mật khẩu chỉ trả về một lần ở đây, không lưu ở đâu khác.</summary>
    public async Task<ServiceResult<string>> ResetPasswordAsync(UserScope s, Guid id)
    {
        if (id == s.UserId) return ServiceResult<string>.Fail("Đổi mật khẩu của mình ở mục Đổi mật khẩu.");
        var temp = NewTempPassword();
        var error = await ChangeAsync(s, id, "Cấp mật khẩu tạm", u =>
        {
            (u.PasswordHash, u.MustChangePassword, u.AccessFailedCount, u.LockoutEnd) = (users.PasswordHasher.HashPassword(u, temp), true, 0, null);
            return null;
        });
        return error is null ? ServiceResult<string>.Success(temp) : ServiceResult<string>.Fail(error);
    }

    public Task<string?> LockAsync(UserScope s, Guid id, string? reason) => ChangeAsync(s, id, reason?.Trim(), u =>
    {
        if (id == s.UserId) return "Bạn không tự khóa tài khoản của mình được.";
        if (string.IsNullOrWhiteSpace(reason)) return "Ghi lý do khóa, ví dụ: mất điện thoại.";
        if (u.Status is AccountStatus.Locked or AccountStatus.Left) return "Tài khoản này đã khóa rồi.";
        u.Status = AccountStatus.Locked;
        return null;
    });

    public async Task<string?> UnlockAsync(UserScope s, Guid id)
    {
        var ready = await RoleAsync(id) != AppRoles.Rep || await db.AccountHandovers.AnyAsync(h => h.UserId == id);
        return await ChangeAsync(s, id, "Mở khóa", u =>
        {
            if (u.Status != AccountStatus.Locked) return "Tài khoản này không bị khóa.";
            u.Status = ready ? AccountStatus.Active : AccountStatus.PendingHandover;
            return null;
        });
    }

    public Task<string?> SignOutEverywhereAsync(UserScope s, Guid id) => ChangeAsync(s, id, "Đăng xuất mọi máy", _ => null);

    /// <summary>Xong buổi bàn giao thì chuyên viên lập được phiếu thật. Người đã dùng mà đổi máy thì bàn giao lại, giữ nguyên trạng thái.</summary>
    public async Task<string?> CompleteHandoverAsync(UserScope s, Guid id, string? deviceName, IReadOnlyCollection<int> doneSteps)
    {
        var user = await Manageable(s).SingleOrDefaultAsync(u => u.Id == id);
        if (user is null) return NotYours(s);
        if (await RoleAsync(id) != AppRoles.Rep) return "Chỉ bàn giao máy cho chuyên viên.";
        if (user.Status is not (AccountStatus.PendingHandover or AccountStatus.Active)) return "Tài khoản này đang khóa.";
        var device = deviceName?.Trim().ToLowerInvariant() ?? "";
        if (!DeviceName().IsMatch(device)) return "Tên máy dạng rep-01, rep-02…";
        var missing = HandoverSteps.Where((_, i) => !doneSteps.Contains(i)).ToList();
        if (missing.Count > 0) return "Còn bước chưa làm: " + string.Join("; ", missing) + ".";
        if (user.MustChangePassword) return "Chuyên viên chưa tự đặt mật khẩu mới.";

        var before = await SnapshotAsync(user);
        user.Status = AccountStatus.Active;
        db.AccountHandovers.Add(new AccountHandover { UserId = id, HandedOverById = s.UserId, CompletedAtUtc = clock.UtcNow, DeviceName = device });
        await LogAsync(user, AuditAction.Update, before, "Bàn giao máy " + device);
        await db.SaveChangesAsync();
        return null;
    }

    /// <summary>Đổi một tài khoản, ghi nhật ký và đăng xuất mọi máy trong cùng một lần lưu.</summary>
    private async Task<string?> ChangeAsync(UserScope s, Guid id, string? reason, Func<AppUser, string?> change)
    {
        var user = await Manageable(s).SingleOrDefaultAsync(u => u.Id == id);
        if (user is null) return NotYours(s);
        var before = await SnapshotAsync(user);
        if (change(user) is { } error) return error;
        await LogAsync(user, AuditAction.Update, before, reason);
        await SessionService.RevokeAllQuietlyAsync(db, id, s.UserId, clock.UtcNow); // máy trong danh sách cũng hết hiệu lực (BR-203)
        return Error(await users.UpdateSecurityStampAsync(user));
    }

    private async Task<Dictionary<string, string>> ValidateAsync(UserScope s, AppUser? target, UserInput input, string role)
    {
        var errors = new Dictionary<string, string>();
        var targetId = target?.Id;
        if (input.FullName?.Trim().Length is not (> 0 and <= 100)) errors["FullName"] = "Nhập họ tên, tối đa 100 ký tự.";
        var phone = PhoneNumber.Normalize(input.Phone);
        if (phone is null) errors["Phone"] = "Số điện thoại gồm 10 số, bắt đầu bằng 0.";
        else if (await db.Users.AnyAsync(u => u.UserName == phone && u.Id != targetId)) errors["Phone"] = "Số điện thoại này đã có tài khoản.";
        if (targetId == s.UserId && input.Role is null) { }
        else if (role == AppRoles.Admin && s.Role != AppRoles.Admin) errors["Role"] = "Bạn không tạo được tài khoản Trưởng phòng.";
        else if (!AppRoles.All.Contains(role)) errors["Role"] = "Chọn vai trò.";
        else if (!RolesFor(s).Contains(role)) errors["Role"] = "Bộ phận tổng hợp xem cả phòng, nhờ Trưởng phòng tạo giúp.";
        if (role == AppRoles.Rep)
        {
            if (input.BranchId is not { } b) errors["BranchId"] = "Chuyên viên cần thuộc một phân hiệu.";
            else if (!await scope.ManagedBranches(s).AnyAsync(x => x.Id == b)) errors["BranchId"] = "Chọn phân hiệu bạn phụ trách.";
        }
        if (role == AppRoles.Supervisor && s.Role == AppRoles.Admin && WantedBranches(s, input) is { Length: > 0 } ids && await db.Branches.CountAsync(x => ids.Contains(x.Id)) != ids.Length)
            errors["SupervisorBranchIds"] = "Có phân hiệu không còn trong danh mục. Tải lại trang rồi chọn lại.";
        return errors;
    }

    /// <summary>Phạm vi của một Giám sát mới: Trưởng phòng chọn tùy ý, người khác thì nhận đúng phạm vi của người tạo (BR-51).</summary>
    private static int[] WantedBranches(UserScope s, UserInput input) => s.Role == AppRoles.Admin ? Chosen(input) : [.. s.ManagedBranchIds ?? []];

    /// <summary>Form gửi kèm số 0 để phân biệt "không tích ô nào" với "không có danh sách".</summary>
    private static int[] Chosen(UserInput input) => (input.SupervisorBranchIds ?? []).Where(x => x != 0).Distinct().ToArray();

    private async Task<string> RoleAsync(Guid id) =>
        await (from ur in db.UserRoles join r in db.Roles on ur.RoleId equals r.Id where ur.UserId == id select r.Name).FirstOrDefaultAsync() ?? "";

    private Task<int[]> SupervisesAsync(Guid id) => db.SupervisorBranches.Where(x => x.UserId == id).Select(x => x.BranchId).ToArrayAsync();

    private async Task<Dictionary<string, object?>> SnapshotAsync(AppUser u)
    {
        var ids = await SupervisesAsync(u.Id);
        return new()
        {
            ["FullName"] = u.FullName, ["PhoneNumber"] = u.PhoneNumber, ["UserRole"] = await RoleAsync(u.Id), ["Status"] = u.Status.ToString(),
            ["Branches"] = string.Join(", ", await db.Branches.Where(b => b.Id == u.BranchId || ids.Contains(b.Id)).OrderBy(b => b.Name).Select(b => b.Name).ToListAsync()),
        };
    }

    /// <summary>AppUser không phải IAudited: tự chọn cột để mật khẩu và mã phiên không bao giờ vào nhật ký.</summary>
    private async Task LogAsync(AppUser user, AuditAction action, Dictionary<string, object?>? before, string? reason)
    {
        var now = await SnapshotAsync(user);
        if (before is not null)
        {
            now = now.Where(x => !Equals(x.Value, before[x.Key])).ToDictionary();
            before = before.Where(x => now.ContainsKey(x.Key)).ToDictionary();
            if (now.Count == 0 && reason is null) return;
        }
        db.AuditLogs.Add(new AuditLog
        {
            AtUtc = clock.UtcNow, UserId = audit.UserId, Entity = nameof(AppUser), Key = user.Id.ToString(), Action = action, Reason = reason,
            OldValues = before is null ? null : JsonSerializer.Serialize(before), NewValues = JsonSerializer.Serialize(now),
        });
    }

    private static string? Error(IdentityResult r) => r.Succeeded ? null : string.Join(" ", r.Errors.Select(e => e.Description));
}
