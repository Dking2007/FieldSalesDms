# Phân tích công nghệ

Đi sâu từng lớp của stack đã chốt (`architecture.md`): vai trò, vì sao hợp với FieldSalesDms, giới hạn, cách cấu hình cụ thể, và phương án đã loại.
Chỉ dùng thứ đã có trong stack hoặc có sẵn trong .NET/PostgreSQL. Mục nào cần **gói hoặc thành phần mới** đều ghi rõ "phải hỏi".
Số liệu vòng đời kiểm ngày 2026-12-15.

---

## 0. Kết luận nhanh

| Lớp | Chốt dùng | Phiên bản | Hỗ trợ tới | Ghi chú |
|---|---|---|---|---|
| Runtime | .NET | **10 LTS** | 11/2028 | Lên .NET 12 LTS trong năm 2028 |
| Web | ASP.NET Core Razor Pages | 10 | theo .NET | |
| Tương tác | htmx | **2.x** (đề xuất), xem 2.2 | — | Bản 4.0 ra 28/08/2026, còn mới |
| CSS | Bootstrap | 5.3.x | — | Ghim bản vá |
| ORM | EF Core + Npgsql | 10 | 11/2028 | |
| CSDL | PostgreSQL | **18** (thay "16+") | cuối 2030 | Có sẵn `uuidv7()` |
| Đăng nhập | ASP.NET Core Identity | 10 | theo .NET | Đăng nhập bằng mật khẩu (BR-210) |
| Bản đồ | Leaflet | **1.9.x** | — | Bản 2.0 vẫn đang beta |
| Biểu đồ | Chart.js | 4.x | — | Chỉ ở khu văn phòng |
| Excel | ClosedXML | bản ổn định mới nhất | — | Giấy phép MIT |
| Mạng | Tailscale (WireGuard) | — | — | Quyết định 2026-12-15 |

Năm việc quan trọng nhất phần này tìm ra:
1. **Chốt tên miền trước ngày chạy thật, không đổi về sau.** Phiếu chờ gửi, cookie đăng nhập và Service Worker đều gắn với tên miền: đổi tên là mất (mục 4.3).
2. **Đăng nhập bằng mật khẩu, văn phòng cấp tài khoản và cài máy** (quyết định 2026-12-15, BR-209, BR-210). Máy phải được văn phòng đưa vào mạng Tailscale mới tới được máy chủ, nên mật khẩu không phải lớp bảo vệ duy nhất (mục 2.6).
3. **iPhone có thể xóa dữ liệu trang web** sau 7 ngày không mở. Chuyên viên phải thêm app ra màn hình chính, và app xin quyền lưu bền (mục 3.1).
4. ~~Dùng PostgreSQL 18 thay vì 16~~ **Đã quyết 2026-12-17: giữ PostgreSQL 16** cho bản vận hành (bản có sẵn của Ubuntu 24.04, cùng bản với máy phát triển và bộ test, hỗ trợ tới 11/2028); lên bản mới bằng `pg_upgrade` về sau (`runbook.md` mục 18). Mã phiếu UUID v7 sinh bằng `Guid.CreateVersion7()` trong .NET, không cần `uuidv7()` của CSDL (mục 2.5).
5. **Không còn Cloudflare thì ứng dụng phải tự nén và tự cache** (mục 5.2).

---

## 1. Bức tranh theo lớp

```
┌─────────── Điện thoại chuyên viên (Chrome / Safari) ────────────┐
│ HTML từ máy chủ + htmx │ Service Worker (vỏ trang offline)     │
│ geo.js  camera.js  photo.js  signature.js  outbox.js (IndexedDB)│
└──────────────▲──────────────────────────────────────────────────┘
               │ HTTPS trong đường WireGuard (Tailscale)
┌──────────────┴──────── Mini PC ─────────────────────────────────┐
│ tailscale serve :443 (TLS, chứng chỉ *.ts.net) → localhost:5000 │
│ Kestrel — ASP.NET Core 10                                       │
│   Middleware: nén • tệp tĩnh có dấu vân tay • xác thực          │
│               • giới hạn tần suất • antiforgery • CSP           │
│   Razor Pages (/Field, /Admin)  →  Services  →  EF Core 10      │
│   Hosted Jobs (đêm)  •  /health                                 │
│ PostgreSQL 16 (localhost)  •  uploads/  •  khóa Data Protection │
└─────────────────────────────────────────────────────────────────┘
```

