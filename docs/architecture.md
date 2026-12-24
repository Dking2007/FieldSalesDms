# Kiến trúc

Bản này chốt cách chia phần mềm để bắt đầu viết code (2026-12-16).

**Hiện trạng code:** xong M0 (đăng nhập, vai trò, hai bố cục, cấu hình, nhật ký). Phần ghi **M1** trở đi là thiết kế, chưa viết.

## 1. Tổng quan
Một ứng dụng web **ASP.NET Core** nguyên khối (monolith), render phía server, phục vụ cả điện thoại (chuyên viên) và máy tính (văn phòng). Ứng dụng và cơ sở dữ liệu là **hai chương trình riêng, chạy chung một máy**.

```
Điện thoại chuyên viên ─┐
Máy tính văn phòng, TV ─┴─HTTPS─► lớp chuyển tiếp ─► MÁY CHỦ
                                                    ├─ FieldSalesDms.Web (Kestrel, chỉ nghe localhost)
                                                    │    màn hình • nghiệp vụ • việc chạy đêm
                                                    ├─ PostgreSQL (chỉ nghe localhost)
                                                    └─ uploads/ (ảnh, chữ ký; ngoài wwwroot)
```

Máy chủ đặt ở đâu và lớp chuyển tiếp dùng gì **chưa chốt** (`decisions.md` 2026-12-16, các cách ở `deploy.md`). Code không phụ thuộc lựa chọn này, miễn giữ ba điều:
- địa chỉ CSDL, thư mục ảnh, cổng nghe đều lấy từ cấu hình;
- không viết cứng tên miền hay IP; đường dẫn trong trang là đường dẫn tương đối;
- không gọi dịch vụ riêng của Tailscale hay nhà cung cấp cloud nào.

### Ai làm việc gì
| Phần | Làm | Không làm |
|---|---|---|
| Trình duyệt điện thoại | Nhập phiếu, chụp và nén ảnh, giữ phiếu chờ khi mất mạng (IndexedDB, BR-185) | Không quyết định phiếu hợp lệ; mọi kiểm tra ở máy khách đều làm lại ở máy chủ |
| `FieldSalesDms.Web` | Quyền, phạm vi, kiểm tồn, KPI, báo cáo, Excel, việc chạy đêm | Không giữ trạng thái nghiệp vụ trong bộ nhớ; khởi động lại không mất gì |
| PostgreSQL | Lưu chứng từ, ràng buộc duy nhất, giao dịch, khóa theo chuyên viên | Không chứa quy tắc nghiệp vụ (không stored procedure) |
| `uploads/` | Giữ tệp ảnh; CSDL chỉ ghi đường dẫn tương đối | Không phục vụ trực tiếp; luôn qua endpoint kiểm quyền và phạm vi |

## 2. Công nghệ đã chốt
| Lớp | Lựa chọn | Lý do |
|---|---|---|
| Runtime | **.NET 10 (LTS)** | Thế mạnh C#, hỗ trợ dài hạn |
| Web | **ASP.NET Core Razor Pages** | Render phía server → trang nhẹ, ổn định trên 3G/4G yếu. Không dùng Blazor Server, vì cần kết nối liên tục và hay rớt khi sóng yếu |
| Tương tác | **htmx** + một ít JavaScript thuần | Cập nhật một phần trang, không cần build frontend |
| CSS | **Bootstrap 5** | Có sẵn component, responsive |
| ORM | **EF Core 10 + Npgsql** | Migrations, LINQ |
| CSDL | **PostgreSQL 16** (dev, test và máy chủ cùng bản; chốt 2026-12-17) | Miễn phí, không giới hạn dung lượng, có `jsonb`; bản có sẵn của Ubuntu 24.04, hỗ trợ tới 11/2028; lên bản mới bằng `pg_upgrade` (`runbook.md` mục 18) |
| Xác thực | **ASP.NET Core Identity**, cookie | Có sẵn, đủ dùng |
| Bản đồ | **Leaflet** + OpenStreetMap (+ lớp vệ tinh) | Miễn phí. Gom cụm làm ở máy chủ (`GridCluster`) |
| Biểu đồ | **Chart.js** | Nhẹ |
| Phông & icon | **Be Vietnam Pro** + **Lucide** (SVG), tự lưu trong `wwwroot/lib` | Tiếng Việt rõ dấu. Xem `design-system.md` |
| Chữ ký | `signature.js` tự viết trên canvas, lưu PNG | Không cần thêm thư viện |
| Excel | **ClosedXML** | Xuất/nhập .xlsx |
| ZIP có mật khẩu | **SharpZipLib 1.4.2** (MIT; duyệt 2026-12-17) | Tải gói lưu trữ ra ngoài dạng ZIP mã hóa AES-256, mở bằng 7-Zip/WinRAR (BR-167). .NET không có sẵn ZIP mã hóa |
| Mã QR | **QRCoder 1.9.0** (MIT, thuần .NET; duyệt 2026-12-17) | Mã QR thiết lập hai lớp (BR-205), vẽ SVG viết thẳng vào trang, không cần script |
| Log | **Serilog** → file | Đơn giản |
| Test | **xUnit** + **Testcontainers (PostgreSQL)** | Test với CSDL thật |
| Thư viện JS/CSS | Tải về `wwwroot/lib` bằng **LibMan** | Không cần npm, không cần build |

