using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace FieldSalesDms.Web.Data.Migrations
{
    /// <inheritdoc />
    public partial class M1SalesAreas : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "SalesAreas",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    Name = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    BranchId = table.Column<int>(type: "integer", nullable: false),
                    SortOrder = table.Column<int>(type: "integer", nullable: false),
                    IsActive = table.Column<bool>(type: "boolean", nullable: false),
                    CreatedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    UpdatedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SalesAreas", x => x.Id);
                    table.ForeignKey(
                        name: "FK_SalesAreas_Branches_BranchId",
                        column: x => x.BranchId,
                        principalTable: "Branches",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "SalesAreaAssignments",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    SalesAreaId = table.Column<int>(type: "integer", nullable: false),
                    RepId = table.Column<Guid>(type: "uuid", nullable: false),
                    Role = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    FromDate = table.Column<DateOnly>(type: "date", nullable: false),
                    ToDate = table.Column<DateOnly>(type: "date", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SalesAreaAssignments", x => x.Id);
                    table.ForeignKey(
                        name: "FK_SalesAreaAssignments_AspNetUsers_RepId",
                        column: x => x.RepId,
                        principalTable: "AspNetUsers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_SalesAreaAssignments_SalesAreas_SalesAreaId",
                        column: x => x.SalesAreaId,
                        principalTable: "SalesAreas",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "SalesAreaCommunes",
                columns: table => new
                {
                    SalesAreaId = table.Column<int>(type: "integer", nullable: false),
                    CommuneId = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SalesAreaCommunes", x => new { x.SalesAreaId, x.CommuneId });
                    table.ForeignKey(
                        name: "FK_SalesAreaCommunes_Communes_CommuneId",
                        column: x => x.CommuneId,
                        principalTable: "Communes",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_SalesAreaCommunes_SalesAreas_SalesAreaId",
                        column: x => x.SalesAreaId,
                        principalTable: "SalesAreas",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_SalesAreaAssignments_RepId",
                table: "SalesAreaAssignments",
                column: "RepId");

            migrationBuilder.CreateIndex(
                name: "IX_SalesAreaAssignments_SalesAreaId_RepId",
                table: "SalesAreaAssignments",
                columns: new[] { "SalesAreaId", "RepId" });

            migrationBuilder.CreateIndex(
                name: "IX_SalesAreaCommunes_CommuneId",
                table: "SalesAreaCommunes",
                column: "CommuneId");

            migrationBuilder.CreateIndex(
                name: "IX_SalesAreas_BranchId_Name",
                table: "SalesAreas",
                columns: new[] { "BranchId", "Name" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "SalesAreaAssignments");

            migrationBuilder.DropTable(
                name: "SalesAreaCommunes");

            migrationBuilder.DropTable(
                name: "SalesAreas");
        }
    }
}