---

## 2. Từng lớp phía máy chủ

### 2.1 .NET 10 + Kestrel
- **Vì sao hợp:** bản LTS, hỗ trợ tới 11/2028; chạy trên Windows hay Linux đều được; một tệp chạy như dịch vụ hệ điều hành. Kestrel đủ nhanh để không cần Nginx hay IIS phía trước.
- **Giới hạn:** tới 2028 phải nâng lên .NET 12 LTS. Nâng giữa hai bản LTS thường chỉ mất vài ngày nếu có test đầy đủ.
- **Cấu hình:**
  - `Kestrel:Limits:MaxRequestBodySize` = 3 MB cho tuyến gửi ảnh, 256 KB cho các tuyến khác;
  - `RequestHeadersTimeout` 30 giây để chặn kiểu tấn công gửi chậm;
  - chạy như dịch vụ `systemd` (Linux) hoặc Windows Service; tự khởi động lại khi lỗi.
- **Đã loại:** IIS (gắn với Windows, thêm một lớp phải cấu hình); Docker trên máy chạy thật (thêm độ phức tạp, không cần với một ứng dụng). Docker vẫn dùng cho môi trường phát triển.

### 2.2 Razor Pages + htmx
- **Vì sao hợp:** máy chủ trả HTML dựng sẵn, nên điện thoại yếu trên 3G vẫn hiện nhanh. htmx chỉ thay một phần trang (bấm "+" thì máy chủ trả lại đúng dòng sản phẩm) mà không cần build JavaScript.
- **Chọn htmx 2.x hay 4.0:**

  | | 2.x | 4.0 (ra 28/08/2026) |
  |---|---|---|
  | Độ chín | Dùng rộng rãi, nhiều ví dụ | Mới, viết lại bằng `fetch()`, đổi tên sự kiện, kế thừa thuộc tính phải ghi rõ |
  | Vòng đời | Vẫn là bản "latest" trên npm tới đầu 2027, sau đó chỉ vá lỗi | Bản chính về sau |
  | Rủi ro | Phải nâng cấp một lần trong 1–2 năm tới | Ít ví dụ, có thể gặp lỗi bản đầu |

  **Đề xuất:** viết bằng **2.x** cho kịp chạy thật, chỉ dùng thuộc tính cơ bản (`hx-get`, `hx-post`, `hx-target`, `hx-swap`), không dùng phần mở rộng. Nâng lên 4.x sau khi nó ra bản 4.1. Đây là việc phải chốt (mục 7).
- **Quy ước:**
  - mọi yêu cầu htmx gửi kèm token chống CSRF qua header (`hx-headers` đặt ở thẻ `<body>`);
  - phần trang trả về là Razor Partial; Page chỉ gọi Service;
  - lỗi nghiệp vụ trả mã 422 kèm đoạn HTML báo lỗi ngay tại dòng sai (BR-25 "Chỉ còn X bao…");
  - không ghép chuỗi HTML trong JavaScript. Nếu bắt buộc thì dùng hàm `esc()` chung (operations-security 3.2).
- **Đã loại:** Blazor Server (cần kết nối liên tục, hay rớt khi sóng yếu); Blazor WebAssembly và các framework SPA (tải nặng lần đầu, cần build, trái quy ước).

### 2.3 Bootstrap 5.3
- Chỉ dùng phần lưới, biểu mẫu, nút, hộp thoại. **Tự build lại CSS là không được** (không có npm), nên ghi đè bằng tệp `site.css` dùng biến CSS theo `design-system.md`.
- Ngân sách khu điện thoại: CSS ≤ 35 KB sau nén. Bootstrap đầy đủ khoảng 25 KB nén; phần còn lại cho `site.css`.

