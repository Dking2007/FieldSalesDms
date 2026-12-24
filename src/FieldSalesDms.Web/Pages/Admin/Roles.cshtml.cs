using FieldSalesDms.Web.Data;
using FieldSalesDms.Web.Domain;
using FieldSalesDms.Web.Services;
using FieldSalesDms.Web.Services.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;

namespace FieldSalesDms.Web.Pages.Admin;

/// <summary>Phân quyền (BR-213): bật tắt từng việc cho vai trò, cấp riêng từng người, xem menu như một người.</summary>
[HasPermission(Perm.RolesManage)]
public class RolesModel(PermissionService perms, AppDbContext db) : PageModel
{
    public record Person(Guid Id, string Name, string Role);

    /// <summary>Một dòng của bảng là một việc; ô là "vai trò:quyền".</summary>
    public static readonly IReadOnlyList<Perm.Def> Rows = Perm.All.Where(d => !Perm.IsLocked(d.Key)).ToList();

    public IReadOnlyDictionary<string, IReadOnlySet<string>> On { get; private set; } = new Dictionary<string, IReadOnlySet<string>>();
    public List<UserPermission> Overrides { get; private set; } = [];
    public List<Person> People { get; private set; } = [];
    public string? RoleError { get; private set; }
    public string? UserError { get; private set; }

    [BindProperty] public Guid UserId { get; set; }
    [BindProperty] public string PermKey { get; set; } = "";
    [BindProperty] public bool Granted { get; set; } = true;
    [BindProperty] public DateOnly? ExpiresOn { get; set; }
    [BindProperty] public string? Reason { get; set; }

    public Task OnGetAsync() => LoadAsync();

    public async Task<IActionResult> OnPostRolesAsync([FromForm(Name = "on")] string[] ticked)
    {
        var now = await perms.RolePermissionsAsync();
        var changes = (from role in PermissionService.EditableRoles
                       from d in Rows
                       where !(role == AppRoles.Analyst && Perm.IsLocation(d.Key))
                       let want = ticked.Contains(role + ":" + d.Key)
                       where want != now[role].Contains(d.Key)
                       select new RolePermissionChange(role, d.Key, want)).ToList();
        RoleError = changes.Count == 0 ? "Chưa đổi ô nào." : await perms.SetRolePermissionsAsync(changes, Reason);
        if (RoleError is null) return Done($"Đã lưu {changes.Count} thay đổi, áp dụng từ lần bấm sau của mỗi người.");
        await LoadAsync();
        // Giữ các ô người dùng vừa bấm để sửa tiếp
        On = PermissionService.EditableRoles.ToDictionary(r => r, r => (IReadOnlySet<string>)ticked.Where(x => x.StartsWith(r + ":")).Select(x => x[(r.Length + 1)..]).ToHashSet());
        return Page();
    }

    public async Task<IActionResult> OnPostGrantAsync()
    {
        UserError = await perms.SetUserPermissionAsync(UserId, PermKey, Granted, ExpiresOn, Reason);
        if (UserError is null) return Done(Granted ? "Đã cấp riêng, áp dụng ngay." : "Đã bớt quyền, áp dụng ngay.");
        await LoadAsync();
        return Page();
    }

    public async Task<IActionResult> OnPostClearAsync()
    {
        UserError = await perms.SetUserPermissionAsync(UserId, PermKey, null, null, "Bỏ quyền cấp riêng");
        if (UserError is null) return Done("Đã bỏ quyền cấp riêng.");
        await LoadAsync();
        return Page();
    }

    public async Task<IActionResult> OnGetPreviewAsync(Guid userId) => Partial("_MenuPreview", await perms.MenuForAsync(userId));

    private RedirectToPageResult Done(string message)
    {
        TempData["Ok"] = message;
        return RedirectToPage();
    }

    private async Task LoadAsync()
    {
        On = await perms.RolePermissionsAsync();
        Overrides = await perms.ActiveOverridesAsync();
        People = await (from u in db.Users
                        join ur in db.UserRoles on u.Id equals ur.UserId
                        join r in db.Roles on ur.RoleId equals r.Id
                        where PermissionService.EditableRoles.Contains(r.Name!) && u.Status != AccountStatus.Locked
                        orderby u.FullName
                        select new Person(u.Id, u.FullName, r.Name!)).ToListAsync();
    }
}
