using FieldSalesDms.Web.Data;
using FieldSalesDms.Web.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace FieldSalesDms.Tests.M8;

/// <summary>
/// BR-214: quyền mặc định thêm ở bản sau được bật đúng một lần cho vai trò trên máy đang chạy; quyền Trưởng phòng đã tắt không bị bật lại khi khởi động.
/// Mỗi lần "khởi động" là một app mới trên cùng CSDL riêng.
/// </summary>
[Collection(nameof(AppCollection))]
public class PermissionUpgradeTests(AppFixture app)
{
    private async Task<T> Boot<T>(string cs, Func<AppDbContext, Task<T>> act)
    {
        await using var f = app.NewApp("Testing", ("ConnectionStrings:Default", cs));
        using var scope = f.Services.CreateScope();
        return await act(scope.ServiceProvider.GetRequiredService<AppDbContext>());
    }

    private static async Task<HashSet<string>> Perms(AppDbContext db, string role) =>
        (await (from r in db.Roles join c in db.RoleClaims on r.Id equals c.RoleId
                where r.Name == role && c.ClaimType == Perm.ClaimType select c.ClaimValue!).ToListAsync()).ToHashSet();

    private static async Task Sql(AppDbContext db, string sql) => await db.Database.ExecuteSqlRawAsync(sql);

    private static string RoleId(string role) => $"(SELECT \"Id\" FROM \"AspNetRoles\" WHERE \"Name\" = '{role}')";

    [Fact]
    public async Task BR214_new_default_permissions_granted_once_and_manual_removal_respected()
    {
        var cs = new NpgsqlConnectionStringBuilder(app.ConnectionString) { Database = "perm_" + TestData.Unique() }.ConnectionString;

        // Cài mới: đủ bộ mặc định, có dấu cho mọi quyền mặc định
        await Boot(cs, async db =>
        {
            Assert.Contains(Perm.ReportTemplatesEdit, await Perms(db, AppRoles.Analyst));
            Assert.Equal(Perm.All.Count(d => d.Analyst), await db.RoleDefaultGrants.CountAsync(g => g.Role == AppRoles.Analyst));
            Assert.Equal(Perm.All.Count(d => d.Supervisor), await db.RoleDefaultGrants.CountAsync(g => g.Role == AppRoles.Supervisor));
            // Giả máy chạy từ trước khi có bảng dấu: chưa có reports.templates, Trưởng phòng đã tắt catalog.view của Tổng hợp
            await Sql(db, """DELETE FROM "RoleDefaultGrants" """);
            await Sql(db, $"""DELETE FROM "AspNetRoleClaims" WHERE "RoleId" = {RoleId(AppRoles.Analyst)} AND "ClaimValue" IN ('{Perm.ReportTemplatesEdit}', '{Perm.CatalogView}')""");
            return 0;
        });

        // Nâng cấp: chỉ quyền thêm sau được bật, quyền đã tắt vẫn tắt
        await Boot(cs, async db =>
        {
            var analyst = await Perms(db, AppRoles.Analyst);
            Assert.Contains(Perm.ReportTemplatesEdit, analyst);
            Assert.DoesNotContain(Perm.CatalogView, analyst);
            Assert.True(await db.RoleDefaultGrants.AnyAsync(g => g.Role == AppRoles.Analyst && g.Permission == Perm.CatalogView));
            // Trưởng phòng tắt quyền vừa được bật
            await Sql(db, $"""DELETE FROM "AspNetRoleClaims" WHERE "RoleId" = {RoleId(AppRoles.Analyst)} AND "ClaimValue" = '{Perm.ReportTemplatesEdit}'""");
            // Giả một quyền mặc định mới của Giám sát ở bản sau: chưa có dấu, chưa có quyền
            await Sql(db, $"""DELETE FROM "RoleDefaultGrants" WHERE "Role" = '{AppRoles.Supervisor}' AND "Permission" = '{Perm.TrendView}'""");
            await Sql(db, $"""DELETE FROM "AspNetRoleClaims" WHERE "RoleId" = {RoleId(AppRoles.Supervisor)} AND "ClaimValue" = '{Perm.TrendView}'""");
            return 0;
        });

        // Khởi động lại: quyền đã tắt không bị bật lại; quyền mới được bật một lần
        var supervisorBefore = 0;
        await Boot(cs, async db =>
        {
            Assert.DoesNotContain(Perm.ReportTemplatesEdit, await Perms(db, AppRoles.Analyst));
            var sup = await Perms(db, AppRoles.Supervisor);
            Assert.Contains(Perm.TrendView, sup);
            supervisorBefore = sup.Count;
            await Sql(db, $"""DELETE FROM "AspNetRoleClaims" WHERE "RoleId" = {RoleId(AppRoles.Supervisor)} AND "ClaimValue" = '{Perm.TrendView}'""");
            return 0;
        });
        await Boot(cs, async db =>
        {
            var sup = await Perms(db, AppRoles.Supervisor);
            Assert.DoesNotContain(Perm.TrendView, sup);
            Assert.Equal(supervisorBefore - 1, sup.Count);
            return 0;
        });
    }
}