### 2.4 EF Core 10 + Npgsql
- **Vì sao hợp:** migration có kiểm soát, viết truy vấn bằng LINQ, test được với PostgreSQL thật (Testcontainers).
- **Mẫu dùng:**
  - **Bộ lọc truy vấn có tên** của EF Core 10: một bộ lọc `SoftDelete` (bỏ chứng từ đã xóa mềm, BR-60) và một bộ lọc `Scope` (phạm vi phân hiệu, BR-53). Bỏ riêng từng bộ lọc khi cần, ví dụ màn nhật ký xem cả chứng từ đã xóa. Bộ lọc `Scope` là lớp chặn cuối; `ScopeService` vẫn là chỗ quyết định chính.
  - **`ExecuteUpdate` / `ExecuteDelete`** cho tác vụ đêm (đánh dấu hạng, dọn dữ liệu quá hạn), không nạp từng dòng vào bộ nhớ.
  - **Truy vấn đọc** (báo cáo, bản đồ) dùng `AsNoTracking()` và chọn đúng cột cần (`Select`), không nạp cả thực thể.
  - **Ghi nhật ký** qua `SaveChangesInterceptor` (`AuditInterceptor.cs` đã có trong kiến trúc), trong cùng giao dịch, kèm chuỗi băm (operations-security 2.10).
  - **Khóa theo chuyên viên:** gọi `pg_advisory_xact_lock` bằng `Database.ExecuteSql` ngay sau khi mở giao dịch (operations-security 2.2).
  - **Kiểm tranh chấp sửa:** cột `xmin` của PostgreSQL làm "row version" cho chứng từ và cấu hình, để hai người sửa cùng lúc thì người sau được báo.
- **Bẫy cần tránh:**
  - truy vấn N+1 khi duyệt danh sách: dùng `Include` hoặc chọn cột;
  - để EF tự sinh truy vấn báo cáo phức tạp: báo cáo đọc từ bảng tổng hợp `SalesCube`; khi cần thì dùng SQL viết tay qua `SqlQuery`;
  - nhóm kết nối Npgsql để mặc định: đặt `Maximum Pool Size=50` cho một máy.

### 2.5 PostgreSQL 16
- **Đã quyết 2026-12-17: giữ bản 16** (đề xuất cũ là 18: hỗ trợ tới cuối 2030, có `uuidv7()`). Bản 16 có sẵn trong Ubuntu 24.04, trùng bản dev và Testcontainers, hỗ trợ tới 11/2028; trước hạn đó nâng bằng `pg_upgrade` (`runbook.md` mục 18).
- **Mã định danh:** `ClientId` của phiếu (BR-185, BR-199) dùng **UUID v7**. Phần đầu của nó là thời gian, nên các mã mới nằm cạnh nhau trong chỉ mục, ghi nhanh hơn UUID ngẫu nhiên. Điện thoại tự sinh UUID v7 bằng vài dòng JavaScript (48 bit thời gian + phần ngẫu nhiên từ `crypto.getRandomValues`). Máy chủ dùng `Guid.CreateVersion7()` có sẵn trong .NET.
- **Kiểu dữ liệu:**
  - thời điểm: `timestamptz` (UTC);
  - ngày nghiệp vụ: cột `date` riêng (BR-202);
  - tiền: `numeric(18,0)` (BR-62);
  - tọa độ: hai cột `double precision` có chỉ mục chung, chưa cần PostGIS (operations-security 2.5);
  - trường tùy biến: `jsonb` với chỉ mục GIN (BR thông tin thêm).
- **Chỉ mục một phần:** `WHERE NOT is_deleted` cho các bảng chứng từ. Chỉ mục nhỏ hơn và đúng với mọi truy vấn thường ngày.
- **Không cần chia bảng** (partitioning) tới khoảng 50 triệu dòng. Theo ước lượng ở operations-security mục 1, 5 năm khi mở rộng gấp 10 mới khoảng 8 triệu dòng.
- **Cấu hình máy 16 GB RAM:**
  - `shared_buffers` 4 GB, `effective_cache_size` 10 GB, `work_mem` 32 MB, `max_connections` 100;
  - `wal_level=replica`, `archive_mode=on` (sao lưu liên tục, operations-security 3.11);
  - bật `pg_stat_statements` (đi kèm PostgreSQL).
