using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace FieldSalesDms.Web.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddMonthlySettlement : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "MonthlySettlements",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    RepId = table.Column<Guid>(type: "uuid", nullable: false),
                    Year = table.Column<int>(type: "integer", nullable: false),
                    Month = table.Column<int>(type: "integer", nullable: false),
                    Status = table.Column<string>(type: "character varying(12)", maxLength: 12, nullable: false),
                    TotalRevenue = table.Column<decimal>(type: "numeric(18,0)", nullable: false),
                    VisitCount = table.Column<int>(type: "integer", nullable: false),
                    ReceiptCount = table.Column<int>(type: "integer", nullable: false),
                    Explanation = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    IsProvisionalOpening = table.Column<bool>(type: "boolean", nullable: false),
                    RepSignaturePhotoId = table.Column<Guid>(type: "uuid", nullable: true),
                    RepSignedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    SentAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    ApprovedById = table.Column<Guid>(type: "uuid", nullable: true),
                    ApprovedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    ApprovedLinesHash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    CreatedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    UpdatedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_MonthlySettlements", x => x.Id);
                    table.ForeignKey(
                        name: "FK_MonthlySettlements_AspNetUsers_RepId",
                        column: x => x.RepId,
                        principalTable: "AspNetUsers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_MonthlySettlements_Photos_RepSignaturePhotoId",
                        column: x => x.RepSignaturePhotoId,
                        principalTable: "Photos",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "MonthlySettlementLines",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    MonthlySettlementId = table.Column<int>(type: "integer", nullable: false),
                    ProductId = table.Column<int>(type: "integer", nullable: false),
                    Opening = table.Column<int>(type: "integer", nullable: false),
                    Received = table.Column<int>(type: "integer", nullable: false),
                    Sold = table.Column<int>(type: "integer", nullable: false),
                    Adjusted = table.Column<int>(type: "integer", nullable: false),
                    BookClosing = table.Column<int>(type: "integer", nullable: false),
                    Counted = table.Column<int>(type: "integer", nullable: false),
                    Difference = table.Column<int>(type: "integer", nullable: false),
                    Corrected = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_MonthlySettlementLines", x => x.Id);
                    table.ForeignKey(
                        name: "FK_MonthlySettlementLines_MonthlySettlements_MonthlySettlement~",
                        column: x => x.MonthlySettlementId,
                        principalTable: "MonthlySettlements",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_MonthlySettlementLines_Products_ProductId",
                        column: x => x.ProductId,
                        principalTable: "Products",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_StockAdjustments_MonthlySettlementId",
                table: "StockAdjustments",
                column: "MonthlySettlementId");

            migrationBuilder.CreateIndex(
                name: "IX_MonthlySettlementLines_MonthlySettlementId_ProductId",
                table: "MonthlySettlementLines",
                columns: new[] { "MonthlySettlementId", "ProductId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_MonthlySettlementLines_ProductId",
                table: "MonthlySettlementLines",
                column: "ProductId");

            migrationBuilder.CreateIndex(
                name: "IX_MonthlySettlements_RepId_Year_Month",
                table: "MonthlySettlements",
                columns: new[] { "RepId", "Year", "Month" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_MonthlySettlements_RepSignaturePhotoId",
                table: "MonthlySettlements",
                column: "RepSignaturePhotoId");

            migrationBuilder.CreateIndex(
                name: "IX_MonthlySettlements_Year_Month_Status",
                table: "MonthlySettlements",
                columns: new[] { "Year", "Month", "Status" });

            migrationBuilder.AddForeignKey(
                name: "FK_StockAdjustments_MonthlySettlements_MonthlySettlementId",
                table: "StockAdjustments",
                column: "MonthlySettlementId",
                principalTable: "MonthlySettlements",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_StockAdjustments_MonthlySettlements_MonthlySettlementId",
                table: "StockAdjustments");

            migrationBuilder.DropTable(
                name: "MonthlySettlementLines");

            migrationBuilder.DropTable(
                name: "MonthlySettlements");

            migrationBuilder.DropIndex(
                name: "IX_StockAdjustments_MonthlySettlementId",
                table: "StockAdjustments");
        }
    }
}
