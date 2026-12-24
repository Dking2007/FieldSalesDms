using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace FieldSalesDms.Web.Data.Migrations
{
    /// <inheritdoc />
    public partial class M4VisitsDayClose : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Outlets_CreatedById",
                table: "Outlets");

            migrationBuilder.AddColumn<string>(
                name: "DeviceId",
                table: "StockReceipts",
                type: "character varying(64)",
                maxLength: 64,
                nullable: true);

            migrationBuilder.AddColumn<long>(
                name: "Hash",
                table: "Photos",
                type: "bigint",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "IsFallback",
                table: "Photos",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<double>(
                name: "Lat",
                table: "Photos",
                type: "double precision",
                nullable: true);

            migrationBuilder.AddColumn<double>(
                name: "Lng",
                table: "Photos",
                type: "double precision",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "TakenAtUtc",
                table: "Photos",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ThumbRelativePath",
                table: "Photos",
                type: "character varying(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "ClientId",
                table: "Outlets",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "FrontPhotoId",
                table: "Outlets",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "OwnerConsentAtUtc",
                table: "Outlets",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "OwnerConsentById",
                table: "Outlets",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "OwnerConsentVersion",
                table: "Outlets",
                type: "character varying(20)",
                maxLength: 20,
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "LocationNoticeAckAtUtc",
                table: "AspNetUsers",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "LocationNoticeAckVersion",
                table: "AspNetUsers",
                type: "character varying(20)",
                maxLength: 20,
                nullable: true);

            migrationBuilder.CreateTable(
                name: "DayCloses",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    RepId = table.Column<Guid>(type: "uuid", nullable: false),
                    BusinessDate = table.Column<DateOnly>(type: "date", nullable: false),
                    ClosedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    IsLate = table.Column<bool>(type: "boolean", nullable: false),
                    SignaturePhotoId = table.Column<Guid>(type: "uuid", nullable: true),
                    Summary = table.Column<string>(type: "jsonb", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_DayCloses", x => x.Id);
                    table.ForeignKey(
                        name: "FK_DayCloses_AspNetUsers_RepId",
                        column: x => x.RepId,
                        principalTable: "AspNetUsers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_DayCloses_Photos_SignaturePhotoId",
                        column: x => x.SignaturePhotoId,
                        principalTable: "Photos",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "LocationPings",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    RepId = table.Column<Guid>(type: "uuid", nullable: false),
                    AtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    BusinessDate = table.Column<DateOnly>(type: "date", nullable: false),
                    Latitude = table.Column<double>(type: "double precision", nullable: false),
                    Longitude = table.Column<double>(type: "double precision", nullable: false),
                    AccuracyMeters = table.Column<double>(type: "double precision", nullable: true),
                    Source = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    RefId = table.Column<int>(type: "integer", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_LocationPings", x => x.Id);
                    table.ForeignKey(
                        name: "FK_LocationPings_AspNetUsers_RepId",
                        column: x => x.RepId,
                        principalTable: "AspNetUsers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "OutletChangeRequests",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    OutletId = table.Column<int>(type: "integer", nullable: false),
                    RequestedById = table.Column<Guid>(type: "uuid", nullable: false),
                    RequestedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    Changes = table.Column<string>(type: "jsonb", nullable: false),
                    Status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    ReviewedById = table.Column<Guid>(type: "uuid", nullable: true),
                    ReviewedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    ReviewNote = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_OutletChangeRequests", x => x.Id);
                    table.ForeignKey(
                        name: "FK_OutletChangeRequests_AspNetUsers_RequestedById",
                        column: x => x.RequestedById,
                        principalTable: "AspNetUsers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_OutletChangeRequests_AspNetUsers_ReviewedById",
                        column: x => x.ReviewedById,
                        principalTable: "AspNetUsers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_OutletChangeRequests_Outlets_OutletId",
                        column: x => x.OutletId,
                        principalTable: "Outlets",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "UserPreferences",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    UserId = table.Column<Guid>(type: "uuid", nullable: false),
                    Key = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false),
                    Value = table.Column<string>(type: "character varying(400)", maxLength: 400, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_UserPreferences", x => x.Id);
                    table.ForeignKey(
                        name: "FK_UserPreferences_AspNetUsers_UserId",
                        column: x => x.UserId,
                        principalTable: "AspNetUsers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "Visits",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    ClientId = table.Column<Guid>(type: "uuid", nullable: false),
                    DeviceId = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    RepId = table.Column<Guid>(type: "uuid", nullable: false),
                    OutletId = table.Column<int>(type: "integer", nullable: false),
                    StartedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    VisitedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    ReceivedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    BusinessDate = table.Column<DateOnly>(type: "date", nullable: false),
                    Result = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    NoSaleReasonId = table.Column<int>(type: "integer", nullable: true),
                    Note = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    EntryMode = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    Latitude = table.Column<double>(type: "double precision", nullable: true),
                    Longitude = table.Column<double>(type: "double precision", nullable: true),
                    AccuracyMeters = table.Column<double>(type: "double precision", nullable: true),
                    DistanceMeters = table.Column<int>(type: "integer", nullable: true),
                    Flags = table.Column<int>(type: "integer", nullable: false),
                    Status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    NeedsFixReason = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: true),
                    PhotoId = table.Column<Guid>(type: "uuid", nullable: true),
                    Explanation = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    IsCancelled = table.Column<bool>(type: "boolean", nullable: false),
                    CancelReason = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    CancelledAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    CancelledById = table.Column<Guid>(type: "uuid", nullable: true),
                    TotalAmount = table.Column<decimal>(type: "numeric(18,0)", precision: 18, scale: 0, nullable: false),
                    CreatedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    UpdatedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Visits", x => x.Id);
                    table.ForeignKey(
                        name: "FK_Visits_AspNetUsers_CancelledById",
                        column: x => x.CancelledById,
                        principalTable: "AspNetUsers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_Visits_AspNetUsers_RepId",
                        column: x => x.RepId,
                        principalTable: "AspNetUsers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_Visits_NoSaleReasons_NoSaleReasonId",
                        column: x => x.NoSaleReasonId,
                        principalTable: "NoSaleReasons",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_Visits_Outlets_OutletId",
                        column: x => x.OutletId,
                        principalTable: "Outlets",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_Visits_Photos_PhotoId",
                        column: x => x.PhotoId,
                        principalTable: "Photos",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "VisitFeedback",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    VisitId = table.Column<int>(type: "integer", nullable: false),
                    ProductId = table.Column<int>(type: "integer", nullable: false),
                    Feedback = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_VisitFeedback", x => x.Id);
                    table.ForeignKey(
                        name: "FK_VisitFeedback_Products_ProductId",
                        column: x => x.ProductId,
                        principalTable: "Products",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_VisitFeedback_Visits_VisitId",
                        column: x => x.VisitId,
                        principalTable: "Visits",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "VisitLines",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    VisitId = table.Column<int>(type: "integer", nullable: false),
                    ProductId = table.Column<int>(type: "integer", nullable: false),
                    Quantity = table.Column<int>(type: "integer", nullable: false),
                    UnitPrice = table.Column<decimal>(type: "numeric(18,0)", precision: 18, scale: 0, nullable: false),
                    Amount = table.Column<decimal>(type: "numeric(18,0)", precision: 18, scale: 0, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_VisitLines", x => x.Id);
                    table.CheckConstraint("CK_VisitLine_Quantity", "\"Quantity\" > 0");
                    table.ForeignKey(
                        name: "FK_VisitLines_Products_ProductId",
                        column: x => x.ProductId,
                        principalTable: "Products",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_VisitLines_Visits_VisitId",
                        column: x => x.VisitId,
                        principalTable: "Visits",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_Photos_RepId_Hash",
                table: "Photos",
                columns: new[] { "RepId", "Hash" });

            migrationBuilder.CreateIndex(
                name: "IX_Outlets_CreatedById_ClientId",
                table: "Outlets",
                columns: new[] { "CreatedById", "ClientId" },
                unique: true,
                filter: "\"ClientId\" IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_Outlets_FrontPhotoId",
                table: "Outlets",
                column: "FrontPhotoId");

            migrationBuilder.CreateIndex(
                name: "IX_Outlets_OwnerConsentById",
                table: "Outlets",
                column: "OwnerConsentById");

            migrationBuilder.CreateIndex(
                name: "IX_DayCloses_RepId_BusinessDate",
                table: "DayCloses",
                columns: new[] { "RepId", "BusinessDate" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_DayCloses_SignaturePhotoId",
                table: "DayCloses",
                column: "SignaturePhotoId");

            migrationBuilder.CreateIndex(
                name: "IX_LocationPings_RepId_AtUtc",
                table: "LocationPings",
                columns: new[] { "RepId", "AtUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_OutletChangeRequests_OutletId_Status",
                table: "OutletChangeRequests",
                columns: new[] { "OutletId", "Status" });

            migrationBuilder.CreateIndex(
                name: "IX_OutletChangeRequests_RequestedById",
                table: "OutletChangeRequests",
                column: "RequestedById");

            migrationBuilder.CreateIndex(
                name: "IX_OutletChangeRequests_ReviewedById",
                table: "OutletChangeRequests",
                column: "ReviewedById");

            migrationBuilder.CreateIndex(
                name: "IX_UserPreferences_UserId_Key",
                table: "UserPreferences",
                columns: new[] { "UserId", "Key" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_VisitFeedback_ProductId",
                table: "VisitFeedback",
                column: "ProductId");

            migrationBuilder.CreateIndex(
                name: "IX_VisitFeedback_VisitId_ProductId",
                table: "VisitFeedback",
                columns: new[] { "VisitId", "ProductId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_VisitLines_ProductId",
                table: "VisitLines",
                column: "ProductId");

            migrationBuilder.CreateIndex(
                name: "IX_VisitLines_VisitId_ProductId",
                table: "VisitLines",
                columns: new[] { "VisitId", "ProductId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Visits_CancelledById",
                table: "Visits",
                column: "CancelledById");

            migrationBuilder.CreateIndex(
                name: "IX_Visits_NoSaleReasonId",
                table: "Visits",
                column: "NoSaleReasonId");

            migrationBuilder.CreateIndex(
                name: "IX_Visits_OutletId_VisitedAtUtc",
                table: "Visits",
                columns: new[] { "OutletId", "VisitedAtUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_Visits_PhotoId",
                table: "Visits",
                column: "PhotoId");

            migrationBuilder.CreateIndex(
                name: "IX_Visits_RepId_BusinessDate",
                table: "Visits",
                columns: new[] { "RepId", "BusinessDate" });

            migrationBuilder.CreateIndex(
                name: "IX_Visits_RepId_ClientId",
                table: "Visits",
                columns: new[] { "RepId", "ClientId" },
                unique: true);

            migrationBuilder.AddForeignKey(
                name: "FK_Outlets_AspNetUsers_OwnerConsentById",
                table: "Outlets",
                column: "OwnerConsentById",
                principalTable: "AspNetUsers",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_Outlets_Photos_FrontPhotoId",
                table: "Outlets",
                column: "FrontPhotoId",
                principalTable: "Photos",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_Outlets_AspNetUsers_OwnerConsentById",
                table: "Outlets");

            migrationBuilder.DropForeignKey(
                name: "FK_Outlets_Photos_FrontPhotoId",
                table: "Outlets");

            migrationBuilder.DropTable(
                name: "DayCloses");

            migrationBuilder.DropTable(
                name: "LocationPings");

            migrationBuilder.DropTable(
                name: "OutletChangeRequests");

            migrationBuilder.DropTable(
                name: "UserPreferences");

            migrationBuilder.DropTable(
                name: "VisitFeedback");

            migrationBuilder.DropTable(
                name: "VisitLines");

            migrationBuilder.DropTable(
                name: "Visits");

            migrationBuilder.DropIndex(
                name: "IX_Photos_RepId_Hash",
                table: "Photos");

            migrationBuilder.DropIndex(
                name: "IX_Outlets_CreatedById_ClientId",
                table: "Outlets");

            migrationBuilder.DropIndex(
                name: "IX_Outlets_FrontPhotoId",
                table: "Outlets");

            migrationBuilder.DropIndex(
                name: "IX_Outlets_OwnerConsentById",
                table: "Outlets");

            migrationBuilder.DropColumn(
                name: "DeviceId",
                table: "StockReceipts");

            migrationBuilder.DropColumn(
                name: "Hash",
                table: "Photos");

            migrationBuilder.DropColumn(
                name: "IsFallback",
                table: "Photos");

            migrationBuilder.DropColumn(
                name: "Lat",
                table: "Photos");

            migrationBuilder.DropColumn(
                name: "Lng",
                table: "Photos");

            migrationBuilder.DropColumn(
                name: "TakenAtUtc",
                table: "Photos");

            migrationBuilder.DropColumn(
                name: "ThumbRelativePath",
                table: "Photos");

            migrationBuilder.DropColumn(
                name: "ClientId",
                table: "Outlets");

            migrationBuilder.DropColumn(
                name: "FrontPhotoId",
                table: "Outlets");

            migrationBuilder.DropColumn(
                name: "OwnerConsentAtUtc",
                table: "Outlets");

            migrationBuilder.DropColumn(
                name: "OwnerConsentById",
                table: "Outlets");

            migrationBuilder.DropColumn(
                name: "OwnerConsentVersion",
                table: "Outlets");

            migrationBuilder.DropColumn(
                name: "LocationNoticeAckAtUtc",
                table: "AspNetUsers");

            migrationBuilder.DropColumn(
                name: "LocationNoticeAckVersion",
                table: "AspNetUsers");

            migrationBuilder.CreateIndex(
                name: "IX_Outlets_CreatedById",
                table: "Outlets",
                column: "CreatedById");
        }
    }
}
