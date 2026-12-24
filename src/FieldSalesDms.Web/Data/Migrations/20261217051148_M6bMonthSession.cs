using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace FieldSalesDms.Web.Data.Migrations
{
    /// <inheritdoc />
    public partial class M6bMonthSession : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "MonthSessions",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    Year = table.Column<int>(type: "integer", nullable: false),
                    Month = table.Column<int>(type: "integer", nullable: false),
                    Status = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    OpenedById = table.Column<Guid>(type: "uuid", nullable: true),
                    PublishedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    OpenedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    ClosedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    ReviewJson = table.Column<string>(type: "jsonb", nullable: true),
                    CreatedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_MonthSessions", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "SessionAcks",
                columns: table => new
                {
                    SessionId = table.Column<int>(type: "integer", nullable: false),
                    RepId = table.Column<Guid>(type: "uuid", nullable: false),
                    SeenAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SessionAcks", x => new { x.SessionId, x.RepId });
                    table.ForeignKey(
                        name: "FK_SessionAcks_AspNetUsers_RepId",
                        column: x => x.RepId,
                        principalTable: "AspNetUsers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_SessionAcks_MonthSessions_SessionId",
                        column: x => x.SessionId,
                        principalTable: "MonthSessions",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "SessionDirectives",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    SessionId = table.Column<int>(type: "integer", nullable: false),
                    Order = table.Column<int>(type: "integer", nullable: false),
                    Text = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    OwnerRole = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    OwnerBranchId = table.Column<int>(type: "integer", nullable: true),
                    Metric = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false),
                    TargetValue = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: true),
                    ActualValue = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: true),
                    ActualAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SessionDirectives", x => x.Id);
                    table.CheckConstraint("CK_SessionDirective_Order", "\"Order\" BETWEEN 1 AND 5");
                    table.ForeignKey(
                        name: "FK_SessionDirectives_Branches_OwnerBranchId",
                        column: x => x.OwnerBranchId,
                        principalTable: "Branches",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_SessionDirectives_MonthSessions_SessionId",
                        column: x => x.SessionId,
                        principalTable: "MonthSessions",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "SessionOpeningStocks",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    SessionId = table.Column<int>(type: "integer", nullable: false),
                    RepId = table.Column<Guid>(type: "uuid", nullable: false),
                    ProductId = table.Column<int>(type: "integer", nullable: false),
                    Qty = table.Column<int>(type: "integer", nullable: false),
                    IsProvisional = table.Column<bool>(type: "boolean", nullable: false),
                    ComputedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SessionOpeningStocks", x => x.Id);
                    table.ForeignKey(
                        name: "FK_SessionOpeningStocks_AspNetUsers_RepId",
                        column: x => x.RepId,
                        principalTable: "AspNetUsers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_SessionOpeningStocks_MonthSessions_SessionId",
                        column: x => x.SessionId,
                        principalTable: "MonthSessions",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_SessionOpeningStocks_Products_ProductId",
                        column: x => x.ProductId,
                        principalTable: "Products",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_MonthSessions_Year_Month",
                table: "MonthSessions",
                columns: new[] { "Year", "Month" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_SessionAcks_RepId",
                table: "SessionAcks",
                column: "RepId");

            migrationBuilder.CreateIndex(
                name: "IX_SessionDirectives_OwnerBranchId",
                table: "SessionDirectives",
                column: "OwnerBranchId");

            migrationBuilder.CreateIndex(
                name: "IX_SessionDirectives_SessionId_Order",
                table: "SessionDirectives",
                columns: new[] { "SessionId", "Order" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_SessionOpeningStocks_ProductId",
                table: "SessionOpeningStocks",
                column: "ProductId");

            migrationBuilder.CreateIndex(
                name: "IX_SessionOpeningStocks_RepId",
                table: "SessionOpeningStocks",
                column: "RepId");

            migrationBuilder.CreateIndex(
                name: "IX_SessionOpeningStocks_SessionId_RepId_ProductId",
                table: "SessionOpeningStocks",
                columns: new[] { "SessionId", "RepId", "ProductId" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "SessionAcks");

            migrationBuilder.DropTable(
                name: "SessionDirectives");

            migrationBuilder.DropTable(
                name: "SessionOpeningStocks");

            migrationBuilder.DropTable(
                name: "MonthSessions");
        }
    }
}