- **Công cụ sao lưu:** `pg_basebackup` cùng lưu trữ WAL là đủ. Công cụ chuyên như pgBackRest tiện hơn nhưng là **thành phần mới, phải hỏi**.
- **Đã loại:** SQL Server (tốn giấy phép khi dữ liệu lớn); SQLite (một người ghi một lúc, không hợp với đợt gửi dồn); MongoDB (chứng từ, tồn kho, đối chiếu cần giao dịch và ràng buộc chặt).

### 2.6 Identity: mật khẩu và hai lớp
- **Cookie:** `HttpOnly`, `Secure`, `SameSite=Lax`. Chuyên viên nhớ 30 ngày, văn phòng 12 giờ (`security.md`). Kiểm security stamp mỗi 5 phút, để đăng xuất từ xa có hiệu lực nhanh (BR-203).
- **Mật khẩu, không dùng passkey** (quyết định 2026-12-15, BR-210). Identity băm mật khẩu bằng PBKDF2 có muối; giữ mặc định của .NET 10.
  - Văn phòng cấp tài khoản và cài máy (BR-209); chuyên viên tự đặt mật khẩu mới tại buổi bàn giao.
  - **Hai lớp thực tế:** muốn vào được máy chủ phải có **máy đã được văn phòng đưa vào mạng Tailscale** và **đúng mật khẩu**. Lộ mật khẩu mà không có máy thì vẫn không vào được.
  - Danh sách mật khẩu phổ biến (khoảng 10.000 dòng) để dạng tệp trong repo, kiểm trong `PasswordValidator` riêng; không cần gói mới.
  - BR-205 (mã TOTP cho Admin, Tổng hợp) giữ nguyên.
- **Giới hạn đăng nhập sai:** khóa 15 phút sau 5 lần (đã có). Giới hạn tần suất theo số điện thoại (operations-security 3.1).

### 2.7 Leaflet 1.9 và bản đồ
- **Dùng 1.9.x:** Leaflet 2.0 vẫn đang beta (bản beta 4 ngày 12/11/2026), các plugin `markercluster` và `heat` chưa chắc chạy được trên 2.0.
- **Nền bản đồ:** máy chủ bản đồ chung của OpenStreetMap có quy định dùng công bằng, không dành cho ứng dụng dùng nhiều. Mỗi lần xem bản đồ, trình duyệt cũng gửi địa chỉ mạng và vùng đang xem ra máy chủ nước ngoài.
  - Trước mắt: dùng nền OSM ở khu văn phòng (khoảng 40 người, ít tải), ghi rõ nguồn bản đồ.
  - Khi mở rộng hoặc muốn không gửi gì ra ngoài: **tự lưu ô bản đồ** của 6 tỉnh trên máy chủ (một tệp ô bản đồ vài GB). Đây là thành phần mới, phải hỏi.
  - Khu điện thoại **không tải Leaflet** (đã chốt); chỉ hiện ảnh bản đồ tĩnh nhỏ hoặc khoảng cách bằng chữ.
- **Dữ liệu điểm:** gửi mảng gọn, gom cụm, chỉ trong khung đang xem (operations-security 2.4).
- **Chú thích:** chỉ dùng `textContent`, hoặc ghép chuỗi đã qua `esc()`; không đưa chuỗi người dùng gõ vào `bindPopup` dưới dạng HTML thô.

### 2.8 Chart.js, ClosedXML, Serilog
- **Chart.js 4:** chỉ ở khu văn phòng; mỗi trang chỉ tải khi có biểu đồ. Màu theo hướng dẫn trong `design-system.md`.
- **ClosedXML:** giấy phép MIT.
  - Xuất: ghi giá trị, không ghi công thức; chặn ô bắt đầu bằng `= + - @` (operations-security 3.7).
  - Nhập: đọc theo dòng; giới hạn kích thước và số dòng.
  - Tệp lớn (trên 100.000 dòng) tốn bộ nhớ, nên báo cáo dài thì chia theo tháng.
