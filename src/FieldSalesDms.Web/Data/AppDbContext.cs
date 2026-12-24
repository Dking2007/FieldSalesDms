using System.Text.Json;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using FieldSalesDms.Web.Domain;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;

namespace FieldSalesDms.Web.Data;

public class AppDbContext(DbContextOptions<AppDbContext> options)
    : IdentityDbContext<AppUser, IdentityRole<Guid>, Guid>(options)
{
    public DbSet<Setting> Settings => Set<Setting>();
    public DbSet<AuditLog> AuditLogs => Set<AuditLog>();
    public DbSet<UserSession> UserSessions => Set<UserSession>();
    public DbSet<RoleDefaultGrant> RoleDefaultGrants => Set<RoleDefaultGrant>();
    public DbSet<UserPermission> UserPermissions => Set<UserPermission>();
    public DbSet<AccountHandover> AccountHandovers => Set<AccountHandover>();
    public DbSet<Branch> Branches => Set<Branch>();
    public DbSet<SupervisorBranch> SupervisorBranches => Set<SupervisorBranch>();
    public DbSet<SalesArea> SalesAreas => Set<SalesArea>();
    public DbSet<SalesAreaCommune> SalesAreaCommunes => Set<SalesAreaCommune>();
    public DbSet<SalesAreaAssignment> SalesAreaAssignments => Set<SalesAreaAssignment>();
    public DbSet<CustomFieldDefinition> CustomFieldDefinitions => Set<CustomFieldDefinition>();
    public DbSet<Product> Products => Set<Product>();
    public DbSet<Outlet> Outlets => Set<Outlet>();
    public DbSet<Distributor> Distributors => Set<Distributor>();
    public DbSet<DistributorWarehouse> DistributorWarehouses => Set<DistributorWarehouse>();
    public DbSet<DistributorOpeningStock> DistributorOpeningStocks => Set<DistributorOpeningStock>();
    public DbSet<DistributorShipment> DistributorShipments => Set<DistributorShipment>();
    public DbSet<DistributorSalesReport> DistributorSalesReports => Set<DistributorSalesReport>();
    public DbSet<LegacyMonthlySale> LegacyMonthlySales => Set<LegacyMonthlySale>();
    public DbSet<ImportBatch> ImportBatches => Set<ImportBatch>();
    public DbSet<NoSaleReason> NoSaleReasons => Set<NoSaleReason>();
    public DbSet<QuickNote> QuickNotes => Set<QuickNote>();
    public DbSet<Photo> Photos => Set<Photo>();
    public DbSet<StockReceipt> StockReceipts => Set<StockReceipt>();
    public DbSet<StockReceiptLine> StockReceiptLines => Set<StockReceiptLine>();
    public DbSet<StockAdjustment> StockAdjustments => Set<StockAdjustment>();
    public DbSet<StockAdjustmentLine> StockAdjustmentLines => Set<StockAdjustmentLine>();
    public DbSet<WeeklyPlan> WeeklyPlans => Set<WeeklyPlan>();
    public DbSet<PlanDay> PlanDays => Set<PlanDay>();
    public DbSet<PlanDayCommune> PlanDayCommunes => Set<PlanDayCommune>();
    public DbSet<PlanDayOutlet> PlanDayOutlets => Set<PlanDayOutlet>();
    public DbSet<Visit> Visits => Set<Visit>();
    public DbSet<VisitLine> VisitLines => Set<VisitLine>();
    public DbSet<VisitFeedback> VisitFeedback => Set<VisitFeedback>();
    public DbSet<DayClose> DayCloses => Set<DayClose>();
    public DbSet<LocationPing> LocationPings => Set<LocationPing>();
    public DbSet<UserPreference> UserPreferences => Set<UserPreference>();
    public DbSet<SavedReport> SavedReports => Set<SavedReport>();
    public DbSet<OutletChangeRequest> OutletChangeRequests => Set<OutletChangeRequest>();
    public DbSet<Province> Provinces => Set<Province>();
    public DbSet<Commune> Communes => Set<Commune>();
    public DbSet<CommuneAlias> CommuneAliases => Set<CommuneAlias>();
    public DbSet<JobRun> JobRuns => Set<JobRun>();
    public DbSet<Announcement> Announcements => Set<Announcement>();
    public DbSet<AnnouncementBranch> AnnouncementBranches => Set<AnnouncementBranch>();
    public DbSet<AnnouncementRead> AnnouncementReads => Set<AnnouncementRead>();
    public DbSet<OutletHabit> OutletHabits => Set<OutletHabit>();
    public DbSet<HabitSignal> HabitSignals => Set<HabitSignal>();
    public DbSet<OutletStageHistory> OutletStageHistories => Set<OutletStageHistory>();
    public DbSet<KpiDefinition> KpiDefinitions => Set<KpiDefinition>();
    public DbSet<KpiTarget> KpiTargets => Set<KpiTarget>();
    public DbSet<KpiResult> KpiResults => Set<KpiResult>();
    public DbSet<KpiMonthlyScore> KpiMonthlyScores => Set<KpiMonthlyScore>();
    public DbSet<TravelDaySummary> TravelDaySummaries => Set<TravelDaySummary>();
    public DbSet<MonthClose> MonthCloses => Set<MonthClose>();
    public DbSet<StockCount> StockCounts => Set<StockCount>();
    public DbSet<SupplementRequest> SupplementRequests => Set<SupplementRequest>();
    public DbSet<StockCountLine> StockCountLines => Set<StockCountLine>();
    public DbSet<MonthlySettlement> MonthlySettlements => Set<MonthlySettlement>();
    public DbSet<MonthlySettlementLine> MonthlySettlementLines => Set<MonthlySettlementLine>();
    public DbSet<ReportTemplate> ReportTemplates => Set<ReportTemplate>();
    public DbSet<SignedReport> SignedReports => Set<SignedReport>();
    public DbSet<MonthlyMarketNote> MonthlyMarketNotes => Set<MonthlyMarketNote>();
    public DbSet<MonthSession> MonthSessions => Set<MonthSession>();
    public DbSet<SessionDirective> SessionDirectives => Set<SessionDirective>();
    public DbSet<SessionAck> SessionAcks => Set<SessionAck>();
    public DbSet<SessionOpeningStock> SessionOpeningStocks => Set<SessionOpeningStock>();
    public DbSet<SalesCube> SalesCubes => Set<SalesCube>();
    public DbSet<Forecast> Forecasts => Set<Forecast>();
    public DbSet<ForecastAccuracy> ForecastAccuracies => Set<ForecastAccuracy>();
    public DbSet<Segment> Segments => Set<Segment>();
    public DbSet<OutletSegment> OutletSegments => Set<OutletSegment>();
    public DbSet<ChurnScore> ChurnScores => Set<ChurnScore>();
    public DbSet<ArchiveVault> ArchiveVaults => Set<ArchiveVault>();
    public DbSet<ArchiveAccess> ArchiveAccesses => Set<ArchiveAccess>();
    public DbSet<ArchivePackage> ArchivePackages => Set<ArchivePackage>();

    protected override void OnModelCreating(ModelBuilder b)
    {
        base.OnModelCreating(b);

        b.Entity<AppUser>(e =>
        {
            e.Property(x => x.FullName).HasMaxLength(120);
            e.Property(x => x.Status).HasConversion<string>().HasMaxLength(20);
            e.Property(x => x.LocationNoticeAckVersion).HasMaxLength(20);
            e.HasOne(x => x.Branch).WithMany().OnDelete(DeleteBehavior.Restrict);
        });

        b.Entity<AccountHandover>(e =>
        {
            e.Property(x => x.DeviceName).HasMaxLength(20);
            e.HasOne<AppUser>().WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne(x => x.HandedOverBy).WithMany().OnDelete(DeleteBehavior.Restrict);
        });

        b.Entity<Branch>(e =>
        {
            e.Property(x => x.Name).HasMaxLength(100);
            e.HasIndex(x => x.Name).IsUnique();
            e.HasOne(x => x.Province).WithMany().OnDelete(DeleteBehavior.Restrict);
        });

        b.Entity<SupervisorBranch>(e =>
        {
            e.HasKey(x => new { x.UserId, x.BranchId });
            e.HasOne<AppUser>().WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
        });

        b.Entity<SalesArea>(e =>
        {
            e.Property(x => x.Name).HasMaxLength(100);
            e.HasIndex(x => new { x.BranchId, x.Name }).IsUnique();
            e.HasOne(x => x.Branch).WithMany().OnDelete(DeleteBehavior.Restrict);
        });

        b.Entity<SalesAreaCommune>(e =>
        {
            e.HasKey(x => new { x.SalesAreaId, x.CommuneId });
            e.HasOne(x => x.Commune).WithMany().OnDelete(DeleteBehavior.Restrict);
        });

        b.Entity<SalesAreaAssignment>(e =>
        {
            e.Property(x => x.Role).HasConversion<string>().HasMaxLength(10);
            e.HasIndex(x => new { x.SalesAreaId, x.RepId });
            e.HasOne(x => x.SalesArea).WithMany(x => x.Assignments).OnDelete(DeleteBehavior.Restrict);
            e.HasOne(x => x.Rep).WithMany().OnDelete(DeleteBehavior.Restrict);
        });

        b.Entity<CustomFieldDefinition>(e =>
        {
            e.Property(x => x.EntityType).HasConversion<string>().HasMaxLength(20);
            e.Property(x => x.FieldType).HasConversion<string>().HasMaxLength(20);
            e.Property(x => x.Key).HasMaxLength(120);
            e.Property(x => x.Label).HasMaxLength(100);
            e.HasIndex(x => new { x.EntityType, x.Key }).IsUnique();
        });

        b.Entity<Product>(e =>
        {
            e.Property(x => x.Code).HasMaxLength(20);
            e.Property(x => x.Name).HasMaxLength(100);
            e.Property(x => x.ShortName).HasMaxLength(100);
            e.Property(x => x.Unit).HasMaxLength(20);
            e.Property(x => x.Price).HasPrecision(18, 0);
            e.Property(x => x.ImagePath).HasMaxLength(200);
            e.Property(x => x.Status).HasConversion<string>().HasMaxLength(20);
            e.Property(x => x.CustomFields).HasColumnType("jsonb");
            e.HasIndex(x => x.Code).IsUnique();
        });

        b.HasSequence("outlet_code_seq");
        b.Entity<Outlet>(e =>
        {
            e.Property(x => x.Code).HasMaxLength(20);
            e.Property(x => x.Name).HasMaxLength(150);
            e.Property(x => x.OwnerName).HasMaxLength(100);
            e.Property(x => x.Phone).HasMaxLength(20);
            e.Property(x => x.SecondaryPhone).HasMaxLength(20);
            e.Property(x => x.Address).HasMaxLength(300);
            e.Property(x => x.RetailLicenseNo).HasMaxLength(50);
            e.Property(x => x.FrontPhotoPath).HasMaxLength(200);
            e.Property(x => x.ClosedReason).HasMaxLength(300);
            e.Property(x => x.SearchText).HasMaxLength(400);
            e.Property(x => x.Type).HasConversion<string>().HasMaxLength(20);
            e.Property(x => x.LifecycleStage).HasConversion<string>().HasMaxLength(20);
            e.Property(x => x.PendingStage).HasConversion<string>().HasMaxLength(20);
            e.Property(x => x.Tier).HasConversion<string>().HasMaxLength(20);
            e.Property(x => x.Regularity).HasConversion<string>().HasMaxLength(20);
            e.Property(x => x.Revenue90d).HasPrecision(18, 0);
            e.Property(x => x.CustomFields).HasColumnType("jsonb");
            e.HasIndex(x => x.Code).IsUnique();
            e.HasIndex(x => x.Phone);
            e.HasIndex(x => x.Tier);
            e.HasOne(x => x.Commune).WithMany().OnDelete(DeleteBehavior.Restrict);
            e.HasOne(x => x.AssignedRep).WithMany().OnDelete(DeleteBehavior.Restrict);
            e.HasOne<AppUser>().WithMany().HasForeignKey(x => x.VerifiedById).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<AppUser>().WithMany().HasForeignKey(x => x.CreatedById).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<Outlet>().WithMany().HasForeignKey(x => x.MergedIntoId).OnDelete(DeleteBehavior.Restrict);
            e.Property(x => x.OwnerConsentVersion).HasMaxLength(20);
            e.HasIndex(x => new { x.CreatedById, x.ClientId }).IsUnique().HasFilter("\"ClientId\" IS NOT NULL");
            e.HasOne<Photo>().WithMany().HasForeignKey(x => x.FrontPhotoId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<AppUser>().WithMany().HasForeignKey(x => x.OwnerConsentById).OnDelete(DeleteBehavior.Restrict);
            e.HasIndex(x => new { x.Latitude, x.Longitude });
            e.HasIndex(x => x.LifecycleStage);
        });

        b.Entity<Distributor>(e =>
        {
            e.Property(x => x.Name).HasMaxLength(100);
            e.Property(x => x.Address).HasMaxLength(300);
            e.Property(x => x.ContactName).HasMaxLength(100);
            e.Property(x => x.Phone).HasMaxLength(20);
            e.Property(x => x.LicenseNo).HasMaxLength(50);
            e.Property(x => x.LicensePhotoPath).HasMaxLength(200);
            e.Property(x => x.Note).HasMaxLength(500);
            e.Property(x => x.Status).HasConversion<string>().HasMaxLength(20);
            e.HasIndex(x => x.Name).IsUnique();
            e.HasIndex(x => new { x.BranchId, x.Status });
            e.HasOne(x => x.Branch).WithMany().OnDelete(DeleteBehavior.Restrict);
            e.HasOne(x => x.Province).WithMany().OnDelete(DeleteBehavior.Restrict);
        });

        b.Entity<DistributorWarehouse>(e =>
        {
            e.Property(x => x.Name).HasMaxLength(100);
            e.Property(x => x.Address).HasMaxLength(300);
            e.HasOne(x => x.Distributor).WithMany(x => x.Warehouses).OnDelete(DeleteBehavior.Restrict);
        });

        b.Entity<DistributorOpeningStock>(e =>
        {
            e.HasIndex(x => new { x.DistributorId, x.ProductId, x.AsOf }).IsUnique();
            e.HasOne(x => x.Distributor).WithMany().OnDelete(DeleteBehavior.Restrict);
            e.HasOne(x => x.Product).WithMany().OnDelete(DeleteBehavior.Restrict);
        });

        b.Entity<DistributorShipment>(e =>
        {
            e.Property(x => x.CompanyDocNo).HasMaxLength(40);
            e.Property(x => x.PhotoPath).HasMaxLength(200);
            e.HasIndex(x => new { x.DistributorId, x.ShippedOn });
            e.HasOne(x => x.Distributor).WithMany().OnDelete(DeleteBehavior.Restrict);
            e.HasOne<AppUser>().WithMany().HasForeignKey(x => x.CreatedById).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<AppUser>().WithMany().HasForeignKey(x => x.DeletedById).OnDelete(DeleteBehavior.Restrict);
        });
        b.Entity<DistributorShipmentLine>(e =>
        {
            e.HasIndex(x => new { x.DistributorShipmentId, x.ProductId }).IsUnique();
            e.HasOne(x => x.Product).WithMany().OnDelete(DeleteBehavior.Restrict);
        });

        b.Entity<DistributorSalesReport>(e =>
        {
            e.Property(x => x.PhotoPath).HasMaxLength(200);
            e.HasIndex(x => new { x.DistributorId, x.ToDate });
            e.HasOne(x => x.Distributor).WithMany().OnDelete(DeleteBehavior.Restrict);
            e.HasOne<AppUser>().WithMany().HasForeignKey(x => x.CreatedById).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<AppUser>().WithMany().HasForeignKey(x => x.DeletedById).OnDelete(DeleteBehavior.Restrict);
        });
        b.Entity<DistributorSalesReportLine>(e =>
        {
            e.HasIndex(x => new { x.DistributorSalesReportId, x.ProductId }).IsUnique();
            e.HasOne(x => x.Product).WithMany().OnDelete(DeleteBehavior.Restrict);
        });

        b.Entity<Photo>(e =>
        {
            e.Property(x => x.Kind).HasConversion<string>().HasMaxLength(20);
            e.Property(x => x.RelativePath).HasMaxLength(200);
            e.Property(x => x.ContentType).HasMaxLength(40);
            e.Property(x => x.ThumbRelativePath).HasMaxLength(200);
            e.HasIndex(x => new { x.RepId, x.BusinessDate });
            e.HasIndex(x => new { x.RepId, x.Hash });
            e.HasOne<AppUser>().WithMany().HasForeignKey(x => x.RepId).OnDelete(DeleteBehavior.Restrict);
        });

        b.Entity<StockReceipt>(e =>
        {
            e.Property(x => x.DocumentNo).HasMaxLength(40);
            e.Property(x => x.DeviceId).HasMaxLength(64);
            e.Property(x => x.Note).HasMaxLength(500);
            e.Property(x => x.CheckNote).HasMaxLength(500);
            e.Property(x => x.CheckStatus).HasConversion<string>().HasMaxLength(20);
            e.HasIndex(x => new { x.RepId, x.ClientId }).IsUnique();
            e.HasIndex(x => new { x.RepId, x.BusinessDate });
            e.HasIndex(x => x.CheckStatus);
            e.HasIndex(x => new { x.DistributorId, x.BusinessDate });
            e.HasOne(x => x.Rep).WithMany().HasForeignKey(x => x.RepId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne(x => x.Distributor).WithMany().OnDelete(DeleteBehavior.Restrict);
            e.HasOne(x => x.DistributorWarehouse).WithMany().OnDelete(DeleteBehavior.Restrict);
            e.HasOne(x => x.DocumentPhoto).WithMany().HasForeignKey(x => x.DocumentPhotoId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<AppUser>().WithMany().HasForeignKey(x => x.CheckedById).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<AppUser>().WithMany().HasForeignKey(x => x.DeletedById).OnDelete(DeleteBehavior.Restrict);
        });
        b.Entity<StockReceiptLine>(e =>
        {
            e.HasIndex(x => new { x.StockReceiptId, x.ProductId }).IsUnique();
            e.ToTable(t => t.HasCheckConstraint("CK_StockReceiptLine_Quantity", "\"Quantity\" > 0"));
            e.HasOne(x => x.StockReceipt).WithMany(x => x.Lines).OnDelete(DeleteBehavior.Restrict);
            e.HasOne(x => x.Product).WithMany().OnDelete(DeleteBehavior.Restrict);
        });

        b.Entity<StockAdjustment>(e =>
        {
            e.Property(x => x.Note).HasMaxLength(500);
            e.Property(x => x.Reason).HasConversion<string>().HasMaxLength(20);
            e.HasIndex(x => new { x.RepId, x.ClientId }).IsUnique();
            e.HasIndex(x => new { x.RepId, x.BusinessDate });
            e.HasOne(x => x.Rep).WithMany().HasForeignKey(x => x.RepId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<AppUser>().WithMany().HasForeignKey(x => x.CreatedById).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<AppUser>().WithMany().HasForeignKey(x => x.DeletedById).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<MonthlySettlement>().WithMany().HasForeignKey(x => x.MonthlySettlementId).OnDelete(DeleteBehavior.Restrict);
        });
        b.Entity<StockAdjustmentLine>(e =>
        {
            e.HasIndex(x => new { x.StockAdjustmentId, x.ProductId }).IsUnique();
            e.ToTable(t => t.HasCheckConstraint("CK_StockAdjustmentLine_Quantity", "\"Quantity\" <> 0"));
            e.HasOne(x => x.StockAdjustment).WithMany(x => x.Lines).OnDelete(DeleteBehavior.Restrict);
            e.HasOne(x => x.Product).WithMany().OnDelete(DeleteBehavior.Restrict);
        });

        b.Entity<WeeklyPlan>(e =>
        {
            e.Property(x => x.Status).HasConversion<string>().HasMaxLength(20);
            e.Property(x => x.SubmittedSnapshot).HasColumnType("jsonb");
            e.HasIndex(x => new { x.RepId, x.WeekStart }).IsUnique();
            e.HasIndex(x => x.WeekStart);
            e.ToTable(t => t.HasCheckConstraint("CK_WeeklyPlan_WeekStart_Monday", "EXTRACT(ISODOW FROM \"WeekStart\") = 1"));
            e.HasOne(x => x.Rep).WithMany().HasForeignKey(x => x.RepId).OnDelete(DeleteBehavior.Restrict);
        });
        b.Entity<PlanDay>(e =>
        {
            e.Property(x => x.DayType).HasConversion<string>().HasMaxLength(20);
            e.HasIndex(x => new { x.WeeklyPlanId, x.Date }).IsUnique();
            e.HasOne(x => x.WeeklyPlan).WithMany(x => x.Days).OnDelete(DeleteBehavior.Cascade);
        });
        b.Entity<PlanDayCommune>(e =>
        {
            e.HasIndex(x => new { x.PlanDayId, x.CommuneId }).IsUnique();
            e.HasIndex(x => x.CommuneId);
            e.HasOne(x => x.PlanDay).WithMany(x => x.Communes).OnDelete(DeleteBehavior.Cascade);
            e.HasOne(x => x.Commune).WithMany().OnDelete(DeleteBehavior.Restrict);
        });
        b.Entity<PlanDayOutlet>(e =>
        {
            e.HasIndex(x => new { x.PlanDayId, x.OutletId }).IsUnique();
            e.HasOne(x => x.PlanDay).WithMany(x => x.Outlets).OnDelete(DeleteBehavior.Cascade);
            e.HasOne(x => x.Outlet).WithMany().OnDelete(DeleteBehavior.Restrict);
        });

        b.Entity<Visit>(e =>
        {
            e.Property(x => x.DeviceId).HasMaxLength(64);
            e.Property(x => x.Note).HasMaxLength(500);
            e.Property(x => x.Explanation).HasMaxLength(1000);
            e.Property(x => x.CancelReason).HasMaxLength(500);
            e.Property(x => x.Result).HasConversion<string>().HasMaxLength(20);
            e.Property(x => x.EntryMode).HasConversion<string>().HasMaxLength(20);
            e.Property(x => x.Status).HasConversion<string>().HasMaxLength(20);
            e.Property(x => x.NeedsFixReason).HasConversion<string>().HasMaxLength(30);
            e.Property(x => x.Flags).HasConversion<int>();
            e.Property(x => x.TotalAmount).HasPrecision(18, 0);
            e.HasIndex(x => new { x.RepId, x.ClientId }).IsUnique();
            e.HasIndex(x => new { x.RepId, x.BusinessDate });
            e.HasIndex(x => new { x.OutletId, x.VisitedAtUtc });
            e.HasIndex(x => x.BusinessDate);   // M6: dashboard, KPI theo kỳ
            e.HasIndex(x => x.ReceivedAtUtc);  // M6: bảng tin theo giờ máy chủ nhận
            e.HasOne(x => x.Rep).WithMany().HasForeignKey(x => x.RepId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne(x => x.Outlet).WithMany().OnDelete(DeleteBehavior.Restrict);
            e.HasOne(x => x.NoSaleReason).WithMany().OnDelete(DeleteBehavior.Restrict);
            e.HasOne(x => x.Photo).WithMany().HasForeignKey(x => x.PhotoId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<AppUser>().WithMany().HasForeignKey(x => x.CancelledById).OnDelete(DeleteBehavior.Restrict);
        });
        b.Entity<VisitLine>(e =>
        {
            e.Property(x => x.UnitPrice).HasPrecision(18, 0);
            e.Property(x => x.Amount).HasPrecision(18, 0);
            e.HasIndex(x => new { x.VisitId, x.ProductId }).IsUnique();
            e.HasIndex(x => x.ProductId);
            e.ToTable(t => t.HasCheckConstraint("CK_VisitLine_Quantity", "\"Quantity\" > 0"));
            e.HasOne(x => x.Visit).WithMany(x => x.Lines).OnDelete(DeleteBehavior.Restrict);
            e.HasOne(x => x.Product).WithMany().OnDelete(DeleteBehavior.Restrict);
        });
        b.Entity<VisitFeedback>(e =>
        {
            e.Property(x => x.Feedback).HasConversion<string>().HasMaxLength(20);
            e.HasIndex(x => new { x.VisitId, x.ProductId }).IsUnique();
            e.HasIndex(x => x.ProductId);
            e.HasOne(x => x.Visit).WithMany(x => x.Feedback).OnDelete(DeleteBehavior.Cascade);
            e.HasOne<Product>().WithMany().HasForeignKey(x => x.ProductId).OnDelete(DeleteBehavior.Restrict);
        });

        b.Entity<DayClose>(e =>
        {
            e.Property(x => x.Summary).HasColumnType("jsonb");
            e.HasIndex(x => new { x.RepId, x.BusinessDate }).IsUnique();
            e.HasOne<AppUser>().WithMany().HasForeignKey(x => x.RepId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<Photo>().WithMany().HasForeignKey(x => x.SignaturePhotoId).OnDelete(DeleteBehavior.Restrict);
        });

        b.Entity<LocationPing>(e =>
        {
            e.Property(x => x.Source).HasConversion<string>().HasMaxLength(20);
            e.HasIndex(x => new { x.RepId, x.AtUtc });
            e.HasIndex(x => x.AtUtc); // M6: dọn điểm vị trí quá hạn lưu (BR-126)
            e.HasOne<AppUser>().WithMany().HasForeignKey(x => x.RepId).OnDelete(DeleteBehavior.Restrict);
        });

        b.Entity<UserPreference>(e =>
        {
            e.Property(x => x.Key).HasMaxLength(60);
            e.Property(x => x.Value).HasMaxLength(400);
            e.HasIndex(x => new { x.UserId, x.Key }).IsUnique();
            e.HasOne<AppUser>().WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
        });

        b.Entity<SavedReport>(e =>
        {
            e.Property(x => x.Name).HasMaxLength(100);
            e.Property(x => x.Definition).HasColumnType("jsonb");
            e.HasIndex(x => new { x.OwnerId, x.Name }).IsUnique();
            e.HasOne<AppUser>().WithMany().HasForeignKey(x => x.OwnerId).OnDelete(DeleteBehavior.Cascade);
        });

        b.Entity<OutletChangeRequest>(e =>
        {
            e.Property(x => x.Changes).HasColumnType("jsonb");
            e.Property(x => x.Status).HasConversion<string>().HasMaxLength(20);
            e.Property(x => x.ReviewNote).HasMaxLength(500);
            e.Property(x => x.Kind).HasConversion<string>().HasMaxLength(20); // dòng cũ là Edit (migration M5Supervision)
            e.Property(x => x.Reason).HasMaxLength(500);
            e.HasOne<Photo>().WithMany().HasForeignKey(x => x.PhotoId).OnDelete(DeleteBehavior.Restrict);
            e.HasIndex(x => new { x.OutletId, x.Status });
            e.HasOne(x => x.Outlet).WithMany().OnDelete(DeleteBehavior.Restrict);
            e.HasOne<AppUser>().WithMany().HasForeignKey(x => x.RequestedById).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<AppUser>().WithMany().HasForeignKey(x => x.ReviewedById).OnDelete(DeleteBehavior.Restrict);
        });

        b.Entity<LegacyMonthlySale>(e =>
        {
            e.HasIndex(x => new { x.OutletId, x.Month });
            e.HasOne(x => x.Outlet).WithMany().OnDelete(DeleteBehavior.Restrict);
            e.HasOne<Product>().WithMany().HasForeignKey(x => x.ProductId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<ImportBatch>().WithMany().HasForeignKey(x => x.ImportBatchId).OnDelete(DeleteBehavior.Restrict);
        });

        b.Entity<ImportBatch>(e =>
        {
            e.Property(x => x.Kind).HasConversion<string>().HasMaxLength(30);
            e.Property(x => x.FileName).HasMaxLength(200);
            AsJson(e.Property(x => x.Options));
            AsJson(e.Property(x => x.Columns));
            AsJson(e.Property(x => x.Rows));
            e.HasOne<AppUser>().WithMany().HasForeignKey(x => x.CreatedById).OnDelete(DeleteBehavior.Restrict);
        });

        b.Entity<NoSaleReason>(e =>
        {
            e.Property(x => x.Name).HasMaxLength(100);
            e.HasIndex(x => x.Name).IsUnique();
        });

        b.Entity<QuickNote>(e =>
        {
            e.Property(x => x.Text).HasMaxLength(100);
            e.HasIndex(x => x.Text).IsUnique();
        });

        b.Entity<Setting>(e =>
        {
            e.HasKey(x => x.Key);
            e.Property(x => x.Key).HasMaxLength(80);
            e.Property(x => x.Value).HasMaxLength(400);
            e.Property(x => x.Label).HasMaxLength(200);
        });

        b.Entity<UserPermission>(e =>
        {
            e.Property(x => x.Permission).HasMaxLength(40);
            e.Property(x => x.Reason).HasMaxLength(500);
            e.HasIndex(x => new { x.UserId, x.Permission }).IsUnique();
            e.HasOne(x => x.User).WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<AppUser>().WithMany().HasForeignKey(x => x.CreatedById).OnDelete(DeleteBehavior.Restrict);
        });

        b.Entity<Province>(e =>
        {
            e.Property(x => x.Code).HasMaxLength(10);
            e.Property(x => x.Name).HasMaxLength(100);
            e.HasIndex(x => x.Code).IsUnique();
        });

        b.Entity<Commune>(e =>
        {
            e.Property(x => x.Code).HasMaxLength(10);
            e.Property(x => x.Name).HasMaxLength(100);
            e.Property(x => x.SearchText).HasMaxLength(100);
            e.HasIndex(x => x.Code).IsUnique();
            e.HasOne(x => x.Province).WithMany(x => x.Communes).OnDelete(DeleteBehavior.Restrict);
        });

        b.Entity<CommuneAlias>(e =>
        {
            e.Property(x => x.OldName).HasMaxLength(100);
            e.Property(x => x.OldDistrict).HasMaxLength(100);
            e.HasOne(x => x.Commune).WithMany(x => x.Aliases).OnDelete(DeleteBehavior.Cascade);
        });

        b.Entity<Announcement>(e =>
        {
            e.Property(x => x.Title).HasMaxLength(120);
            e.Property(x => x.Body).HasMaxLength(4000);
            e.Property(x => x.ImagePath).HasMaxLength(200);
            e.Property(x => x.Type).HasConversion<string>().HasMaxLength(20);
            e.Property(x => x.Status).HasConversion<string>().HasMaxLength(20);
            e.HasIndex(x => new { x.Status, x.ExpiresAtUtc });
            e.HasIndex(x => new { x.ProductId, x.Type });
            e.HasOne(x => x.Product).WithMany().HasForeignKey(x => x.ProductId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<AppUser>().WithMany().HasForeignKey(x => x.CreatedById).OnDelete(DeleteBehavior.Restrict);
            e.HasMany(x => x.Branches).WithOne().HasForeignKey(x => x.AnnouncementId).OnDelete(DeleteBehavior.Cascade);
        });
        b.Entity<AnnouncementBranch>(e =>
        {
            e.HasKey(x => new { x.AnnouncementId, x.BranchId });
            e.HasOne<Branch>().WithMany().HasForeignKey(x => x.BranchId).OnDelete(DeleteBehavior.Restrict);
        });
        b.Entity<AnnouncementRead>(e =>
        {
            e.HasIndex(x => new { x.UserId, x.AnnouncementId }).IsUnique();
            e.HasIndex(x => x.AnnouncementId);
            e.HasOne<Announcement>().WithMany().HasForeignKey(x => x.AnnouncementId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<AppUser>().WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Restrict);
        });

        b.Entity<OutletHabit>(e =>
        {
            e.HasKey(x => x.OutletId);
            e.Property(x => x.ProductMix).HasColumnType("jsonb");
            e.Property(x => x.UsualQuantities).HasColumnType("jsonb");
            e.Property(x => x.AvgOrderValue).HasPrecision(18, 0);
            e.Property(x => x.SuccessRate90d).HasPrecision(5, 2);
            e.Property(x => x.Trend90dPct).HasPrecision(7, 2);
            e.Property(x => x.PreferredWeekday).HasConversion<string>().HasMaxLength(10);
            e.Property(x => x.PreferredDaypart).HasConversion<string>().HasMaxLength(10);
            e.HasOne<Outlet>().WithOne().HasForeignKey<OutletHabit>(x => x.OutletId).OnDelete(DeleteBehavior.Restrict);
        });
        b.Entity<HabitSignal>(e =>
        {
            e.Property(x => x.Kind).HasConversion<string>().HasMaxLength(20);
            e.Property(x => x.Detail).HasColumnType("jsonb");
            e.HasIndex(x => new { x.OutletId, x.ClosedOn });
            e.HasOne<Outlet>().WithMany().HasForeignKey(x => x.OutletId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<Product>().WithMany().HasForeignKey(x => x.ProductId).OnDelete(DeleteBehavior.Restrict);
        });
        b.Entity<OutletStageHistory>(e =>
        {
            e.Property(x => x.FromStage).HasConversion<string>().HasMaxLength(20);
            e.Property(x => x.ToStage).HasConversion<string>().HasMaxLength(20);
            e.Property(x => x.Reason).HasMaxLength(300);
            e.HasIndex(x => new { x.OutletId, x.ChangedAtUtc });
            e.HasOne<Outlet>().WithMany().HasForeignKey(x => x.OutletId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<AppUser>().WithMany().HasForeignKey(x => x.ChangedById).OnDelete(DeleteBehavior.Restrict);
        });

        b.Entity<KpiDefinition>(e =>
        {
            e.Property(x => x.Code).HasMaxLength(3);
            e.Property(x => x.Name).HasMaxLength(100);
            e.Property(x => x.Group).HasConversion<string>().HasMaxLength(20);
            e.Property(x => x.DefaultTarget).HasPrecision(18, 2);
            e.Property(x => x.Unit).HasMaxLength(20);
            e.HasIndex(x => x.Code).IsUnique();
        });
        b.Entity<KpiTarget>(e =>
        {
            e.Property(x => x.KpiCode).HasMaxLength(3);
            e.Property(x => x.Target).HasPrecision(18, 2);
            e.HasIndex(x => new { x.RepId, x.Year, x.Month, x.KpiCode }).IsUnique();
            e.HasOne<AppUser>().WithMany().HasForeignKey(x => x.RepId).OnDelete(DeleteBehavior.Restrict);
        });
        b.Entity<KpiResult>(e =>
        {
            e.Property(x => x.KpiCode).HasMaxLength(3);
            e.Property(x => x.Actual).HasPrecision(18, 2);
            e.Property(x => x.Target).HasPrecision(18, 2);
            e.Property(x => x.Score).HasPrecision(6, 2);
            e.Property(x => x.TargetSource).HasMaxLength(30);
            e.Property(x => x.MissingReason).HasMaxLength(30);
            e.HasIndex(x => new { x.RepId, x.Year, x.Month, x.KpiCode }).IsUnique();
            e.HasIndex(x => new { x.Year, x.Month });
            e.HasOne<AppUser>().WithMany().HasForeignKey(x => x.RepId).OnDelete(DeleteBehavior.Restrict);
        });
        b.Entity<KpiMonthlyScore>(e =>
        {
            e.Property(x => x.TotalScore).HasPrecision(6, 2);
            e.Property(x => x.Grade).HasMaxLength(1);
            e.Property(x => x.GroupScores).HasColumnType("jsonb");
            e.HasIndex(x => new { x.RepId, x.Year, x.Month }).IsUnique();
            e.HasIndex(x => new { x.Year, x.Month });
            e.HasOne<AppUser>().WithMany().HasForeignKey(x => x.RepId).OnDelete(DeleteBehavior.Restrict);
        });
        b.Entity<TravelDaySummary>(e =>
        {
            e.HasIndex(x => new { x.RepId, x.BusinessDate }).IsUnique();
            e.HasOne<AppUser>().WithMany().HasForeignKey(x => x.RepId).OnDelete(DeleteBehavior.Restrict);
        });

        b.Entity<JobRun>(e =>
        {
            e.Property(x => x.Name).HasMaxLength(80);
            e.Property(x => x.Status).HasConversion<string>().HasMaxLength(20);
            e.Property(x => x.Error).HasMaxLength(2000);
            e.HasIndex(x => new { x.Name, x.BusinessDate }).IsUnique();
        });

        b.Entity<MonthSession>(e =>
        {
            e.Property(x => x.Status).HasConversion<string>().HasMaxLength(10);
            e.Property(x => x.ReviewJson).HasColumnType("jsonb");
            e.HasIndex(x => new { x.Year, x.Month }).IsUnique();
            e.Ignore(x => x.FirstDay);
            e.Ignore(x => x.LastDay);
        });
        b.Entity<SessionDirective>(e =>
        {
            e.Property(x => x.Text).HasMaxLength(200);
            e.Property(x => x.OwnerRole).HasMaxLength(20);
            e.Property(x => x.Metric).HasMaxLength(60);
            e.Property(x => x.TargetValue).HasPrecision(18, 2);
            e.Property(x => x.ActualValue).HasPrecision(18, 2);
            e.HasIndex(x => new { x.SessionId, x.Order }).IsUnique();
            e.HasOne(x => x.Session).WithMany(x => x.Directives).HasForeignKey(x => x.SessionId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<Branch>().WithMany().HasForeignKey(x => x.OwnerBranchId).OnDelete(DeleteBehavior.Restrict);
            e.ToTable(t => t.HasCheckConstraint("CK_SessionDirective_Order", "\"Order\" BETWEEN 1 AND 5"));
        });
        b.Entity<SessionAck>(e =>
        {
            e.HasKey(x => new { x.SessionId, x.RepId });
            e.HasOne<MonthSession>().WithMany().HasForeignKey(x => x.SessionId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<AppUser>().WithMany().HasForeignKey(x => x.RepId).OnDelete(DeleteBehavior.Restrict);
        });
        b.Entity<SessionOpeningStock>(e =>
        {
            e.HasIndex(x => new { x.SessionId, x.RepId, x.ProductId }).IsUnique();
            e.HasOne<MonthSession>().WithMany().HasForeignKey(x => x.SessionId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<AppUser>().WithMany().HasForeignKey(x => x.RepId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<Product>().WithMany().HasForeignKey(x => x.ProductId).OnDelete(DeleteBehavior.Restrict);
        });
        b.Entity<MonthClose>(e =>
        {
            e.Property(x => x.Status).HasConversion<string>().HasMaxLength(10);
            e.Property(x => x.CloseNote).HasMaxLength(500);
            e.Property(x => x.ReopenReason).HasMaxLength(500);
            e.Property(x => x.Snapshot).HasColumnType("jsonb");
            e.Property(x => x.ExcelPath).HasMaxLength(260);
            e.HasIndex(x => new { x.Year, x.Month }).IsUnique();
        });

        b.Entity<StockCount>(e =>
        {
            e.HasIndex(x => new { x.RepId, x.Year, x.Month }).IsUnique();
            e.HasOne(x => x.Rep).WithMany().OnDelete(DeleteBehavior.Restrict);
            e.HasOne<Photo>().WithMany().HasForeignKey(x => x.SignaturePhotoId).OnDelete(DeleteBehavior.Restrict);
        });
        b.Entity<StockCountLine>(e =>
        {
            e.HasIndex(x => new { x.StockCountId, x.ProductId }).IsUnique();
            e.HasOne(x => x.StockCount).WithMany(x => x.Lines).OnDelete(DeleteBehavior.Cascade);
            e.HasOne(x => x.Product).WithMany().OnDelete(DeleteBehavior.Restrict);
        });

        b.Entity<MonthlySettlement>(e =>
        {
            e.Property(x => x.Status).HasConversion<string>().HasMaxLength(12);
            e.Property(x => x.TotalRevenue).HasColumnType("decimal(18,0)");
            e.Property(x => x.Explanation).HasMaxLength(1000);
            e.Property(x => x.ApprovedLinesHash).HasMaxLength(64);
            e.HasIndex(x => new { x.RepId, x.Year, x.Month }).IsUnique();
            e.HasIndex(x => new { x.Year, x.Month, x.Status });
            e.HasOne(x => x.Rep).WithMany().OnDelete(DeleteBehavior.Restrict);
            e.HasOne<Photo>().WithMany().HasForeignKey(x => x.RepSignaturePhotoId).OnDelete(DeleteBehavior.Restrict);
        });
        b.Entity<MonthlySettlementLine>(e =>
        {
            e.Ignore(x => x.Remaining);
            e.HasIndex(x => new { x.MonthlySettlementId, x.ProductId }).IsUnique();
            e.HasOne(x => x.MonthlySettlement).WithMany(x => x.Lines).OnDelete(DeleteBehavior.Cascade);
            e.HasOne(x => x.Product).WithMany().OnDelete(DeleteBehavior.Restrict);
        });

        b.Entity<ReportTemplate>(e =>
        {
            e.HasKey(x => x.Kind);
            e.Property(x => x.Kind).HasMaxLength(30);
            e.Property(x => x.Definition).HasColumnType("jsonb");
        });
        b.Entity<SignedReport>(e =>
        {
            e.Property(x => x.Kind).HasConversion<string>().HasMaxLength(20);
            e.Property(x => x.ScanPath).HasMaxLength(260);
            e.HasIndex(x => new { x.Year, x.Month, x.Kind, x.RepId });
            // Mỗi chuyên viên × tháng × loại chỉ một bản đang dùng; bản cũ xóa mềm
            e.HasIndex(x => new { x.RepId, x.Year, x.Month, x.Kind }).IsUnique().HasFilter("\"IsDeleted\" = false");
            e.HasOne(x => x.Rep).WithMany().OnDelete(DeleteBehavior.Restrict);
            e.HasOne<Distributor>().WithMany().HasForeignKey(x => x.DistributorId).OnDelete(DeleteBehavior.Restrict);
        });
        b.Entity<MonthlyMarketNote>(e =>
        {
            e.HasIndex(x => new { x.RepId, x.Year, x.Month }).IsUnique();
            e.HasOne<AppUser>().WithMany().HasForeignKey(x => x.RepId).OnDelete(DeleteBehavior.Restrict);
        });

        b.Entity<SupplementRequest>(e =>
        {
            e.Property(x => x.CheckCode).HasConversion<string>().HasMaxLength(30);
            e.Property(x => x.Status).HasConversion<string>().HasMaxLength(12);
            e.Property(x => x.EntityType).HasMaxLength(40);
            e.Property(x => x.EntityId).HasMaxLength(40);
            e.Property(x => x.Subject).HasMaxLength(200);
            e.Property(x => x.Message).HasMaxLength(500);
            e.Property(x => x.ResponseNote).HasMaxLength(500);
            e.Property(x => x.ReturnNote).HasMaxLength(500);
            e.HasIndex(x => new { x.RepId, x.Status });
            // Mỗi chứng từ chỉ một yêu cầu đang mở; có RepId vì ngày, tuần, tháng (C4, C5, C7–C9) trùng khóa giữa các chuyên viên
            e.HasIndex(x => new { x.RepId, x.CheckCode, x.EntityType, x.EntityId }).IsUnique().HasFilter("\"Status\" IN ('Open','Responded','Returned')");
            e.HasOne(x => x.Rep).WithMany().OnDelete(DeleteBehavior.Restrict);
            e.HasOne<Photo>().WithMany().HasForeignKey(x => x.ResponsePhotoId).OnDelete(DeleteBehavior.Restrict);
        });

        b.Entity<SalesCube>(e =>
        {
            e.Property(x => x.OutletType).HasConversion<string>().HasMaxLength(20);
            e.Property(x => x.Revenue).HasPrecision(18, 0);
            e.HasIndex(x => new { x.Date, x.RepId, x.ProductId, x.OutletType, x.IsLegacy }).IsUnique();
            e.HasIndex(x => new { x.ProductId, x.Date });
            e.HasOne<AppUser>().WithMany().HasForeignKey(x => x.RepId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<Product>().WithMany().HasForeignKey(x => x.ProductId).OnDelete(DeleteBehavior.Restrict);
        });

        b.Entity<Forecast>(e =>
        {
            e.Property(x => x.Model).HasMaxLength(20);
            e.HasIndex(x => new { x.RunDate, x.ProductId, x.RepId, x.WeekStart }).IsUnique();
            e.HasIndex(x => x.WeekStart);
            e.HasOne<AppUser>().WithMany().HasForeignKey(x => x.RepId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<Product>().WithMany().HasForeignKey(x => x.ProductId).OnDelete(DeleteBehavior.Restrict);
        });
        b.Entity<ForecastAccuracy>(e =>
        {
            e.Property(x => x.Scope).HasMaxLength(80);
            e.HasIndex(x => new { x.WeekStart, x.Scope }).IsUnique();
            e.HasIndex(x => new { x.Scope, x.WeekStart });
        });

        b.Entity<Segment>(e =>
        {
            e.Property(x => x.Name).HasMaxLength(60);
            e.Property(x => x.Description).HasMaxLength(200);
            e.HasIndex(x => x.Name).IsUnique();
        });
        b.Entity<OutletSegment>(e =>
        {
            e.HasIndex(x => new { x.OutletId, x.Year, x.Month }).IsUnique();
            e.HasIndex(x => new { x.Year, x.Month });
            e.HasOne<Outlet>().WithMany().HasForeignKey(x => x.OutletId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne(x => x.Segment).WithMany().OnDelete(DeleteBehavior.Restrict);
        });

        b.Entity<ChurnScore>(e =>
        {
            e.Property(x => x.Method).HasMaxLength(10);
            e.HasIndex(x => new { x.OutletId, x.AsOf }).IsUnique();
            e.HasIndex(x => x.AsOf);
            e.HasOne<Outlet>().WithMany().HasForeignKey(x => x.OutletId).OnDelete(DeleteBehavior.Restrict);
        });

        b.Entity<ArchiveVault>(e =>
        {
            e.Property(x => x.Id).ValueGeneratedNever();
            e.ToTable(t => t.HasCheckConstraint("CK_ArchiveVaults_Singleton", "\"Id\" = 1"));
        });
        b.Entity<ArchivePackage>(e =>
        {
            e.Property(x => x.PeriodKind).HasConversion<string>().HasMaxLength(10);
            e.Property(x => x.FilePath).HasMaxLength(200);
            e.Property(x => x.ContentSha256).HasMaxLength(64);
            e.Property(x => x.CipherSha256).HasMaxLength(64);
            e.HasIndex(x => x.PackageGuid).IsUnique();
            // Mỗi kỳ + phạm vi chỉ một gói đang hiệu lực; toàn phòng (BranchId null) cũng tính là một phạm vi
            e.HasIndex(x => new { x.PeriodKind, x.PeriodStart, x.BranchId }).IsUnique().AreNullsDistinct(false).HasFilter("\"SupersededAtUtc\" IS NULL");
            e.HasOne(x => x.Branch).WithMany().HasForeignKey(x => x.BranchId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne(x => x.CreatedBy).WithMany().HasForeignKey(x => x.CreatedById).OnDelete(DeleteBehavior.Restrict);
        });
        b.Entity<ArchiveAccess>(e =>
        {
            e.HasOne<ArchivePackage>().WithMany().HasForeignKey(x => x.PackageId).OnDelete(DeleteBehavior.Restrict);
            e.Property(x => x.Kind).HasConversion<string>().HasMaxLength(20);
            e.HasIndex(x => new { x.PackageId, x.AtUtc });
            e.HasOne<AppUser>().WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Restrict);
        });

        b.Entity<RoleDefaultGrant>(e =>
        {
            e.HasKey(x => new { x.Role, x.Permission });
            e.Property(x => x.Role).HasMaxLength(40);
            e.Property(x => x.Permission).HasMaxLength(60);
        });
        b.Entity<UserSession>(e =>
        {
            e.Property(x => x.DeviceLabel).HasMaxLength(80);
            e.HasIndex(x => new { x.UserId, x.RevokedAtUtc });
            e.HasOne<AppUser>().WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
        });
        b.Entity<AuditLog>(e =>
        {
            e.Property(x => x.Entity).HasMaxLength(80);
            e.Property(x => x.Key).HasMaxLength(120);
            e.Property(x => x.Action).HasConversion<string>().HasMaxLength(10);
            e.Property(x => x.OldValues).HasColumnType("jsonb");
            e.Property(x => x.NewValues).HasColumnType("jsonb");
            e.Property(x => x.Reason).HasMaxLength(500);
            // Chuỗi băm do trigger PostgreSQL tính (Task 3 M8): EF không gửi giá trị, đọc lại sau khi thêm
            e.Property(x => x.PrevHash).HasMaxLength(64).ValueGeneratedOnAdd();
            e.Property(x => x.Hash).HasMaxLength(64).ValueGeneratedOnAdd();
            e.HasIndex(x => x.AtUtc);
            e.HasIndex(x => new { x.Entity, x.Key });
        });
    }

    /// <summary>Cột jsonb chứa cả đối tượng. Sửa bên trong thì phải đánh dấu IsModified, EF chỉ so tham chiếu.</summary>
    private static void AsJson<T>(PropertyBuilder<T> p) where T : class => p.HasColumnType("jsonb").HasConversion(
        v => JsonSerializer.Serialize(v, JsonSerializerOptions.Default), v => JsonSerializer.Deserialize<T>(v, JsonSerializerOptions.Default)!,
        new ValueComparer<T>((x, y) => ReferenceEquals(x, y), v => v.GetHashCode()));
}
