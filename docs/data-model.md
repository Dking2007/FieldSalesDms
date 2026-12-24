# Mô hình dữ liệu

## Bảng thuật ngữ (code dùng tiếng Anh, giao diện tiếng Việt)
| Tiếng Việt | Code |
|---|---|
| Trưởng phòng | `Admin` |
| Chuyên viên kỹ thuật & giám sát | `Supervisor` |
| Bộ phận tổng hợp | `Analyst` |
| Chuyên viên bán hàng | `Rep` |
| Phân hiệu (tỉnh) | `Branch` |
| Tỉnh / Xã-phường | `Province` / `Commune` |
| Nhà phân phối (đại lý cấp 1) | `Distributor` |
| Kho của nhà phân phối | `DistributorWarehouse` |
| Phần bán gắn với lần nhập (truy xuất hàng) | `LotAllocation` |
| Phiếu công ty xuất cho nhà phân phối | `DistributorShipment`, `DistributorShipmentLine` |
| Báo cáo bán ra của nhà phân phối | `DistributorSalesReport`, `DistributorSalesReportLine` |
| Mẫu báo cáo tùy chọn | `SavedReport` |
| Sản phẩm | `Product` |
| Điểm bán (khách hàng) | `Outlet` |
| Hạng điểm bán | `OutletTier` |
| Kế hoạch tuần | `WeeklyPlan`, `PlanDay`, `PlanDayCommune`, `PlanDayOutlet` |
| Phiếu nhận hàng | `StockReceipt`, `StockReceiptLine` |
| Phiếu điều chỉnh tồn | `StockAdjustment`, `StockAdjustmentLine` |
| Phiếu đơn (lượt ghé thăm kèm đơn bán) | `Visit`, `VisitLine` |
| Phản hồi về sản phẩm mới | `VisitFeedback` |
| Chốt ngày | `DayClose` |
| Kiểm kê cuối tháng | `StockCount`, `StockCountLine` |
| Đối chiếu tháng | `MonthlySettlement`, `MonthlySettlementLine` |
| Yêu cầu bổ sung | `SupplementRequest` |
| Chốt sổ tháng | `MonthClose` |
| Thông báo | `Announcement` |
| Đề xuất sửa điểm bán | `OutletChangeRequest` |
| Câu ghi chú nhanh | `QuickNote` |
| Trường tùy biến | `CustomFieldDefinition` |
| KPI | `KpiDefinition`, `KpiTarget`, `KpiResult`, `KpiMonthlyScore` |
| Điểm vị trí | `LocationPing` |
| Nhật ký | `AuditLog` |

## Sơ đồ quan hệ (phần chính)
```mermaid
erDiagram
  Province ||--o{ Commune : has
  Province ||--o{ Branch : has
  Branch ||--o{ Distributor : has
  Branch ||--o{ AppUser : employs
  Commune ||--o{ Outlet : contains
  AppUser ||--o{ Outlet : "assigned rep"
  AppUser ||--o{ WeeklyPlan : submits
  WeeklyPlan ||--o{ PlanDay : has
  PlanDay ||--o{ PlanDayCommune : covers
  PlanDay ||--o{ PlanDayOutlet : targets
  Distributor ||--|{ DistributorWarehouse : has
  DistributorWarehouse ||--o{ StockReceipt : "picked up at"
  StockReceiptLine ||--o{ LotAllocation : "sold from"
  Distributor ||--o{ DistributorShipment : receives
  Distributor ||--o{ DistributorSalesReport : reports
  AppUser ||--o{ StockReceipt : reports
  StockReceipt ||--o{ StockReceiptLine : has
  AppUser ||--o{ StockAdjustment : for
  StockAdjustment ||--o{ StockAdjustmentLine : has
  AppUser ||--o{ Visit : makes
  Outlet ||--o{ Visit : at
  Visit ||--o{ VisitLine : has
  Product ||--o{ VisitLine : sold
  AppUser ||--o{ DayClose : closes
  AppUser ||--o{ StockCount : counts
  AppUser ||--o{ MonthlySettlement : settles
  MonthlySettlement ||--o{ MonthlySettlementLine : has
  AppUser ||--o{ SupplementRequest : receives
```

## Các bảng
Mọi bảng đều có `Id` (int; riêng người dùng là `Guid`) và `CreatedAt`/`UpdatedAt` (UTC). Trong code các cột mốc thời gian có hậu tố `Utc` (`CreatedAtUtc`); tên ở đây là tên gốc. Bảng chứng từ có thêm `IsDeleted`, `DeletedAt`, `DeletedById`.