- **Serilog → tệp:** mỗi ngày một tệp, giữ 30 ngày, giới hạn dung lượng. Ghi dạng JSON để dễ tìm. Che số điện thoại, không bao giờ ghi mật khẩu hay token.

### 2.9 Tác vụ đêm
- `BackgroundService` có sẵn của .NET. Mỗi Job ghi `JobRun`, chạy bù khi khởi động, chạy lại vẫn ra cùng kết quả (operations-security 2.9).
- **Đã loại:** Hangfire, Quartz (gói mới; chưa cần với 6 Job).

### 2.10 Bảng tin trực tiếp: hỏi định kỳ, không giữ kết nối
- Giữ cách **hỏi định kỳ có ETag** (BR-143). Chịu được sóng yếu và máy ngủ, không cần giữ kết nối.
- **Đã loại:** SignalR và WebSocket cho điện thoại (mất kết nối liên tục khi đi đường). Với TV trong văn phòng có thể dùng Server-Sent Events (có sẵn trong ASP.NET Core) nếu muốn cập nhật tức thì. Không bắt buộc.

---

## 3. Công nghệ phía điện thoại

### 3.1 Làm việc khi mất mạng
- **Service Worker:** chỉ cache **vỏ trang** (CSS, JS, phông, trang "Hôm nay" gần nhất) để mở app khi mất sóng. **Không cache** dữ liệu khách hay phiếu bằng Service Worker.
- **IndexedDB** giữ phiếu chờ gửi và ảnh dạng Blob (BR-185). Gửi lại khi mở app, khi có sự kiện `online`, và mỗi 60 giây khi app đang mở (operations-security 2.1).
- **iPhone (Safari) có thể xóa dữ liệu:**
  - Safari xóa dữ liệu do trang tự ghi (gồm IndexedDB) sau **7 ngày dùng Safari mà không mở trang đó**;
  - app đã **thêm ra màn hình chính** có bộ đếm riêng, đếm lại mỗi lần mở;
  - nhưng từng có báo lỗi về dữ liệu bị xóa cả ở app đã thêm ra màn hình chính.
- **Cách làm:**
  1. Bắt buộc thêm app ra màn hình chính khi cài đặt (có hướng dẫn kèm ảnh).
  2. Mỗi lần mở app gọi `navigator.storage.persist()` để xin lưu bền.
  3. Phiếu chờ quá `PendingAlertHours` thì báo Giám sát (BR-199).
  4. Trước ngày nghỉ dài, nhắc gửi hết phiếu chờ.
  5. Thử thực tế trên iPhone của chuyên viên trước khi chạy thật.
- **Không có Background Sync trên iPhone,** nên không dựa vào nó. Android có thì dùng thêm.

### 3.2 Vị trí
- `getCurrentPosition` với `enableHighAccuracy: true`, `maximumAge: 0`, `timeout: 15000`. Lấy **một lần** khi mở Hôm nay hoặc lập phiếu (BR-120, BR-191), không dùng `watchPosition`.
- Lưu cả `accuracy`. Độ chính xác kém hơn 100 m thì báo "Vị trí chưa chính xác, ra chỗ thoáng" và cho thử lại.
- Người dùng từ chối quyền thì phiếu vẫn lưu, ghi "chưa có vị trí" (BR-33, BR-208).
- Chỉ chạy trên HTTPS. iPhone có thể hỏi lại quyền vị trí ở mỗi phiên; màn giải thích (BR-208) chuẩn bị trước cho chuyên viên.

### 3.3 Camera và ảnh
- **`getUserMedia`** (camera trong trang) thay vì `<input type="file" capture>`: không có nút chọn ảnh có sẵn (BR-161); vẽ được khung và in giờ, tọa độ lên ảnh.
- **Đường đi của ảnh** (`camera.js`, `photo.js`):
  1. Chụp một khung hình từ video vào canvas.
  2. Thu nhỏ cạnh dài về 1280 px, xuất JPEG chất lượng 0,7 (khoảng 150–300 KB). Ảnh vẽ lại qua canvas nên tự mất EXIF.
  3. Tạo thêm ảnh nhỏ 320 px cho danh sách và bảng tin, để máy chủ **không cần thư viện xử lý ảnh**.
  4. Tính **dHash 64 bit**: thu về 9×8 điểm xám, so từng điểm với điểm bên phải.
  5. Gửi ảnh lớn, ảnh nhỏ, dHash, giờ chụp, tọa độ.
