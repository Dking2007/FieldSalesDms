using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace FieldSalesDms.Web.Data.Migrations
{
    /// <summary>
    /// Quyền mới "trend.view" (Diễn biến, BR-218): vai trò đã có bộ quyền thì seed không tự thêm (DbSeeder chỉ nạp khi vai trò chưa có quyền nào),
    /// nên bật ở đây cho Trưởng phòng và Giám sát theo mặc định của bảng BR-213.
    /// </summary>
    public partial class M6TrendPermission : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                INSERT INTO "AspNetRoleClaims" ("RoleId", "ClaimType", "ClaimValue")
                SELECT r."Id", 'perm', 'trend.view' FROM "AspNetRoles" r
                WHERE r."Name" IN ('Admin', 'Supervisor')
                  AND EXISTS (SELECT 1 FROM "AspNetRoleClaims" c WHERE c."RoleId" = r."Id" AND c."ClaimType" = 'perm')
                  AND NOT EXISTS (SELECT 1 FROM "AspNetRoleClaims" c WHERE c."RoleId" = r."Id" AND c."ClaimType" = 'perm' AND c."ClaimValue" = 'trend.view');
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""DELETE FROM "AspNetRoleClaims" WHERE "ClaimType" = 'perm' AND "ClaimValue" = 'trend.view';""");
        }
    }
}