### Danh mục (Supervisor quản lý)
**Province**: `Code` (mã hành chính), `Name`
**Commune**: `Code`, `Name`, `SearchText` (bỏ dấu), `ProvinceId`
**CommuneAlias** (tên cũ trước sáp nhập 7/2025, dùng khi import): `CommuneId`, `OldName`, `OldDistrict`
**Branch**: `Name`, `ProvinceId`, `IsActive`
**Distributor** (BR-187): `Name`, `ProvinceId`, `BranchId`, `Address`, `ContactName`, `Phone`, `Lat`, `Lng`, `LicenseNo`, `LicensePhotoPath`, `LicenseExpiresOn`, `Status` enum `Registering`/`Active`/`Suspended`/`Stopped`, `ActivatedAt`, `Note`
**DistributorWarehouse** (kho, BR-22): `DistributorId`, `Name`, `Address`, `Lat`, `Lng`, `IsActive`. Mỗi nhà phân phối có ít nhất một kho
**DistributorShipment** (công ty xuất, BR-188): `DistributorId`, `ShippedOn` (date), `CompanyDocNo`, `PhotoPath` (nullable), `CreatedById`, `CreatedAt`, `IsDeleted`; dòng `DistributorShipmentLine`: `ProductId`, `Quantity`
**DistributorSalesReport** (nhà phân phối bán ra, BR-189): `DistributorId`, `FromDate`, `ToDate`, `ReceivedOn`, `PhotoPath` (nullable), `CreatedById`, `CreatedAt`, `IsDeleted`; dòng `DistributorSalesReportLine`: `ProductId`, `Quantity`. Không lưu "phần bán cho chuyên viên": tính từ `StockReceipt` cùng kỳ. Tồn tại nhà phân phối luôn **tính** (BR-190), không lưu
**DistributorOpeningStock** (BR-184): `DistributorId`, `ProductId`, `AsOf`, `Quantity`
**SavedReport** (BR-192, M5): `Id`, `OwnerId` (FK `AppUser`, xóa người thì xóa mẫu), `Name` ≤100, unique(`OwnerId`, `Name`) (lưu cùng tên thì ghi đè), `Definition` jsonb (`SavedReportDefinition`: nút nhanh hoặc từ ngày, đến ngày; nhóm theo; cột; enum lưu bằng chữ), `CreatedAtUtc`, `UpdatedAtUtc`. Mẫu chỉ người tạo thấy
**SalesArea** (khu vực bán hàng, BR-153): `Name` (vd. "Yên Khánh – Kim Hải"), `BranchId`, `SortOrder`, `IsActive`; quan hệ n–n `SalesAreaCommune` (`SalesAreaId`, `CommuneId`)
**ReportTemplate** (excel-templates.md §4): `Kind` (PK: `MonthlySales`, `CustomerList`, `MonthSummary`), `Definition` jsonb, `UpdatedById`, `UpdatedAtUtc`; seeder thêm mẫu mặc định còn thiếu
**ImportBatch** (một file Excel đã đọc, chờ xem rồi mới ghi, BR-152, BR-184): `Kind` enum `BranchesAndAreas`/`Distributors`/`Products`/`Reps`/`LegacyOutlets`/`DistributorOpeningStock`/`DistributorShipments`, `FileName`, `CreatedById`, `CreatedAt`, `Options` jsonb, `Columns` jsonb (cột sản phẩm đã xác nhận chưa), `Rows` jsonb (giá trị, kết quả kiểm, gộp / thêm / bỏ qua), `CommittedAt` (null = chưa ghi), `CommittedCount`. Chỉ người tải lên mở được
**LegacyMonthlySale** (số liệu sổ cũ khi import, chỉ làm nền thói quen — không tính doanh số): `OutletId`, `Month`, `ProductId`, `Quantity`, `VisitCount`, `ImportBatchId`
**OutletPhotoEmbedding** (BR-162): `OutletId`, `PhotoPath`, `Vector` real[512], `Source` (`Front`, `CheckIn`), `IsReference`, `CreatedAt`
**ArchivePackage** (BR-164, M7b): `PackageGuid`, `PeriodKind` (`Month`, `Quarter`, `Year`), `PeriodStart`, `BranchId` (nullable = toàn phòng), `FilePath` (tương đối dưới `Storage:ArchivePath`, ngoài `wwwroot`), `Salt`, `KdfIterations` (PBKDF2-SHA256 600.000), `Nonce` (tiền tố nonce 4 byte của các khối), `WrappedDek` + `WrapNonce` (khóa dữ liệu bọc AES-GCM bằng khóa từ mật khẩu; thẻ GCM là phần kiểm mật khẩu), `RecoveryWrappedDek` (bọc RSA-OAEP-SHA256 bằng khóa công khai của kho), `ContentSha256` (bản rõ zip), `CipherSha256` (cả tệp mã hóa), `SizeBytes`, `FileCount`, `CreatedById`, `CreatedAtUtc`, `PasswordChangedAt`, `FailedAttempts`, `LockedUntil`, `SupersededAtUtc` (mở sổ sau khi niêm phong), `LastIntegrityCheckUtc`, `IntegrityOk`. Unique (`PeriodKind`, `PeriodStart`, `BranchId`, null coi là bằng nhau) khi `SupersededAtUtc` null. Không lưu mật khẩu, không lưu khóa dữ liệu rõ; không đánh dấu `IAudited` để khóa đã bọc không bị chép vào nhật ký.
**ArchiveAccess** (BR-165, nhật ký truy cập kho, `IAudited`): `PackageId` (null với lần tạo kho), `UserId`, `AtUtc`, `Kind` (`CreateVault`, `Seal`, `Open`, `Download`, `ChangePassword`, `FailedAttempt`, `Recover`), `Success`
**ArchiveVault** (BR-166, đúng 1 dòng `Id` = 1): `RecoveryKeyHash` + `RecoveryHashSalt` (PBKDF2-SHA256 của khóa khôi phục, so trong thời gian không đổi), `PublicKey` (RSA 3072, SPKI), `EncryptedPrivateKey` + `PrivateKeySalt` + `PrivateKeyNonce` (khóa riêng PKCS#8 mã hóa AES-GCM bằng khóa sinh từ khóa khôi phục), `KdfIterations`, `CreatedAtUtc`, `CreatedById`. Không lưu khóa khôi phục.
**SalesAreaAssignment** (BR-179..181): `SalesAreaId`, `RepId`, `Role` enum `Primary`/`Secondary`, `FromDate`, `ToDate` (nullable); mỗi khu vực tối đa 1 `Primary` đang hiệu lực; mỗi chuyên viên tối đa 1 khu vực đang hiệu lực; `Secondary` chỉ tạo được khi `AllowMultiRepPerArea` bật.

**SalesCube** (market-intelligence.md §1, M7b theo quy ước chung mục 6): `Date` (ngày nghiệp vụ), `RepId`, `ProductId`, `OutletType`, `Quantity`, `Revenue`, `OrderCount`, `OutletCount`, `IsLegacy` (sổ cũ theo tháng, `Date` = ngày 1). Không có `SalesAreaId`: khu vực là cả phòng / phân hiệu (`AppUser.BranchId` của chuyên viên) / chuyên viên (BR-222)
**Forecast**: `RunDate`, `RepId`, `ProductId`, `WeekStart`, `Horizon` (1 = tuần bắt đầu đúng ngày chạy), `Predicted`, `Low80`, `High80`, `Model`, `CreatedAtUtc`; **ForecastAccuracy**: `WeekStart`, `Scope` (`all`, `b{id}`, `r{guid}`, kèm `|p{id}`), `Mape`, `PointCount`
**OutletSegment**: `OutletId`, `Year`, `Month`, `SegmentId`, `MonthlyQty`, `CycleDays`; **Segment**: `Name`, `Description`, `Centroid` (`double[]`), `SortOrder` — không có `Strategy` (BR-220)
**ChurnScore**: `OutletId`, `AsOf`, `ComputedAtUtc`, `Probability`, `TopReasons`, `Method` (`Rule` / `Logistic`); unique (`OutletId`, `AsOf`)
**PolicySuggestion** (BR-170): **đã bỏ (BR-220)**, không tạo bảng; giữ dòng này để biết vì sao không có
**SignedReport** (bản báo cáo tháng đã ký, đóng dấu — BR-151): `RepId`, `Year`, `Month`, `Kind` enum `MonthlySales`, `CustomerList`; `ScanPath` (ảnh JPG/PNG ≤ 2 MB dưới `Storage:UploadsPath`), `DistributorId` (nullable), `UploadedById`, `UploadedAtUtc`, `IsDeleted`, `DeletedAtUtc`, `DeletedById` (tải bản mới thì xóa mềm bản cũ; unique(`RepId`, `Year`, `Month`, `Kind`) khi chưa xóa); `IMonthLocked` theo ngày cuối tháng
**MonthlyMarketNote** (BR-155): `RepId`, `Year`, `Month` unique, `Lines` text[] (tối đa 3 dòng nhận xét thị trường trên báo cáo bán hàng tháng), `UpdatedById`, `UpdatedAtUtc`; `IMonthLocked` theo ngày cuối tháng
**Product**:
- `Code` (unique), `Name`, `ShortName` (tiêu đề cột báo cáo), `Aliases` text[] (tên gọi khác khi import), `Unit` (vd. "bao", "cây"), `PackSize` (số bao/đơn vị), `Price` decimal(18,0), `ShowInReportAlways`
- `LaunchDate` (nullable), `ImagePath`, `Description`, `SellingPoints`
- `Status` enum: `Draft`, `New`, `Regular`, `StopReceiving`, `Discontinued` (BR-145); `SortOrder`, `CustomFields` jsonb

**Outlet**:
- `Code` (unique, tự sinh `DB000001`), `Name`, `OwnerName`, `Phone`, `Address`, `CommuneId`
- `Type` enum: `Wholesaler2` (đại lý cấp 2), `Grocery` (tạp hóa), `Store` (cửa hàng)
- `Latitude`, `Longitude` (nullable), `FrontPhotoPath` (M1, chưa dùng), `FrontPhotoId` (Guid?, FK `Photo`, từ M4; "có ảnh mặt tiền" = một trong hai có giá trị)
- Từ M4: `ClientId` (Guid?, unique(`CreatedById`, `ClientId`), điểm chuyên viên thêm trên điện thoại, BR-199), `CreatedById`; `OwnerConsentAtUtc`, `OwnerConsentById`, `OwnerConsentVersion` (chủ điểm đồng ý, BR-207, theo cấu hình `OutletConsentVersion`)
- `RetailLicenseNo`, `RetailLicenseExpiry` (nullable)
- `AssignedRepId`; `SecondaryPhone`; `ClosedReason`, `ClosedAt` (nullable)
- `LifecycleStage` enum: `Prospect`, `New`, `Active`, `AtRisk`, `Dormant`, `Lost`, `Closed`, `Archived` (BR-130); `FirstSaleAt`, `StageChangedAt`
- `IsVerified`, `VerifiedById`, `VerifiedAt` (BR-57); `MergedIntoId` (nullable, khi gộp trùng)
- Chỉ số do `OutletStatsJob` cập nhật (BR-103): `Tier` enum `None`, `Bronze`, `Silver`, `Gold`, `Diamond`; `Revenue90d`; `LastVisitAt`; `LastSaleAt`; `OrderCycleDays`; `NextExpectedSaleAt`; `HealthScore` (0–100), `Regularity` enum `Regular`, `Irregular`, `Random`; `PendingStage` + `PendingSince` (chống nhảy giai đoạn, BR-160)
- `SearchText` (bỏ dấu, viết thường — BR-92), `CreatedById`, `CustomFields` jsonb
- Tên cột giờ có hậu tố `Utc` (`FirstSaleAtUtc`, `StageChangedAtUtc`, `LastVisitAtUtc`, `LastSaleAtUtc`, `PendingSinceUtc`); `HealthScore` là `int?` (null = chưa có đơn); `NextExpectedSaleAt` là `DateOnly?`
- Từ M5 (job ghi): `ComebackUntil` (DateOnly?, nhãn "Quay lại" tới ngày này), `HasCurrentNewProduct` (đã mua sản phẩm đang MỚI), `ArchiveSuggestedOn` (DateOnly?, ngày đầu tiên đề xuất lưu trữ điểm Tiềm năng), `UnsoldVisitCount` (phiếu Không bán trước lần mua đầu); chỉ mục (`Latitude`, `Longitude`) và (`LifecycleStage`)

**OutletHabit** (1–1 với Outlet, job ghi đè hằng đêm — BR-139): `OutletId` (PK), `ProductMix` jsonb (`[{"productId":1,"pct":75.0}]`, % số lượng 90 ngày), `UsualQuantities` jsonb (`[{"productId":1,"qty":30}]`), `AvgOrderValue` numeric(18,0), `PreferredWeekday`, `PreferredDaypart` (enum `Morning` < 11h, `Midday` 11–14h, `Afternoon` > 14h; thay cho `PreferredHour`), `SuccessRate90d` numeric(5,2), `Trend90dPct` numeric(7,2), `ComputedAtUtc`
**HabitSignal** (BR-159): `OutletId`, `Kind` enum (`CycleStretch`, `QtyDrop`, `ProductDropped`, `ProductAdded`, `NoSaleStreak`, `CompetitorNote`), `ProductId` (nullable), `OpenedOn`, `ClosedOn` (DateOnly, ngày nghiệp vụ; null = đang mở), `Detail` jsonb
**OutletStageHistory**: `long Id`, `OutletId`, `FromStage`, `ToStage`, `ChangedAtUtc`, `ChangedById` (null = job), `Reason` ≤300 ("Tự tính hằng đêm", "Có đơn", "Quay lại", lý do Giám sát ghi)

**CustomFieldDefinition**: `EntityType` (`Outlet` / `Product`), `Key`, `Label`, `FieldType` (`Text`, `Number`, `Date`, `Select`, `Bool`), `Options` text[], `IsRequired`, `SortOrder`, `IsActive`
**NoSaleReason**: `Name`, `RequiresNote`, `SortOrder`, `IsActive`
**QuickNote**: `Text`, `SortOrder`, `IsActive`
**Setting**: `Key` (PK), `Value`

**OutletChangeRequest**:
- `OutletId`, `RequestedById`, `RequestedAtUtc`, `Changes` jsonb
- Từ M5: `Kind` enum `Edit` (đề xuất sửa, dòng cũ), `Close` (chuyên viên báo đóng cửa, BR-137); `PhotoId` (Guid?, FK `Photo`, ảnh điểm đã đóng cửa; ảnh đã gắn thì không gắn chứng từ khác); `Reason` ≤500
- `Status` enum: `Pending`, `Approved`, `Rejected`; `ReviewedById`, `ReviewedAt`, `ReviewNote`

### Người dùng
**AppUser** (kế thừa `IdentityUser`): `FullName`, `PhoneNumber` (dùng để đăng nhập), `BranchId` (nullable; bắt buộc với Rep), `StartDate`, `EndDate` (nullable), `MustChangePassword`, `LocationNoticeAckVersion`, `LocationNoticeAckAtUtc` (đã đọc màn giải thích vị trí, BR-208, M4), `Status` enum: `PendingHandover` (chờ bàn giao máy, BR-209), `Active`, `Locked`, `Offboarding`, `Left` (lifecycle.md §4). Không có cột `IsActive`, suy ra từ `Status`
**UserPermission** (quyền cấp riêng, BR-213): `UserId`, `Permission`, `Granted` (false = bớt đi), `ExpiresOn` (nullable), `Reason`, `CreatedById`; unique(`UserId`, `Permission`). Quyền của cả vai trò nằm ở bảng claim của Identity
**AccountHandover** (buổi bàn giao máy, BR-209): `UserId`, `HandedOverById`, `DeviceName` (`rep-01`…), `CompletedAt`. Chỉ ghi khi làm đủ các bước
**OutletHandover**: `FromRepId`, `ToRepId`, `OutletId`, `HandedOverAt`, `ById` (BR-147)
**SupervisorBranch**: `UserId`, `BranchId` (BR-51). Phân hiệu giao cho Giám sát: bộ lọc chọn sẵn trên màn và giới hạn quản lý tài khoản; **không** giới hạn dữ liệu được xem (Giám sát xem cả phòng)
**UserPreference**: `UserId`, `Key`, `Value` (BR-98)
Vai trò (Identity roles): `Admin`, `Supervisor`, `Analyst`, `Rep`

### Kế hoạch tuần (BR-10..17)
**WeeklyPlan**:
- `RepId`, `WeekStart` (date, luôn là thứ 2, check constraint), unique(`RepId`, `WeekStart`)
- `Status` enum: `Draft`, `Submitted` (không có trạng thái duyệt, BR-13); `SubmittedAt`, `IsLate`. "Đang thực hiện", "Đã xong" ở `lifecycle.md` §3 là trạng thái **suy ra** từ ngày khi hiển thị, không lưu
- `SubmittedSnapshot` jsonb (bản trình ban đầu, BR-14), dạng `PlanSnapshot { WeekStart, SubmittedAtUtc, Days[] { Date, DayType, CommuneIds, CommuneNames, OutletIds, OutletNames } }`; chụp một lần khi trình, không ghi đè. Lưu cả tên để bản trình đọc đúng khi danh mục đổi tên
- `RevisionNo` (số lần sửa sau khi trình), `LastEditedAt`. Bản hiện tại là các dòng `PlanDay*`; từng lần sửa nằm trong `AuditLog` (khóa `KH-<ngày>-<mã người>`)
- Không có `SupervisorNote`, `NotedById`, `NotedAt` (BR-220: không nhận xét kế hoạch tuần)

**WatchItem** (mục theo dõi ở màn Diễn biến, BR-218): `UserId`, `ScopeType` enum `All`/`Branch`/`Rep`, `ScopeId` (nullable), `ProductId` (nullable), `SortOrder`. Riêng từng người, không phải chứng từ
**PlanDay**: `WeeklyPlanId`, `Date`, `DayType` enum: `Field` (đi bán), `Restock` (nhận hàng), `Off` (nghỉ); unique(`WeeklyPlanId`, `Date`), 6 dòng T2–T7 tạo sẵn khi lập
**PlanDayCommune**: `PlanDayId`, `CommuneId`; unique(`PlanDayId`, `CommuneId`), index `CommuneId`
**PlanDayOutlet**: `PlanDayId`, `OutletId`, `Sequence`; unique(`PlanDayId`, `OutletId`)

### Kho
Cột thời gian lưu UTC và có hậu tố `Utc` trong code (`ReceivedAtUtc`, `CheckedAtUtc`, `AdjustedAtUtc`…); `BusinessDate` là ngày giờ Việt Nam lưu thành cột riêng.

**Photo** (ảnh nghiệp vụ, BR-22, BR-206): `Id` (Guid), `RepId`, `Kind` enum (`ReceiptDocument`, `VisitCheckIn`, `OutletFront`, `Signature` (chữ ký chốt ngày, không tính vào giới hạn ảnh), `Other`); từ M4 thêm `ThumbRelativePath`, `TakenAtUtc`, `Lat`, `Lng`, `Hash` (dHash 16 chữ số hex), `IsFallback`, `RelativePath` (trong `Storage:UploadsPath`, ngoài `wwwroot`), `ContentType`, `Width`, `Height`, `SizeBytes`, `BusinessDate`, `UploadedAtUtc`. Chỉ trả qua `/photos/{id}` sau khi kiểm phạm vi; ngoài phạm vi nhận 404.

**StockReceipt** (Rep lập, BR-22):
- `ClientId` (Guid sinh trên máy trước khi gửi; unique(`RepId`, `ClientId`), gửi lại không thành phiếu thứ hai, BR-199)
- `RepId`, `DistributorId`, `DistributorWarehouseId`, `ReceivedAtUtc`, `BusinessDate`
- `DocumentNo` (nullable), `DocumentPhotoId` (bắt buộc, khóa ngoại tới `Photo`; một ảnh chỉ gắn một phiếu), `Note`
- `CheckStatus` enum: `Pending`, `Checked`, `NeedsSupplement`; `CheckedById`, `CheckedAtUtc`, `CheckNote` (ghi chú cần bổ sung, chuyên viên thấy ở F6)
- Xóa mềm: `IsDeleted`, `DeletedAtUtc`, `DeletedById`

**StockReceiptLine**: `StockReceiptId`, `ProductId`, `Quantity` (>0)
**LotAllocation** (BR-215): **không lưu bảng** (quyết định 2026-12-16). Mỗi lần mở Truy xuất hàng, `TraceService` tính lại nhập trước bán trước cho từng `RepId` × `ProductId` bằng hàm thuần `Fifo.Allocate` từ dòng phiếu nhận, phiếu điều chỉnh, dòng phiếu bán chưa xóa; một phần gắn là `FifoTake(UseKey, LotKey, Qty)` (lần nhập: `R{StockReceiptLineId}` hoặc `A{StockAdjustmentLineId}` cho điều chỉnh tăng; lần lấy ra: `S{VisitLineId}` hoặc `D{StockAdjustmentLineId}` cho điều chỉnh giảm). Tồn đầu kỳ là các lần nhập trước kỳ còn hàng. Không phải chứng từ, không sửa tay
**StockAdjustment** (Analyst lập, BR-26):
- `ClientId` (unique(`RepId`, `ClientId`)), `RepId`, `AdjustedAtUtc`, `BusinessDate`, `Note` (bắt buộc), `CreatedById`, `MonthlySettlementId` (nullable)
- `Reason` enum: `ReturnToDistributor`, `Damaged`, `CountCorrection`, `Other`
- Xóa mềm như phiếu nhận

**StockAdjustmentLine**: `StockAdjustmentId`, `ProductId`, `Quantity` (≠0)

Hàng trên tay không lưu thành cột: luôn cộng từ phiếu nhận, phiếu điều chỉnh và phiếu đơn đã lưu, chưa hủy (từ M4; phiếu "cần sửa" chưa tính) tới thời điểm cần xem (BR-21).

### Bán hàng
**Visit** (cột giờ có hậu tố `Utc`, quy ước chung):
- `ClientId` (Guid sinh trên máy, unique(`RepId`, `ClientId`), BR-199), `DeviceId`
- `RepId`, `OutletId`
- `StartedAtUtc` (lúc mở phiếu, BR-122), `VisitedAtUtc` (giờ lập trên máy, BR-185), `ReceivedAtUtc` (giờ máy chủ nhận), `BusinessDate` (date, giờ VN)
- `Result` enum: `Sold`, `NotSold`; `NoSaleReasonId`, `Note`
- `EntryMode` enum: `OnSite`, `Backfilled`
- `Latitude`, `Longitude`, `AccuracyMeters`, `DistanceMeters` (nullable)
- `Flags` (enum [Flags]): `FarFromOutlet`, `NoGps`, `OffPlan`, `PhotoFallback`, `PhotoDuplicate`, `PhotoStale` (BR-161), `ClockSkew`, `ImpossibleSpeed`, `SameCoords`, `OddAccuracy`, `PhotoFarFromOutlet` (BR-201, 202)
- `Status` enum: `Saved`, `NeedsFix`; `NeedsFixReason` enum: `InsufficientStock`, `DayClosed` (phiếu từ hàng đợi; chưa trừ tồn cho tới khi sửa hoặc văn phòng nhận vào sổ, BR-185)
- `PhotoId` (Guid?, FK `Photo`; giờ chụp, GPS, mã băm nằm trên `Photo`; cần ảnh hay không theo BR-37/161/193), `Explanation` (giải trình khi được yêu cầu)
- `IsCancelled`, `CancelReason`, `CancelledAtUtc`, `CancelledById` (không xóa cứng, BR-56)
- `TotalAmount` decimal(18,0)

**VisitLine**: `VisitId`, `ProductId`, `Quantity` (>0), `UnitPrice` (giá chụp lại lúc lưu), `Amount`
**VisitFeedback**: `VisitId`, `ProductId`, `Feedback` enum: `Interested`, `TooExpensive`, `NotAware`, `NoDemand`
**DayClose**: `RepId`, `BusinessDate`, unique(`RepId`, `BusinessDate`), `ClosedAtUtc`, `IsLate` (chốt sau 23:59 của ngày đó), `SignaturePhotoId` (FK `Photo` loại `Signature`), `Summary` jsonb (số liệu lúc chốt, gồm tồn cuối ngày; chưa có bảng `RepStockSnapshot`)

### Hồ sơ & đối chiếu tháng (Analyst)
**SupplementRequest**:
- `RepId`, `CheckCode` (enum `ComplianceIssue`, C1..C9, lưu tên), `EntityType` (`Visit`, `StockReceipt`, `DayClose`, `WeeklyPlan`, `Outlet`, `StockCount`, `MonthlySettlement`, `SignedReport`),
  `EntityId` (id phiếu; `yyyy-MM-dd` cho ngày/tuần; `yyyy-MM` cho tháng), `Subject` (chứng từ liên quan, viết sẵn), `Message`, `DueDate`
- `Status` enum: `Open`, `Responded`, `Closed`, `Returned`
- `CreatedById`, `CreatedAtUtc`, `RespondedAtUtc`, `ResponseNote`, `ResponsePhotoId` (ảnh hoặc chữ ký vừa bổ sung), `ClosedById`, `ClosedAtUtc`, `ReturnNote`, `EscalatedAtUtc` (BR-148)
- unique(`RepId`, `CheckCode`, `EntityType`, `EntityId`) khi `Status` ∈ {Open, Responded, Returned}: mỗi chứng từ một yêu cầu đang mở

**StockCount**:
- `RepId`, `Year`, `Month`, unique(`RepId`, `Year`, `Month`)
- `SubmittedAtUtc`, `BookAsOfUtc`, `SignaturePhotoId` (Photo loại Signature), `IsLate`

**StockCountLine**: `StockCountId`, `ProductId`, `BookQuantity` (tồn sổ sách lúc mở form), `CountedQuantity`
**MonthlySettlement**:
- `RepId`, `Year`, `Month`, unique
- `Status` enum: `Draft`, `WaitingRep`, `Signed`, `Approved`
- `TotalRevenue` decimal(18,0), `VisitCount`, `ReceiptCount`, `Explanation`, `IsProvisionalOpening` (tồn đầu "tạm" khi đối chiếu tháng trước chưa duyệt, BR-173)
- `RepSignaturePhotoId` (Photo loại Signature), `RepSignedAtUtc`, `SentAtUtc`, `ApprovedById`, `ApprovedAtUtc`, `ApprovedLinesHash` (SHA-256 các dòng lúc duyệt; tính lại khác mã này = chứng từ đã đổi sau khi duyệt)
- `IMonthLocked.LockDate` = ngày cuối tháng

**MonthlySettlementLine**:
- `MonthlySettlementId`, `ProductId`
- `Opening`, `Received`, `Sold`, `Adjusted` (không gồm phiếu điều chỉnh lập từ chính bản này), `BookClosing`, `Counted`, `Difference`, `Corrected` (tổng phiếu điều chỉnh có `MonthlySettlementId` = bản này); còn phải điều chỉnh = `Difference − Corrected`
- `StockAdjustment.MonthlySettlementId` là khóa ngoại tới `MonthlySettlement`

**MonthClose**:
- `Year`, `Month`, unique; `Status` enum: `Open`, `Closed`
- `ClosedById`, `ClosedAtUtc`, `CloseNote` (lý do chốt khi còn đối chiếu chưa duyệt)
- `ReopenedById`, `ReopenedAtUtc`, `ReopenReason`
- `Snapshot` jsonb = `MonthSnapshot` (`SchemaVersion` 1: báo cáo tổng hợp, `RepMonthRow` từng chuyên viên gồm phân hiệu lúc chốt, `RepDayRow` từng người từng ngày, cờ dồn cuối tháng); lưu trữ (A29) đọc tháng đã chốt chỉ từ đây
- `ExcelPath` = `reports/TongHop_{yyyy-MM}_v{Version}.xlsx`, `Version` tăng mỗi lần chốt (chốt lại sau khi mở sổ thì 2, 3…); bản ảnh chụp cũ còn trong `AuditLog`
- Chứng từ có ngày nghiệp vụ (`Visit`, `StockReceipt`, `StockAdjustment`, `DayClose`, `StockCount`, `MonthlySettlement`, `SignedReport`, `MonthlyMarketNote`) khai `IMonthLocked.LockDate`; `MonthLockInterceptor` chặn thêm/sửa/xóa khi tháng đã chốt (BR-75)

### KPI & đánh giá (BR-110..118)
**KpiDefinition**:
- `Code` (`K01`..`K12`), `Name`, `Group` enum: `Result`, `Activity`, `Discipline`
- `Weight`, `DefaultTarget`, `Unit` (`%`, `VND`, `count`…), `IsActive`

**KpiTarget**: `RepId`, `Year`, `Month`, `KpiCode`, `Target` — ghi đè mục tiêu chung cho K03..K12. K01, K02 **không có bản ghi ở đây**: mốc tính tự động (BR-114) vào `KpiResult.Target`
**KpiResult**: `RepId`, `Year`, `Month`, `KpiCode`, `Actual`, `Target`, `Score`, `IsFinal`; unique(`RepId`, `Year`, `Month`, `KpiCode`)
**KpiMonthlyScore**: `RepId`, `Year`, `Month`, `WorkingDays`, `TotalScore`, `Grade` (`A`..`D`), `GroupScores` jsonb, `IsFinal`

Thêm ở M6 (migration `M6Kpi`): `KpiDefinition.SortOrder`, `Group` lưu chữ, khóa nhật ký là tên KPI; `KpiResult.TargetSource` (`SameMonthLastYear`, `Last3MonthAverage`, `DepartmentAverage`, `Default`, `RepOverride`), `KpiResult.MissingReason` (`NoBaseline`, `NoNewProduct`, `NoDepartmentCoverage`, `AwaitingSettlement`, `NoWorkingDays`, `NoOutlets`; BR-183); `KpiMonthlyScore.AsOf` (tạm tính đến hết ngày), `ComputedAtUtc`, `IsNewRep` (BR-146). Điểm `numeric(6,2)`, thực tế/mục tiêu `numeric(18,2)`. `KpiTarget` không có dòng cho K01, K02, K03. Không có `PerformanceReview` (BR-220).

### Vị trí (BR-120..126)
**LocationPing**:
- `RepId`, `AtUtc`, `BusinessDate`
- `Latitude`, `Longitude`, `AccuracyMeters`
- `Source` enum: `Visit`, `Receipt`, `DayClose`, `AppOpen`; `RefId` (nullable)

**TravelDaySummary** (M6, BR-126): `RepId`, `BusinessDate`, `FirstAtUtc`, `LastAtUtc`, `PlacesCount`, `EstimatedMeters`, `PingCount`; unique(`RepId`, `BusinessDate`). `KpiJob` dồn điểm vị trí quá `LocationRetentionMonths` vào đây rồi xóa điểm vị trí.

### Thông báo
**Announcement**:
- `Title`, `Body`, `ImagePath`, `AttachmentPath`
- `Type` enum: `CompanyNews`, `NewProduct`, `PriceChange`, `Urgent`; `ProductId` (nullable)
- `RequireAck`, `Status` enum: `Draft`, `Published`
- `PublishedAtUtc`, `ExpiresAtUtc`, `CreatedById`, `CreatedAtUtc`, `UpdatedAtUtc`
- `IsAutoDraft` (M5): bản nháp phần mềm tự soạn khi thêm sản phẩm mới hoặc đổi giá (BR-83), hiện "Phần mềm tự soạn" tới khi người soạn sửa rồi đăng. `Title` ≤120, `Body` ≤4000. Không có `AttachmentPath`, `LastRemindedAt` (không có nút nhắc, BR-219)

**AnnouncementBranch**: `AnnouncementId`, `BranchId` (không có dòng nào = toàn phòng)
**AnnouncementRead**: `AnnouncementId`, `UserId`, `ViewedAtUtc`, `AcknowledgedAtUtc`; unique(`UserId`, `AnnouncementId`)

### Hệ thống
**AuditLog**: `UserId`, `At`, `EntityType`, `EntityId`, `Action` (`Create` / `Update` / `Delete`), `Changes` jsonb, `Reason`
**JobRun** (M5, bộ chạy job đêm): `long Id`, `Name`, `BusinessDate`, `StartedAtUtc`, `FinishedAtUtc`, `Status` (`Running`, `Succeeded`, `Failed`, lưu chữ), `Attempts`, `Error`; unique(`Name`, `BusinessDate`). Chạy bù tối đa 3 ngày, thử tối đa 3 lần; `/healthz` báo Degraded khi còn ngày chưa xong

### Phiên tháng (BR-171..178)
| Bảng | Cột chính |
|---|---|
| `MonthSession` | Id, Year, Month, Status (`Preparing/Open/Closing/Closed`), OpenedById, PublishedAtUtc, OpenedAtUtc, ClosedAtUtc, ReviewJson (tổng kết, jsonb), CreatedAtUtc. Duy nhất (Year, Month) |
| `SessionDirective` | Id, SessionId, Order (1–5), Text (≤ 200), OwnerRole (Admin/Supervisor/Analyst, không có Rep), OwnerBranchId (tùy chọn), Metric, TargetValue, ActualValue `decimal(18,2)`, ActualAtUtc. Không có OwnerId (BR-219). Metric: `Manual` (nhập tay), `NewProductCoveragePct:{productId}`, `ReceivedQty`, `OpenSupplementRequests` (thấp hơn là tốt); tính cho cả phòng |
| `SessionAck` | SessionId, RepId (khóa chính kép), SeenAtUtc (lần đầu thấy thẻ Đầu tháng; chỉ để biết, không chặn — BR-175) |

~~`SessionTarget`~~ đã bỏ (2026-12-15, BR-114): không giao chỉ tiêu.
| `SessionOpeningStock` | Id, SessionId, RepId, ProductId, Qty, IsProvisional, ComputedAtUtc. Duy nhất (SessionId, RepId, ProductId). Tính theo ngày nghiệp vụ trước ngày 1; tạm tính tới khi chốt sổ tháng trước |

Phiếu nhận hàng, phiếu đơn, điều chỉnh **không** lưu SessionId: suy ra từ ngày nghiệp vụ (tránh lệch khi sửa ngày).

## Truy vấn quan trọng
- **Tồn trên tay (BR-21):** `Σ StockReceiptLine − Σ VisitLine (phiếu chưa hủy) + Σ StockAdjustmentLine`, nhóm theo `RepId` + `ProductId`, bỏ qua chứng từ đã xóa. Tồn tại một thời điểm: thêm điều kiện ngày ≤ thời điểm đó (dùng cho tồn đầu kỳ và đối chiếu tháng).
- **Bán bình quân/ngày (BR-27):** `Σ VisitLine.Quantity` 28 ngày gần nhất / số ngày làm việc trong khoảng đó.
- **Index cần có:**
  - `Visit(RepId, BusinessDate)`, `Visit(OutletId, VisitedAt)`
  - `StockReceipt(RepId, BusinessDate)`, `StockReceipt(CheckStatus)`
  - `Outlet(AssignedRepId)`, `Outlet(CommuneId)`, `Outlet(Tier)`
  - `PlanDay(WeeklyPlanId, Date)`
  - `SupplementRequest(RepId, Status)`
  - `AnnouncementRead(UserId, AnnouncementId)` unique
  - `VisitLine(ProductId)`
  - `LocationPing(RepId, At)`
  - `KpiMonthlyScore(Year, Month)`