- **Máy chủ:** kiểm byte đầu JPEG, kích thước, dung lượng, giờ chụp (BR-161, operations-security 3.8). Lưu theo đường dẫn `uploads/yyyy/mm/<guid>.jpg`.
- Có máy cũ không cho camera trong trang. Khi đó dùng `<input capture="environment">`: vẫn mở thẳng camera, nhưng phiếu ghi cờ "chụp bằng camera hệ thống" để Giám sát biết.

### 3.4 Chữ ký
- **Chữ ký** (`signature.js` tự viết, không dùng thư viện signature_pad): vẽ trên canvas, lưu PNG kèm danh sách nét (để vẽ lại khi cần). Ký bằng ngón tay, khung cao ít nhất 140 px (demo đã làm như vậy).

### 3.5 Ngân sách trang khu điện thoại
| Thành phần | Tối đa (sau nén) |
|---|---|
| HTML trang Hôm nay | 30 KB |
| CSS (Bootstrap + site) | 35 KB |
| JS (htmx + mã riêng) | 40 KB |
| Phông Be Vietnam Pro | 2 độ đậm, chỉ bộ chữ Latin + tiếng Việt, khoảng 60 KB, cache lâu |
| **Lần đầu tổng** | **≤ 170 KB** |
| **Các lần sau** | chỉ HTML (≤ 30 KB) |

Kiểm bằng Lighthouse ở chế độ "Slow 4G", máy giả lập 360 px: hiện nội dung chính dưới 2,5 giây.

---

## 4. Mạng: Tailscale

### 4.1 Cách chạy
- Đường WireGuard mã hóa đầu-cuối giữa từng điện thoại và mini PC. Không nối thẳng được (NAT nhà mạng) thì đi vòng qua máy chuyển tiếp DERP, vẫn mã hóa.
- `tailscale serve` giữ HTTPS bằng chứng chỉ cấp cho tên `*.ts.net`, chuyển vào `localhost:5000`. Serve gửi kèm header `Tailscale-User-Login` và tự xóa header giả do người dùng gửi.
- ACL, gắn thẻ thiết bị, hết hạn khóa: xem operations-security mục 8.

### 4.2 Ảnh hưởng tới ứng dụng
- **Địa chỉ người dùng:** mọi yêu cầu đến từ localhost. Giới hạn tần suất theo tài khoản, không theo IP (operations-security 3.1).
- **Tên miền gốc:** cookie, CSP đều đặt theo một tên cố định (mục 4.3).
- **Mất kết nối Tailscale:** app hiện "Bật Tailscale để gửi phiếu"; phiếu vẫn nằm trong máy.

### 4.3 Phải chốt tên miền trước ngày chạy thật
Các thứ dưới đây **gắn chặt với tên miền** (origin) của trang:

| Gắn với tên miền | Nếu đổi tên |
|---|---|
| IndexedDB (phiếu chờ gửi) | **Mất các phiếu chưa gửi** |
| Service Worker, cache vỏ trang | Tải lại từ đầu |
| Cookie "nhớ 30 ngày" | Mọi người đăng nhập lại |
| Quyền camera, vị trí | Hỏi lại |

Chọn Tailscale trả phí (tên `*.ts.net`) rồi sau này chuyển sang tự dựng Headscale (tên khác) thì **sẽ đổi tên miền**. Vì vậy:
- chọn phương án A hay B **trước** ngày chạy thật; hoặc
- dùng ngay một **tên miền nội bộ của công ty** (ví dụ `dms.<tên-miền-công-ty>`) trỏ vào máy chủ trong mạng riêng, có chứng chỉ riêng. Tên này giữ nguyên dù đổi A sang B.