Không dùng: Blazor, SPA, microservices, MediatR/CQRS, AutoMapper, Redis, hàng đợi, Repository bọc lên EF. Thư viện chưa duyệt, muốn dùng phải hỏi: `Leaflet.markercluster`, `Leaflet.heat`, `signature_pad`, `Microsoft.ML.OnnxRuntime`. Đã duyệt 2026-12-17: `SharpZipLib`, `QRCoder` (bảng trên). Gói NuGet ghim đúng số bản; Dependabot báo bản vá hằng tuần, CI quét gói có lỗ hổng.

## 3. Các lớp trong code
```
Pages/            nhận input, gọi Service, trả view hoặc partial htmx
  │
Services/         quy tắc BR, giao dịch, kết quả ServiceResult<T>
  │   ├─ PermissionService   được làm việc này không (BR-213)
  │   └─ ScopeService        được thấy dữ liệu nào (BR-50..53)
  │
Data/AppDbContext truy vấn, migration, interceptor (nhật ký, khóa tháng, tìm không dấu)
  │
Domain/           entity, enum, hằng số; không tham chiếu web hay EF
Jobs/             gọi Services theo lịch, không chứa quy tắc riêng
```

Luật phụ thuộc:
- **Page mỏng, Service dày.** Page không truy vấn chứng từ trực tiếp và không chứa quy tắc BR.
- Service dùng thẳng `AppDbContext`, không bọc Repository. Phép tính thuần (chu kỳ mua, công thức KPI, dự báo) tách thành hàm `static` để test không cần CSDL.
- `Domain` không phụ thuộc lớp nào. `Services` không biết `HttpContext`; người dùng hiện tại lấy qua `ScopeService`, lý do sửa lấy qua `IAuditContext`.
- Màn tổng hợp lấy kết quả qua `ReadCache`: khóa gồm phạm vi người xem và số phiên bản dữ liệu, lưu chứng từ hay danh mục là phiên bản tăng nên không hiện số cũ; nhiều người mở cùng lúc chỉ tính một lần. Giữ tối đa 60 giây. Kiểm tồn khi lưu phiếu không đi qua đây. Kết quả dùng chung nên không được sửa. Chạy nhiều máy thì phải đổi cách giữ số phiên bản.
- Service gọi Service khác được, không gọi vòng. Chỗ bước sau mới có thì dùng giao diện tạm (mục 3 của tờ quy ước).

### Quyền và phạm vi là hai câu hỏi khác nhau
| | Quyền | Phạm vi |
|---|---|---|
| Hỏi | Có được làm việc này không? | Được làm trên dữ liệu nào? |
| Cách dùng | `[HasPermission(Perm.X)]`, `PermissionService.HasAsync` | `scope.Outlets(s)`, `scope.ByRep<T>(s, q)` |
| Lưu ở | `AspNetRoleClaims` (vai trò) + `UserPermission` (từng người) | Phân hiệu, khu vực được giao của người dùng |

Mọi truy vấn chứng từ phải qua cả hai. Không viết `IsInRole` trong nghiệp vụ; tên vai trò chỉ dùng để chia khu `/field` và `/admin`.

## 4. Cấu trúc thư mục
Bảng cuối mục cho biết bước nào tạo lớp nào; chỉ ghi các lớp chính, danh sách đủ nằm trong từng bản kế hoạch.

```
src/FieldSalesDms.Web/
  Program.cs
  Domain/        entity + enum (M0: AppUser, AppRoles, AuditLog, Setting)
  Data/          AppDbContext, Migrations/, Seed/, AuditInterceptor
  Services/      xem bảng dưới
  Jobs/          M5 trở đi
  Pages/
    Account/     đăng nhập, đổi mật khẩu
    Field/       điện thoại, _FieldLayout, màn F*
    Admin/       máy tính, _AdminLayout, màn A*
    Shared/      layout, partial dùng chung
  wwwroot/       css/, js/, img/, lib/ (LibMan)
tests/FieldSalesDms.Tests/
data/seed/       CSV địa bàn hành chính, sản phẩm mẫu
data/demo/       dữ liệu mẫu, CHỈ nạp ở Development/Staging; bản vận hành chặn cứng (BR-182)
uploads/         ảnh, đường dẫn theo `Storage:UploadsPath`; `photos/`, `signed-reports/`, `reports/` (Excel chốt sổ) không mở qua /uploads, chỉ qua trang có kiểm phạm vi
```

