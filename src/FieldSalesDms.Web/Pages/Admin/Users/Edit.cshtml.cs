using FieldSalesDms.Web.Domain;
using FieldSalesDms.Web.Services;
using FieldSalesDms.Web.Services.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;

namespace FieldSalesDms.Web.Pages.Admin.Users;

/// <summary>Thêm và sửa một tài khoản. Mật khẩu tạm chỉ hiện ngay sau khi cấp, tải lại trang là mất.</summary>
[HasPermission(Perm.UsersManage)]
public class EditModel(UserAdminService users, SalesAreaService areas, ScopeService scope, SessionService sessions, IClock clock) : PageModel
{
    [BindProperty] public UserInput? Input { get; set; }
    public UserScope Me { get; private set; } = null!;
    public AppUser? Account { get; private set; }
    public string AccountRole { get; private set; } = "";
    public AccountHandover? Handover { get; private set; }
    public string? TempPassword { get; private set; }
    public string? ActionError { get; private set; }
    public List<Branch> Branches { get; private set; } = [];
    public List<SalesArea> FreeAreas { get; private set; } = [];
    public bool IsMe => Account?.Id == Me.UserId;
    /// <summary>Máy đang đăng nhập của tài khoản (BR-203).</summary>
    public List<SessionRow> Sessions { get; private set; } = [];
    public DateTime Local(DateTime utc) => clock.ToLocal(utc);

    public async Task<IActionResult> OnGetAsync(Guid? id) => await LoadAsync(id, fill: true) ? Page() : Forbid();

    public async Task<IActionResult> OnPostAsync(Guid? id)
    {
        var s = await scope.CurrentAsync();
        if (ModelState.IsValid && id is null)
        {
            var r = await users.CreateAsync(s, Input!);
            if (this.Check(r))
            {
                (id, TempPassword) = (r.Value!.Id, r.Value.TempPassword);
                ModelState.Clear();
                await LoadAsync(id, fill: true);
                return Page();
            }
        }
        else if (ModelState.IsValid && this.Check(await users.UpdateAsync(s, id!.Value, Input!)))
            return this.Saved("Đã lưu tài khoản.", null, new { id });
        return await LoadAsync(id, fill: false) ? Page() : Forbid();
    }

    public async Task<IActionResult> OnPostResetAsync(Guid id)
    {
        var r = await users.ResetPasswordAsync(await scope.CurrentAsync(), id);
        (TempPassword, ActionError) = (r.Value, r.Error);
        return await LoadAsync(id, fill: true) ? Page() : Forbid();
    }

    public async Task<IActionResult> OnPostLockAsync(Guid id, string? reason) =>
        await DoneAsync(id, await users.LockAsync(await scope.CurrentAsync(), id, reason), "Đã tạm khóa và đăng xuất trên mọi máy.");

    public async Task<IActionResult> OnPostUnlockAsync(Guid id) => await DoneAsync(id, await users.UnlockAsync(await scope.CurrentAsync(), id), "Đã mở khóa.");

    public async Task<IActionResult> OnPostSignOutAsync(Guid id) =>
        await DoneAsync(id, await users.SignOutEverywhereAsync(await scope.CurrentAsync(), id), "Đã đăng xuất trên mọi máy.");

    public async Task<IActionResult> OnPostRevokeAsync(Guid id, Guid sessionId) =>
        await sessions.RevokeAsync(await scope.CurrentAsync(), sessionId) ? this.Saved("Đã đăng xuất máy đó.", null, new { id }) : NotFound();

    private async Task<IActionResult> DoneAsync(Guid id, string? error, string ok)
    {
        if (error is null) return this.Saved(ok, null, new { id });
        ActionError = error;
        return await LoadAsync(id, fill: true) ? Page() : Forbid();
    }

    private async Task<bool> LoadAsync(Guid? id, bool fill)
    {
        Me = await scope.CurrentAsync();
        Branches = await scope.ManagedBranches(Me).OrderBy(b => b.Name).ToListAsync();
        int[] supervises = [];
        if (id is null)
            FreeAreas = Me.Can(Perm.AreasAssign) ? (await areas.ListAsync(Me)).Where(a => a.IsActive && !a.Assignments.Any(x => x.Role == AreaRole.Primary && x.ToDate == null)).ToList() : [];
        else
        {
            if (await users.FindAsync(Me, id.Value) is not { } found) return false;
            (Account, AccountRole, supervises, Handover) = found;
            Sessions = await sessions.ListAsync(Me, id.Value, SessionService.CurrentKey(HttpContext)) ?? [];
        }
        if (fill) Input = Account is null
            ? new(null, null, AppRoles.Rep, Branches.Count == 1 ? Branches[0].Id : null, null, clock.BusinessDate(clock.UtcNow), null)
            : new(Account.FullName, Account.UserName, AccountRole, Account.BranchId, null, Account.StartDate, supervises);
        return true;
    }
}
