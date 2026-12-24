using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace FieldSalesDms.Web.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddArchivePackage : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "ArchivePackages",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    PackageGuid = table.Column<Guid>(type: "uuid", nullable: false),
                    PeriodKind = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    PeriodStart = table.Column<DateOnly>(type: "date", nullable: false),
                    BranchId = table.Column<int>(type: "integer", nullable: true),
                    FilePath = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    Salt = table.Column<byte[]>(type: "bytea", nullable: false),
                    KdfIterations = table.Column<int>(type: "integer", nullable: false),
                    Nonce = table.Column<byte[]>(type: "bytea", nullable: false),
                    WrappedDek = table.Column<byte[]>(type: "bytea", nullable: false),
                    WrapNonce = table.Column<byte[]>(type: "bytea", nullable: false),
                    RecoveryWrappedDek = table.Column<byte[]>(type: "bytea", nullable: false),
                    ContentSha256 = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    CipherSha256 = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    SizeBytes = table.Column<long>(type: "bigint", nullable: false),
                    FileCount = table.Column<int>(type: "integer", nullable: false),
                    CreatedById = table.Column<Guid>(type: "uuid", nullable: false),
                    CreatedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    PasswordChangedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    FailedAttempts = table.Column<int>(type: "integer", nullable: false),
                    LockedUntil = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    SupersededAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    LastIntegrityCheckUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    IntegrityOk = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ArchivePackages", x => x.Id);
                    table.ForeignKey(
                        name: "FK_ArchivePackages_AspNetUsers_CreatedById",
                        column: x => x.CreatedById,
                        principalTable: "AspNetUsers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ArchivePackages_Branches_BranchId",
                        column: x => x.BranchId,
                        principalTable: "Branches",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_ArchivePackages_BranchId",
                table: "ArchivePackages",
                column: "BranchId");

            migrationBuilder.CreateIndex(
                name: "IX_ArchivePackages_CreatedById",
                table: "ArchivePackages",
                column: "CreatedById");

            migrationBuilder.CreateIndex(
                name: "IX_ArchivePackages_PackageGuid",
                table: "ArchivePackages",
                column: "PackageGuid",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_ArchivePackages_PeriodKind_PeriodStart_BranchId",
                table: "ArchivePackages",
                columns: new[] { "PeriodKind", "PeriodStart", "BranchId" },
                unique: true,
                filter: "\"SupersededAtUtc\" IS NULL")
                .Annotation("Npgsql:NullsDistinct", false);

            migrationBuilder.AddForeignKey(
                name: "FK_ArchiveAccesses_ArchivePackages_PackageId",
                table: "ArchiveAccesses",
                column: "PackageId",
                principalTable: "ArchivePackages",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_ArchiveAccesses_ArchivePackages_PackageId",
                table: "ArchiveAccesses");

            migrationBuilder.DropTable(
                name: "ArchivePackages");
        }
    }
}
