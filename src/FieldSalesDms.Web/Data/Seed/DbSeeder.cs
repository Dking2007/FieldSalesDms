using FieldSalesDms.Web.Domain;
using FieldSalesDms.Web.Services;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace FieldSalesDms.Web.Data.Seed;

/// <summary>
/// Khởi tạo khi chạy: migrate, 4 vai trò, cấu hình mặc định, tài khoản Trưởng phòng đầu tiên.
/// Thông tin tài khoản đầu tiên lấy từ cấu hình (user-secrets hoặc biến môi trường), không viết cứng trong mã.
/// Tài khoản thử cho từng vai trò chỉ tạo ở Development (BR-182).
/// </summary>
public class DbSeeder(AppDbContext db, UserManager<AppUser> users, RoleManager<IdentityRole<Guid>> roles,
    GeoImportService geo, IConfiguration config, IHostEnvironment env, ILogger<DbSeeder> log)
{
    public async Task RunAsync()
    {
        if (config.GetValue("Database:MigrateOnStartup", true)) await db.Database.MigrateAsync();

        foreach (var r in AppRoles.All)
            if (!await roles.RoleExistsAsync(r)) await roles.CreateAsync(new IdentityRole<Guid>(r));

        await SeedRolePermissionsAsync();

        var have = await db.Settings.Select(s => s.Key).ToListAsync();
        foreach (var d in DefaultSettings.All.Where(d => !have.Contains(d.Key)))
            db.Settings.Add(new Setting { Key = d.Key, Value = d.Value, Label = d.Label, AdminOnly = d.AdminOnly });
        await db.SaveChangesAsync();

        // Bộ KPI mặc định (BR-111): chỉ thêm mã còn thiếu, không ghi đè trọng số Trưởng phòng đã sửa
        var kpis = await db.KpiDefinitions.Select(k => k.Code).ToListAsync();
        foreach (var (k, i) in DefaultKpis.All.Select((k, i) => (k, i)).Where(x => !kpis.Contains(x.k.Code)))
            db.KpiDefinitions.Add(new KpiDefinition { Code = k.Code, Name = k.Name, Group = k.Group, Weight = k.Weight, DefaultTarget = k.DefaultTarget, Unit = k.Unit, IsActive = true, SortOrder = i + 1 });
        await db.SaveChangesAsync();

        // Mẫu báo cáo theo mẫu giấy (excel-templates.md §4): chỉ thêm loại còn thiếu
        var templates = await db.ReportTemplates.Select(t => t.Kind).ToListAsync();
        foreach (var t in DefaultReportTemplates.All.Where(t => !templates.Contains(t.Kind)))
            db.ReportTemplates.Add(new ReportTemplate { Kind = t.Kind, Definition = DefaultReportTemplates.Json(t), UpdatedAtUtc = DateTime.UtcNow });
        await db.SaveChangesAsync();

        // Danh mục mặc định, có cả ở bản vận hành (BR-31)
        if (!await db.NoSaleReasons.AnyAsync())
        {
            string[] reasons = ["Còn hàng", "Đóng cửa", "Chủ vắng", "Chê giá", "Dùng hàng đối thủ", "Khác"];
            db.NoSaleReasons.AddRange(reasons.Select((n, i) => new NoSaleReason { Name = n, SortOrder = i + 1, RequiresNote = n == "Khác" }));
            await db.SaveChangesAsync();
        }

        if (!await db.Provinces.AnyAsync())
            foreach (var e in (await geo.ImportDefaultAsync()).Errors) log.LogWarning("Danh mục địa bàn: {Error}", e);

        await EnsureUser(config["Seed:AdminPhone"], config["Seed:AdminPassword"], config["Seed:AdminName"] ?? "Trưởng phòng", AppRoles.Admin, mustChange: true);

        if (env.IsDevelopment() || PublicDemo.On(env, config))
            foreach (var u in config.GetSection("Seed:DevUsers").GetChildren())
                await EnsureUser(u["Phone"], u["Password"], u["Name"] ?? "", u["Role"] ?? AppRoles.Rep, mustChange: u.GetValue("MustChangePassword", false));
    }

    /// <summary>
    /// Bộ quyền mặc định theo vai trò (BR-214), chạy mỗi lần khởi động, chạy lại được:
    /// mỗi quyền mặc định chỉ được bật một lần cho mỗi vai trò, ghi dấu trong RoleDefaultGrants. Trưởng phòng tắt quyền đó sau này thì
    /// lần khởi động sau không bật lại; quyền mới thêm ở bản sau (chưa có dấu) được bật đúng một lần.
    /// Máy đã chạy từ trước khi có bảng dấu (vai trò đã có quyền, chưa có dấu nào): chỉ bật các quyền trong Perm.AddedBeforeTracking,
    /// các quyền khác coi như đã áp dụng để giữ nguyên chỉnh sửa của Trưởng phòng.
    /// </summary>
    private async Task SeedRolePermissionsAsync()
    {
        var now = DateTime.UtcNow;
        var marks = await db.RoleDefaultGrants.AsNoTracking().ToListAsync();
        foreach (var name in PermissionService.EditableRoles)
        {
            var role = (await roles.FindByNameAsync(name))!;
            var have = (await db.RoleClaims.Where(c => c.RoleId == role.Id && c.ClaimType == Perm.ClaimType).Select(c => c.ClaimValue!).ToListAsync()).ToHashSet();
            var done = marks.Where(m => m.Role == name).Select(m => m.Permission).ToHashSet();
            var legacy = have.Count > 0 && done.Count == 0;
            var grant = new List<string>();
            foreach (var p in Perm.All.Where(d => d.DefaultFor(name)).Select(d => d.Key).Where(p => !done.Contains(p)))
            {
                if ((!legacy || Perm.AddedBeforeTracking.Contains(p)) && !have.Contains(p)) grant.Add(p);
                db.RoleDefaultGrants.Add(new RoleDefaultGrant { Role = name, Permission = p, AppliedAtUtc = now });
            }
            // BR-118: cấu hình cũ "Giám sát xem được KPI" thành quyền kpi.view
            if (name == AppRoles.Supervisor && !have.Contains(Perm.KpiView) && await db.Settings.AnyAsync(s => s.Key == "SupervisorCanViewKpi" && s.Value == "true")) grant.Add(Perm.KpiView);
            db.RoleClaims.AddRange(grant.Select(p => new IdentityRoleClaim<Guid> { RoleId = role.Id, ClaimType = Perm.ClaimType, ClaimValue = p }));
            if (legacy && grant.Count > 0) log.LogInformation("Bật quyền mặc định mới cho {Role}: {Perms}", name, string.Join(", ", grant));
        }
        db.Settings.RemoveRange(await db.Settings.Where(s => s.Key == "SupervisorCanViewKpi").ToListAsync());
        await db.SaveChangesAsync();
    }

    private async Task EnsureUser(string? phone, string? password, string name, string role, bool mustChange)
    {
        var p = PhoneNumber.Normalize(phone);
        if (p is null || string.IsNullOrEmpty(password))
        {
            if (role == AppRoles.Admin) log.LogWarning("Chưa cấu hình Seed:AdminPhone / Seed:AdminPassword, bỏ qua tạo tài khoản Trưởng phòng đầu tiên");
            return;
        }
        if (await users.FindByNameAsync(p) is not null) return;
        var u = new AppUser { UserName = p, PhoneNumber = p, FullName = name, MustChangePassword = mustChange, Status = AccountStatus.Active };
        var res = await users.CreateAsync(u, password);
        if (!res.Succeeded) { log.LogError("Không tạo được tài khoản {Phone}: {Errors}", p, string.Join("; ", res.Errors.Select(e => e.Description))); return; }
        await users.AddToRoleAsync(u, role);
    }
}