Nếu buộc phải đổi tên: trước ngày đổi, yêu cầu mọi người gửi hết phiếu chờ; trang cũ hiện thông báo chuyển sang địa chỉ mới.

---

## 5. Hiệu năng không cần thêm thành phần

### 5.1 Có sẵn trong ASP.NET Core
- **`MapStaticAssets`:** khi build, tạo sẵn tệp nén Brotli/Gzip và gắn dấu vân tay vào tên tệp CSS, JS. Trình duyệt cache lâu, đổi bản là tải tệp mới. Không cần npm.
- **Nén phản hồi** (`ResponseCompression`, Brotli) cho HTML do máy chủ tạo.
- **Output caching** 30 giây cho trang tổng hợp của văn phòng (khóa theo phạm vi người xem), 5 phút cho dữ liệu bản đồ gộp.
- **Giới hạn tần suất** (`RateLimiter`): đăng nhập, gửi ảnh, xuất Excel.
- **`/health`** với `HealthChecks`: CSDL, ổ đĩa, tuổi bản sao lưu, Job đêm.

### 5.2 Vì sao giờ phải tự làm
Trước đây Cloudflare nén và cache tệp tĩnh ở máy chủ của họ. `tailscale serve` chỉ chuyển tiếp, nên **ứng dụng phải tự nén và tự cache** như mục 5.1. Đường WireGuard thêm khoảng 60–80 byte mỗi gói, không đáng kể.

---

## 6. Kiểm thử và phát hành
- **xUnit + Testcontainers (PostgreSQL 16):** mỗi BR một test, chạy trên CSDL thật, gồm các bẫy ở operations-security mục 6.
- **Test giao diện:** Playwright chạy ngoài ứng dụng (như cách đã kiểm demo), giả lập 360 px, mất mạng, từ chối quyền vị trí. Là công cụ kiểm, không vào ứng dụng.
- **Thử tải:** k6, kịch bản gửi dồn (operations-security 1.3).
- **CI:** GitHub Actions. Build, test, `dotnet list package --vulnerable`, kiểm định dạng, Lighthouse cho trang Hôm nay.
- **Phát hành:** `dotnet publish` ra thư mục có số phiên bản; sao lưu CSDL; chạy migration; đổi đường dẫn dịch vụ sang thư mục mới; giữ thư mục cũ để quay lại.

---

## 7. Cần chốt
| # | Việc | Đề xuất |
|---|---|---|
| 1 | htmx 2.x hay 4.0 | 2.x, nâng sau khi 4.x ổn định |
| 2 | ~~PostgreSQL 18 thay "16+"~~ | **Đã quyết 2026-12-17:** PostgreSQL 16 cho mọi nơi (dev, test, máy chủ) |
| 3 | ~~Passkey~~ | **Đã quyết 2026-12-15:** dùng mật khẩu, văn phòng cấp tài khoản và cài máy (BR-209, BR-210) |
| 4 | Tên miền cố định trước ngày chạy thật | Tên miền nội bộ của công ty |
| 5 | Tự lưu ô bản đồ thay nền OSM chung | Khi mở rộng; thành phần mới |
| 6 | pgBackRest cho sao lưu | Không bắt buộc; thành phần mới |

## Nguồn
- .NET support policy: https://dotnet.microsoft.com/platform/support/policy/dotnet-core
- EF Core 10 có gì mới: https://learn.microsoft.com/ef/core/what-is-new/ef-core-10.0/whatsnew
- Passkey trong ASP.NET Core Identity: https://learn.microsoft.com/aspnet/core/security/authentication/passkeys
- PostgreSQL versioning policy: https://www.postgresql.org/support/versioning
- htmx 4.0.0 phát hành: https://four.htmx.org/announcements/2026-08-28-htmx-4.0.0-is-released/
- Leaflet releases: https://github.com/Leaflet/Leaflet/releases
- WebKit, chính sách lưu trữ: https://webkit.org/?p=14403
- MDN, hạn mức lưu trữ: https://developer.mozilla.org/docs/Web/API/Storage_API/Storage_quotas_and_eviction_criteria
- Tailscale Serve: https://tailscale.com/kb/1312/serve