| Bước | Nhóm nghiệp vụ | Service chính |
|---|---|---|
| **M0** ✅ | Nền tảng | `SettingService`, `NavMenu`, `PasswordRules`, `PhoneNumber`, `IClock`, `IAuditContext` |
| **M1** | Quyền, danh mục, nạp dữ liệu | `PermissionService`, `ScopeService`, `CatalogService`, `ProductService`, `DistributorService`, `OutletService`, `SalesAreaService`, `UserAdminService`, `CustomFieldService`, `UploadService`, `ExcelExportService`, `Import/*` |
| **M2** | Nhận hàng, tồn kho | `StockService`, `PhotoService`, `RestockAdvisor`, `StockAlerts`, `RepLock`, `WorkCalendar` |
| **M3** | Kế hoạch tuần | `PlanService`, `FamiliarPlaceService` |
| **M4** | Phiếu đơn, chốt ngày | `VisitService`, `VisitFlagger`, `DayCloseService`, `SmartEntryService`, `LocationPingService` |
| **M5** | Điểm bán, giám sát | `OutletMapService`, `OutletLifecycleService`, `OutletVerificationService`, `SupplyChainService`, `CoverageService`, `AnnouncementService`, `TodoService`, `Jobs/*` |
| **M6** | Điều hành, KPI | `DashboardService`, `LiveFeedService`, `TravelService`, `KpiService`, `ReportService`, `BaselineService` |
| **M7** | Hồ sơ, đối chiếu, chốt sổ | `ComplianceService`, `SettlementService` (kiểm kê, đối chiếu tháng BR-72, 73), `MonthSummaryService` (báo cáo tổng hợp BR-74, cờ dồn cuối tháng BR-156, ảnh chụp số liệu), `MonthCloseService` (chốt, mở sổ BR-75, 76; `IMonthClosedHandler`, `KpiMonthClosedHandler`), `ReportService.Paper` (mẫu giấy BR-150..155), `PeriodArchiveService` + `PeriodBundleBuilder` (lưu trữ A29, gói zip), `Data/MonthLockInterceptor.cs` (khóa chứng từ tháng đã chốt), `Jobs/ComplianceJob.cs` (chỉ còn đánh dấu quá hạn, quét chạy trực tiếp) |
| **M6b** | Phiên tháng (làm sau M7) | `MonthSessionService`, `SessionStockService` |
| **M7b** | Thị trường, lưu trữ | `Insights/*` (`SalesCubeService`, `ForecastService` + `ForecastModels`, `SegmentService` + `KMeans`, `ChurnService` + `LogisticRegression`, `OpportunityService`, `AdoptionService`, `AffinityService`, `MarketService`, `MarketCalendar`, `LunarCalendar`), `Archive/*` (`ArchiveVaultService` khóa khôi phục + cặp RSA, `ArchiveCrypto` AES-256-GCM theo khối, `ArchiveService` niêm phong / mở / tải ZIP AES-256 (SharpZipLib) / đổi mật khẩu / khôi phục / kiểm mã, `ArchiveReopenHandler`, `RecoveryKey`); `Jobs/SalesCubeJob.cs`, `ForecastJob.cs`, `InsightMonthlyJob.cs`, `ArchiveIntegrityJob.cs` (04:30). Không làm: `PolicyAdvisor`, `BulletinService`, `PolicyTextGuard` (BR-220) |
| **M8** | Bảo mật, triển khai | `SessionService`, `LoginRateLimit`, `AuditChainVerifier`, `Health/*` |

Màn truy xuất hàng (A40) và số liệu ngày (A38, F16) làm sau khi có phiếu bán của M4. Đã bỏ: nhận xét, cảnh báo sức tải, đề xuất chính sách (BR-220).

## 5. Dữ liệu
Chi tiết từng bảng ở `data-model.md`. Chia thành ba loại:

| Loại | Bảng tiêu biểu | Quy tắc |
|---|---|---|
| **Danh mục** | `Product`, `Distributor`, `Outlet`, `SalesArea`, `Setting` | Sửa được, có nhật ký; ngừng dùng thay vì xóa |
| **Chứng từ** (nguồn sự thật) | `StockReceipt`, `Visit`, `StockAdjustment`, `DayClose`, `MonthlySettlement` | Không xóa cứng; sửa sau khi chốt phải có lý do; tháng đã chốt thì khóa |
| **Tính ra** | Số chốt ngày của tồn, `SalesCube`, điểm KPI, nhãn điểm bán | Luôn dựng lại được từ chứng từ; không có ô nhập tay |

