using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace FieldSalesDms.Web.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddForecast : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "ForecastAccuracies",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    WeekStart = table.Column<DateOnly>(type: "date", nullable: false),
                    Scope = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: false),
                    Mape = table.Column<double>(type: "double precision", nullable: false),
                    PointCount = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ForecastAccuracies", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "Forecasts",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    RunDate = table.Column<DateOnly>(type: "date", nullable: false),
                    RepId = table.Column<Guid>(type: "uuid", nullable: false),
                    ProductId = table.Column<int>(type: "integer", nullable: false),
                    WeekStart = table.Column<DateOnly>(type: "date", nullable: false),
                    Horizon = table.Column<int>(type: "integer", nullable: false),
                    Predicted = table.Column<double>(type: "double precision", nullable: false),
                    Low80 = table.Column<double>(type: "double precision", nullable: false),
                    High80 = table.Column<double>(type: "double precision", nullable: false),
                    Model = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    CreatedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Forecasts", x => x.Id);
                    table.ForeignKey(
                        name: "FK_Forecasts_AspNetUsers_RepId",
                        column: x => x.RepId,
                        principalTable: "AspNetUsers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_Forecasts_Products_ProductId",
                        column: x => x.ProductId,
                        principalTable: "Products",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_ForecastAccuracies_Scope_WeekStart",
                table: "ForecastAccuracies",
                columns: new[] { "Scope", "WeekStart" });

            migrationBuilder.CreateIndex(
                name: "IX_ForecastAccuracies_WeekStart_Scope",
                table: "ForecastAccuracies",
                columns: new[] { "WeekStart", "Scope" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Forecasts_ProductId",
                table: "Forecasts",
                column: "ProductId");

            migrationBuilder.CreateIndex(
                name: "IX_Forecasts_RepId",
                table: "Forecasts",
                column: "RepId");

            migrationBuilder.CreateIndex(
                name: "IX_Forecasts_RunDate_ProductId_RepId_WeekStart",
                table: "Forecasts",
                columns: new[] { "RunDate", "ProductId", "RepId", "WeekStart" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Forecasts_WeekStart",
                table: "Forecasts",
                column: "WeekStart");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "ForecastAccuracies");

            migrationBuilder.DropTable(
                name: "Forecasts");
        }
    }
}
