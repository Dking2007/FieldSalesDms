using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace FieldSalesDms.Web.Data.Migrations
{
    /// <inheritdoc />
    public partial class M1Outlets : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateSequence(
                name: "outlet_code_seq");

            migrationBuilder.CreateTable(
                name: "Outlets",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    Code = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    Name = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: false),
                    OwnerName = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    Phone = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    SecondaryPhone = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    Address = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    CommuneId = table.Column<int>(type: "integer", nullable: false),
                    Type = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    Latitude = table.Column<double>(type: "double precision", nullable: true),
                    Longitude = table.Column<double>(type: "double precision", nullable: true),
                    FrontPhotoPath = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    RetailLicenseNo = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true),
                    RetailLicenseExpiry = table.Column<DateOnly>(type: "date", nullable: true),
                    AssignedRepId = table.Column<Guid>(type: "uuid", nullable: true),
                    IsVerified = table.Column<bool>(type: "boolean", nullable: false),
                    VerifiedById = table.Column<Guid>(type: "uuid", nullable: true),
                    VerifiedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    MergedIntoId = table.Column<int>(type: "integer", nullable: true),
                    ClosedReason = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    ClosedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    LifecycleStage = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    FirstSaleAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    StageChangedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    PendingStage = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    PendingSinceUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    Tier = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    Revenue90d = table.Column<decimal>(type: "numeric(18,0)", precision: 18, scale: 0, nullable: false),
                    LastVisitAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    LastSaleAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    OrderCycleDays = table.Column<int>(type: "integer", nullable: true),
                    NextExpectedSaleAt = table.Column<DateOnly>(type: "date", nullable: true),
                    HealthScore = table.Column<int>(type: "integer", nullable: true),
                    Regularity = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    SearchText = table.Column<string>(type: "character varying(400)", maxLength: 400, nullable: false),
                    CustomFields = table.Column<string>(type: "jsonb", nullable: true),
                    CreatedById = table.Column<Guid>(type: "uuid", nullable: true),
                    CreatedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    UpdatedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Outlets", x => x.Id);
                    table.ForeignKey(
                        name: "FK_Outlets_AspNetUsers_AssignedRepId",
                        column: x => x.AssignedRepId,
                        principalTable: "AspNetUsers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_Outlets_AspNetUsers_CreatedById",
                        column: x => x.CreatedById,
                        principalTable: "AspNetUsers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_Outlets_AspNetUsers_VerifiedById",
                        column: x => x.VerifiedById,
                        principalTable: "AspNetUsers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_Outlets_Communes_CommuneId",
                        column: x => x.CommuneId,
                        principalTable: "Communes",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_Outlets_Outlets_MergedIntoId",
                        column: x => x.MergedIntoId,
                        principalTable: "Outlets",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_Outlets_AssignedRepId",
                table: "Outlets",
                column: "AssignedRepId");

            migrationBuilder.CreateIndex(
                name: "IX_Outlets_Code",
                table: "Outlets",
                column: "Code",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Outlets_CommuneId",
                table: "Outlets",
                column: "CommuneId");

            migrationBuilder.CreateIndex(
                name: "IX_Outlets_CreatedById",
                table: "Outlets",
                column: "CreatedById");

            migrationBuilder.CreateIndex(
                name: "IX_Outlets_MergedIntoId",
                table: "Outlets",
                column: "MergedIntoId");

            migrationBuilder.CreateIndex(
                name: "IX_Outlets_Phone",
                table: "Outlets",
                column: "Phone");

            migrationBuilder.CreateIndex(
                name: "IX_Outlets_Tier",
                table: "Outlets",
                column: "Tier");

            migrationBuilder.CreateIndex(
                name: "IX_Outlets_VerifiedById",
                table: "Outlets",
                column: "VerifiedById");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "Outlets");

            migrationBuilder.DropSequence(
                name: "outlet_code_seq");
        }
    }
}