- **Một CSDL, một schema**, một `AppDbContext`. Chưa chia bảng, chưa tách bản đọc.
- Thời điểm: `DateTime` UTC, tên có hậu tố `Utc`. Ngày nghiệp vụ: `DateOnly BusinessDate` theo `Asia/Ho_Chi_Minh`.
- Tiền `decimal(18,0)`; số bao `int`; trường tùy biến `jsonb`.
- Tồn trên tay = số chốt ngày gần nhất + chứng từ sau đó (BR-21, BR-200).
- Báo cáo nhiều kỳ đọc `SalesCube`, không quét bảng phiếu.

## 6. Ba luồng quan trọng
**Gửi phiếu bán (F3 → `VisitService.SaveAsync`)**
1. Điện thoại sinh `ClientId`, gửi phiếu và ảnh. Mất mạng thì phiếu nằm chờ trong máy.
2. Mở giao dịch, khóa theo chuyên viên (`RepLock`, BR-200).
3. Đã có `(RepId, ClientId)` → trả phiếu cũ, không tạo thêm (BR-199).
4. Kiểm tháng chưa khóa, tồn đủ, ảnh, vị trí. Lỗi nhập trả về theo từng ô (`ServiceResult<T>`); bất thường chỉ gắn cờ, không chặn (BR-201).
5. Lưu phiếu và nhật ký trong cùng giao dịch, rồi nhả khóa.

**Xem trực tiếp (A26).** Trình duyệt hỏi mỗi 15 giây; `LiveFeedService` đọc thẳng từ phiếu theo thời điểm nhận gần nhất. Không có bảng sự kiện riêng, không dùng SignalR.

**Việc chạy đêm.** Chạy trong chính ứng dụng qua `IScheduledJob` (M5). Mỗi lần chạy ghi `JobRun`, khóa `pg_try_advisory_lock`; máy tắt lúc đến giờ thì chạy bù. Chạy lại nhiều lần vẫn ra cùng kết quả.

| Bước | Job | Việc |
|---|---|---|
| M5 | `OutletStatsJob` | Giai đoạn, thói quen, nhãn điểm bán |
| M6 | `KpiJob` | KPI tạm tính |
| M7 | `ComplianceJob` | Đánh dấu yêu cầu bổ sung quá hạn (quét hồ sơ thiếu chạy trực tiếp khi mở màn) |
| M6b | `MonthSessionJob` | Mở và chuyển trạng thái phiên tháng |
| M7b | `SalesCubeJob`, `ForecastJob`, `InsightMonthlyJob`, `ArchiveIntegrityJob` | Khối số liệu, dự báo, phân khúc, kiểm gói lưu trữ |
| M8 | `AuditChainJob` | Kiểm chuỗi nhật ký |

Chưa bước nào nhận: `RetentionJob` (dọn ảnh và vị trí quá hạn, BR-149) và `ProductLifecycleJob` (BR-145). Phải xếp vào một bước trước ngày chạy thật.

## 7. Quy ước chung khi viết
- GPS: `getCurrentPosition` với `enableHighAccuracy: true`, chờ tối đa 15 s. Khoảng cách Haversine tính ở máy chủ.
- Khu Field chạy tốt ở 360 px và mạng chậm: không tải thư viện bản đồ hay biểu đồ.
- Lấy giờ qua `IClock`, không gọi `DateTime.UtcNow` trong nghiệp vụ, để test được theo ngày giả.
- Mỗi quy tắc BR có ít nhất một test, tên bắt đầu bằng mã BR.
- Cấu hình nghiệp vụ nằm ở bảng `Setting` (sửa trên màn Cấu hình). Cấu hình máy (`ConnectionStrings`, `Storage`, `Seed`) nằm ở user-secrets hoặc biến môi trường.

## 8. Môi trường
| Môi trường | Ghi chú |
|---|---|
| Dev | PostgreSQL chạy bằng Docker (`docker-compose.dev.yml`), ứng dụng ở `http://localhost:5100` (`dotnet watch`) |
| Test | Testcontainers tự dựng PostgreSQL, cần Docker đang bật |
| Vận hành | Một máy chủ, ứng dụng chạy như dịch vụ hệ điều hành (systemd, thư mục phát hành theo phiên bản). Cài đặt: `deploy.md`; vận hành, sao lưu, khôi phục: `runbook.md`. Nơi đặt và đường kết nối chưa chốt |

## 9. Khi lớn hơn
| Quy mô | Cách chia |
|---|---|
| Đến 100–150 chuyên viên | Một máy như trên |
| Đến khoảng 500 | PostgreSQL sang máy thứ hai, thêm bản sao dự phòng; chủ yếu đổi chuỗi kết nối |
| Trên 500 | Nhiều máy chạy ứng dụng, ảnh sang kho dùng chung, khóa Data Protection dùng chung |

Chịu tải, chống trùng, chống bán quá tồn: `operations-security.md`. Phân tích từng công nghệ: `technology-analysis.md`.
