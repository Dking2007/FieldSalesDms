# Vận hành, chịu tải & an ninh

Tài liệu này trả lời bốn câu hỏi trước khi đưa phần mềm vào dùng thật:
1. Khi số người tăng hoặc vào giờ cao điểm, hệ thống có chịu được không?
2. Các thành phần phối hợp với nhau ra sao, và khi một phần hỏng thì chuyện gì xảy ra?
3. Còn những điểm yếu, lỗ hổng nào mà tài liệu hiện tại chưa nói tới?
4. Làm sao để duy trì phần mềm lâu dài?

Bổ sung cho `architecture.md` và `security.md`. Các đề xuất về nghiệp vụ đã duyệt ngày 2026-12-15 thành BR-199..206; biện pháp kỹ thuật chép vào `security.md`. Mục 7 còn 5 việc chờ quyết định.
Mức độ: **Cao** = phải làm trước khi chạy thật; **Vừa** = làm trong 3 tháng đầu; **Thấp** = làm khi mở rộng.

---

## 1. Ước lượng tải

### 1.1 Số liệu đầu vào
| Đại lượng | Hiện tại | Khi mở rộng ×10 | Căn cứ |
|---|---|---|---|
| Chuyên viên | 30 | 300 | `requirements.md` |
| Người dùng văn phòng (kể cả TV) | 8 | 40 | 4 vai trò × phân hiệu |
| Phiếu đơn / người / ngày | 7 | 7 | `R[].visits` trong demo: 3–7 |
| Phiếu nhận / người / ngày | 1–3 | 1–3 | BR-194 |
| Ảnh / phiếu | 1 (≈ 250 KB sau nén 1280 px, JPEG 70%) | như trên | BR-37 |
| Điểm bán | ≈ 5.100 | ≈ 50.000 | 6 phân hiệu trong demo |

### 1.2 Kết quả
| Chỉ số | Hiện tại | ×10 | Nhận xét |
|---|---|---|---|
| Phiếu / ngày | ≈ 270 | ≈ 2.700 | Rất nhỏ với PostgreSQL |
| Ảnh / ngày | ≈ 70 MB | ≈ 700 MB | **Ổ đĩa là giới hạn thật**, không phải CPU |
| Ảnh / năm (giữ hết) | ≈ 20 GB | ≈ 200 GB | Cần `RetentionJob` và ổ 1 TB |
| Dòng phiếu sau 5 năm | ≈ 0,8 triệu | ≈ 8 triệu | Ổn nếu có chỉ mục và bảng tổng hợp |
| Yêu cầu / giây lúc dồn nhất | < 1 | ≈ 10 | Xem 1.3 |
| Dữ liệu vào lúc dồn nhất | ≈ 0,3 MB/s | ≈ 2,5 MB/s (≈ 20 Mbit/s) | Đường mạng văn phòng phải ≥ 50 Mbit/s chiều lên/xuống |

### 1.3 Giờ cao điểm
Có ba đợt dồn:

| Giờ | Chuyện gì xảy ra | Tải |
|---|---|---|
| 06:30–08:30 | Nhập hàng ở nhà phân phối, mở Hôm nay (lấy vị trí, gợi ý ghé) | Đọc nhiều, ghi ít |
| 11:00–12:30 | Chuyên viên về vùng có sóng, phiếu chờ gửi tự gửi cùng lúc | **Ghi dồn + ảnh** |
| 17:00–20:00 | Gửi nốt phiếu, chốt ngày, văn phòng xem báo cáo | Ghi + truy vấn báo cáo |

Trường hợp xấu nhất khi ×10: 300 người, mỗi người 10 phiếu chờ, gửi trong 5 phút → 3.000 phiếu + 3.000 ảnh trong 300 giây ≈ **10 yêu cầu/giây, 2,5 MB/s**.
Một máy mini PC chạy Kestrel xử lý hàng nghìn yêu cầu/giây, nên **CPU và bộ nhớ không phải vấn đề**. Rủi ro thật nằm ở năm chỗ:
- máy chỉ có một (mất điện, hỏng ổ, mất mạng là dừng cả phòng);
- ổ đĩa đầy vì ảnh;
- truy vấn báo cáo chậm dần khi dữ liệu tăng;
- tranh chấp khi nhiều phiếu của cùng một người đến cùng lúc (tồn trên tay);
- tác vụ đêm bị bỏ lỡ khi máy khởi động lại.

**Kết luận:** kiến trúc nguyên khối trên một máy là **đủ cho tới khoảng 100–150 chuyên viên**. Trên mức đó, xem lộ trình ở mục 5. Không cần Redis, hàng đợi hay microservices.

---

## 2. Thuật toán và cách làm cho từng tình huống

### 2.1 Gửi phiếu không trùng, không mất (mất mạng, gửi lại)
Vấn đề: sóng yếu, điện thoại gửi một phiếu hai lần, hoặc gửi xong nhưng không nhận được trả lời.

- **Khóa chống trùng (idempotency key):** mỗi phiếu có `ClientId` là UUID sinh trên máy lúc lập (BR-185 đã yêu cầu). Bảng `Visit` và `StockReceipt` có **chỉ mục duy nhất** trên `(RepId, ClientId)`. Máy chủ dùng `INSERT … ON CONFLICT (RepId, ClientId) DO NOTHING` rồi trả về phiếu đã có. Gửi 10 lần vẫn chỉ một phiếu.
- **Gửi lại có giãn cách:** `outbox.js` thử lại theo hàm mũ có nhiễu: chờ `min(5 phút, 2^n giây) × ngẫu nhiên(0,5–1,5)`. Nhờ vậy 300 máy có sóng cùng lúc không bắn cùng một giây.
- **Gửi theo thứ tự lập:** phiếu nhận hàng gửi trước phiếu đơn cùng ngày, để máy chủ kiểm tồn đúng (bán sau khi đã nhập).
- **Ảnh tách khỏi phiếu:** gửi ảnh trước, nhận `PhotoId`; rồi gửi phiếu kèm `PhotoId`. Ảnh hỏng giữa chừng thì chỉ gửi lại ảnh.
- **Không có Background Sync trên iPhone:** không dựa vào nó. Gửi khi mở app, khi sự kiện `online` bắn ra, và mỗi 60 giây khi app đang mở.

### 2.2 Không bán quá tồn khi nhiều phiếu đến cùng lúc
Vấn đề: hai phiếu đơn của cùng một người đến song song, mỗi phiếu tự thấy "còn đủ", tổng lại vượt tồn (vi phạm BR-25).

- Trong `VisitService.Save`, mở giao dịch và gọi `SELECT pg_advisory_xact_lock(@repId)`. Phiếu của **cùng một chuyên viên** xếp hàng, người khác không bị chặn. Khóa tự nhả khi giao dịch xong.
- **Tồn trên tay tính nhanh:** BR-21 yêu cầu luôn tính từ chứng từ. Cộng lại toàn bộ chứng từ mỗi lần sẽ chậm dần. Cách làm:
  - bảng `RepStockSnapshot(RepId, ProductId, BusinessDate, Qty)` ghi lúc chốt ngày (BR-40);
  - tồn hiện tại = snapshot gần nhất + Σ chứng từ sau ngày đó; mỗi lần chỉ cộng **chứng từ của một ngày**;
  - snapshot chỉ là bộ đệm. `ComplianceJob` hằng đêm cộng lại từ đầu để đối chiếu, lệch thì báo và tính lại. BR-21 vẫn đúng.
- Phiếu offline đến mà tồn không đủ: giữ phiếu ở trạng thái `NeedsFix` và báo chuyên viên sửa (BR-185 đã có), không từ chối im lặng.

### 2.3 Bảng tin trực tiếp và TV không làm nặng máy chủ
> Không dùng bảng `LiveEvent` nữa: bảng tin đọc thẳng từ phiếu theo thời điểm nhận (`architecture.md` mục 6). Các ý còn lại vẫn áp dụng.
Vấn đề: 40 màn hình hỏi máy chủ mỗi 15 giây (BR-143).

- **Bảng sự kiện ghi trong cùng giao dịch** (transactional outbox): lưu phiếu và dòng `LiveEvent` trong **một giao dịch**, nên không bao giờ có phiếu mà không có sự kiện, hay ngược lại.
- **Lấy theo mã cuối (keyset):** trình duyệt gửi `?after=<id cuối>`; truy vấn `WHERE Id > @after AND <phạm vi> ORDER BY Id LIMIT 200` dùng khóa chính, luôn nhanh.
- **Trả 304 khi không có gì mới:** ETag = id cuối. Phần lớn lần hỏi chỉ tốn vài byte.
- **Ngừng hỏi khi tab ẩn** (`visibilitychange`), và giãn dần 15 → 30 → 60 giây khi 5 lần liền không có gì mới. TV tự trở lại 15 giây khi có việc mới.
- 40 màn hình × 1 lần / 15 giây ≈ 3 yêu cầu/giây, gần như không tốn gì.

### 2.4 Bản đồ hàng chục nghìn điểm bán
- Máy chủ chỉ trả điểm trong khung đang xem (bbox) với mức phóng đủ gần. Xem xa thì trả **số gộp theo xã/phân hiệu** đã tính sẵn ban đêm (giống cách TV ẩn điểm bán khi xem xa, `WallFarZoom`).
- Dữ liệu điểm gửi dạng mảng gọn `[id, lat, lng, hạng, trạng thái]` thay vì đối tượng đầy đủ: 50.000 điểm ≈ 1,5 MB nén còn ≈ 300 KB. Có ETag theo ngày.
- Gom cụm ở máy chủ (`GridCluster`); `Leaflet.markercluster` chưa được duyệt (`architecture.md` mục 2).

### 2.5 "Điểm nào gần tôi" (nơi quen, gợi ý ghé)
- Lọc trước bằng khung vuông: `lat BETWEEN @lat±Δ AND lng BETWEEN @lng±Δ`, với Δ đổi từ `FamiliarPlaceRadiusMeters`. Có chỉ mục `(Lat, Lng)`. Sau đó mới tính Haversine trên vài chục điểm còn lại.
- Với 50.000 điểm vẫn dưới 5 ms. Chưa cần PostGIS. Nếu sau này cần vùng phức tạp (ranh giới xã), PostGIS là **tiện ích mở rộng mới, phải hỏi trước**.

### 2.6 Chặn điểm bán trùng
Ba lớp, từ rẻ tới đắt:
1. **Số điện thoại chuẩn hóa** (BR-152): bỏ ký tự lạ, đổi đầu số cũ. Trùng → gợi ý mở điểm đã có (đã làm trong demo).
2. **Tên gần giống + gần nhau:** so tên đã bỏ dấu và bỏ các chữ "tạp hóa, cửa hàng, quán, đại lý"; khoảng cách Levenshtein ≤ 2 **và** cách nhau ≤ 300 m → cờ "có thể trùng". Làm trong C#, không cần thư viện. (`pg_trgm` nhanh hơn khi rất nhiều điểm, nhưng là tiện ích mới, phải hỏi.)
3. **Ảnh mặt tiền:** dHash 64 bit (BR-161), khoảng cách Hamming ≤ 10 trong 500 m → đề xuất gộp (BR-57).

### 2.7 Phát hiện gian lận vị trí và ảnh
Trình duyệt **không biết** máy có cài app giả GPS hay không. Vì vậy dựa vào dấu hiệu bất thường, chỉ gắn cờ để Giám sát xem, không tự phạt:

| Dấu hiệu | Cách tính | Cờ |
|---|---|---|
| Tốc độ phi lý | Khoảng cách Haversine giữa hai phiếu liền nhau / chênh giờ > 120 km/h | `ImpossibleSpeed` |
| Tọa độ lặp y hệt | ≥ 3 phiếu khác điểm bán có cùng lat/lng tới 6 chữ số | `SameCoords` |
| Độ chính xác lạ | `accuracy` = 0 hoặc đúng một số tròn lặp lại | `OddAccuracy` |
| Ảnh lặp | dHash trùng (Hamming ≤ 6) với ảnh của 30 ngày trước | `DuplicatePhoto` (BR-161) |
| Ảnh cũ | giờ chụp cách giờ lưu > `PhotoMaxAgeMinutes` | đã có (BR-161) |
| Đồng hồ máy sai | xem 3.6 | `ClockSkew` |

### 2.8 Báo cáo không chậm dần theo năm
- **Khối số liệu ngày** (`SalesCube`, đã có trong `architecture.md`): bảng tổng hợp `ngày × xã × sản phẩm × chuyên viên`. Tính lại **chỉ những ngày có thay đổi** (đánh dấu khi lưu, sửa, hủy phiếu), không tính lại cả năm.
- Báo cáo, Phân tích, KPI đọc từ khối này, không quét bảng phiếu gốc.
- Chỉ mục tối thiểu:
  - `Visit(RepId, BusinessDate)`, `Visit(OutletId, BusinessDate DESC)`;
  - `StockReceipt(RepId, BusinessDate)`, `StockReceipt(DistributorId, BusinessDate)`;
  - `LiveEvent(Id)` (khóa chính), `AuditLog(EntityType, EntityId)`.
- Bật `pg_stat_statements` (đi kèm PostgreSQL) để thấy truy vấn chậm nhất mỗi tuần.

### 2.9 Tác vụ đêm không bị bỏ lỡ
Các Job chạy trong ứng dụng (`Jobs/`). Nếu máy khởi động lại lúc 01:00, việc của đêm đó bị mất.
- Bảng `JobRun(Name, BusinessDate, StartedAt, FinishedAt, Status)`. Mỗi lần ứng dụng khởi động và mỗi 10 phút: việc nào của ngày nghiệp vụ trước **chưa có dòng Finished** thì chạy bù.
- Mỗi Job **chạy lại nhiều lần vẫn ra cùng kết quả** (idempotent): xóa rồi ghi lại kết quả của ngày đó trong một giao dịch.
- Khóa `pg_try_advisory_lock(<mã job>)` để không chạy hai bản cùng lúc (cần khi sau này có nhiều máy chạy ứng dụng).

### 2.10 Nhật ký sửa đổi không ai sửa lén được
BR-61 ghi nhật ký, nhưng người có quyền vào CSDL vẫn có thể sửa nhật ký.
- **Chuỗi băm:** mỗi dòng `AuditLog` có `Hash = SHA-256(Hash dòng trước ‖ nội dung dòng)`. Sửa hay xóa một dòng giữa chừng làm đứt chuỗi.
- Job đêm kiểm lại chuỗi. Mỗi tối gửi băm cuối ngày ra một nơi khác (email nội bộ hoặc ổ sao lưu) để đối chiếu.

---

## 3. Điểm yếu và lỗ hổng tìm thêm

Tài liệu hiện tại **chưa nói** tới những điểm dưới đây.

| # | Điểm yếu | Tình huống xảy ra | Cách chặn | Mức |
|---|---|---|---|---|
| 3.1 | **Giới hạn tần suất theo IP bị sai sau bộ chuyển tiếp** (nay là `tailscale serve`) | Mọi yêu cầu đến từ bộ chuyển tiếp trên cùng máy, ứng dụng thấy cùng một IP. Một người gõ sai mật khẩu nhiều lần là **khóa cả phòng**; ngược lại kẻ tấn công không bị giới hạn | Chia giới hạn theo **số điện thoại đăng nhập + thiết bị Tailscale** (`Tailscale-User-Login`, chỉ tin khi đến từ localhost). Thử với hai điện thoại khác nhau | **Cao** |
| 3.2 | **XSS qua bản đồ và TV** | Tên điểm bán, ghi chú do chuyên viên gõ được ghép thẳng vào HTML của chú thích Leaflet (`bindTooltip`, `bindPopup` nhận HTML). Gõ `<img onerror=…>` vào tên điểm là chạy mã trên máy Trưởng phòng và TV | Mọi chuỗi người dùng nhập phải **mã hóa HTML** trước khi ghép vào chú thích (hàm `esc()` chung). Bật **Content-Security-Policy** có nonce, cấm script inline lạ. Có test cho tên điểm chứa thẻ HTML | **Cao** |
| 3.3 | **Ảnh và chứng từ xem được nếu đoán đúng đường dẫn** (IDOR) | Tên file là GUID nhưng GUID không phải quyền. Nếu endpoint ảnh chỉ kiểm "đã đăng nhập", Giám sát tỉnh này xem được ảnh tỉnh khác | Endpoint ảnh kiểm **phạm vi theo từng ảnh** qua `ScopeService` (ảnh thuộc phiếu nào, phiếu thuộc ai). Test: Giám sát Lạng Sơn mở ảnh của Ninh Bình phải nhận 404 | **Cao** |
| 3.4 | **Mất điện thoại khi đang nhớ đăng nhập 30 ngày** | Người nhặt được máy mở app, thấy danh sách khách và số điện thoại, lập phiếu giả. Phiếu chờ gửi trong IndexedDB chứa ảnh, số điện thoại | Màn **"Thiết bị đang đăng nhập"** cho Admin và chính chuyên viên, có nút đăng xuất từ xa (đổi security stamp). Khi đăng xuất thì xóa IndexedDB. Hỏi lại mật khẩu khi mở app sau 7 ngày không dùng. Phiếu chờ quá 72 giờ chưa gửi được thì báo Giám sát | **Cao** |
| 3.5 | **Lấy lại mật khẩu qua điện thoại dễ bị lừa** | "Quên mật khẩu? Gọi Giám sát". Kẻ gian giả giọng chuyên viên gọi xin cấp lại | Giám sát chỉ cấp **mật khẩu tạm dùng một lần**, bắt đổi ngay, gửi vào số điện thoại đã đăng ký chứ không đọc qua cuộc gọi. Ghi nhật ký người cấp | Vừa |
| 3.6 | **Phiếu offline tin đồng hồ của máy** | BR-185 giữ "đúng giờ lúc lập". Chỉnh giờ điện thoại lùi lại là lập được phiếu "hôm qua" để né chốt ngày hoặc KPI | Lưu cả **giờ máy** và **giờ máy chủ nhận**. Giờ máy lệch giờ máy chủ quá 10 phút lúc có mạng → cờ `ClockSkew`. Giờ lập sớm hơn lần gửi thành công trước đó → cờ. Phiếu có giờ thuộc ngày đã chốt → `NeedsFix` | **Cao** |
| 3.7 | **Chèn công thức vào file Excel** | Tên điểm "=HYPERLINK(…)" khi xuất Excel thành công thức chạy trên máy văn phòng | Khi xuất bằng ClosedXML, ô chuỗi bắt đầu bằng `= + - @` thêm dấu `'` phía trước. Khi nhập, giới hạn 10 MB, ≤ 50.000 dòng, chỉ đọc giá trị, không đọc công thức | Vừa |
| 3.8 | **Tải ảnh làm đầy ổ** | Tài khoản bị chiếm gửi liên tục ảnh 2 MB | Giới hạn **mỗi người 300 ảnh/ngày** và tốc độ gửi ảnh. Kiểm byte đầu file (JPEG `FF D8 FF`, PNG `89 50 4E 47`), kích thước ảnh ≤ 2560 px. Cảnh báo khi ổ còn < 20% | Vừa |
| 3.9 | **Ảnh chưa được làm sạch** | Ảnh có thể mang dữ liệu thừa hoặc là file khác giả đuôi JPEG | Trình duyệt đã vẽ lại ảnh qua canvas (`camera.js`), nên ảnh gửi lên không còn EXIF. Muốn máy chủ **mã hóa lại** ảnh thì cần thư viện xử lý ảnh (ImageSharp hoặc SkiaSharp): **gói mới, phải hỏi**. Trước mắt: kiểm byte đầu + kích thước | Vừa |
| 3.10 | **Khóa bảo vệ cookie bị mất khi cài lại máy** | ASP.NET Core Data Protection mặc định lưu khóa trong hồ sơ người dùng. Cài lại máy hay chuyển máy là **mọi người bị đăng xuất**, phiếu đang mở lỗi token | Lưu khóa vào thư mục cố định (`PersistKeysToFileSystem`), mã hóa khóa, đưa vào bản sao lưu | **Cao** |
| 3.11 | **Chỉ sao lưu một lần mỗi đêm** | Ổ hỏng lúc 17:00 là mất cả ngày phiếu (RPO 24 giờ). Mã độc tống tiền mã hóa luôn ổ sao lưu đang cắm | Sao lưu liên tục: lưu trữ WAL của PostgreSQL (`archive_command`) + `pg_basebackup` hằng tuần → mất tối đa vài phút. Theo nguyên tắc **3-2-1**: 3 bản, 2 loại ổ, 1 bản ngoài văn phòng, mã hóa. Có một bản **không cắm thường trực**. Thử khôi phục mỗi tháng (đã có trong `security.md`) | **Cao** |
| 3.12 | **Mất cắp máy mini PC** | Trong ổ có số điện thoại chủ điểm bán, vị trí nhân viên, chữ ký | Mã hóa toàn ổ (LUKS hoặc BitLocker). Khóa máy trong tủ. Bản sao lưu cũng mã hóa | **Cao** |
| 3.13 | **Tailscale hoặc mạng ngoài gặp sự cố** | Không ai vào được, kể cả người ngồi trong văn phòng | Trong văn phòng truy cập thẳng qua mạng nội bộ (địa chỉ LAN, chứng chỉ nội bộ). Chuyên viên vẫn lập phiếu offline (BR-185) và gửi khi hệ thống trở lại | Vừa |
| 3.14 | **Màn hình TV dùng chung** | TV mở bằng tài khoản Trưởng phòng; ai đi ngang cũng bấm được sang trang quản trị | Tài khoản **Kiosk** chỉ xem A26/TV, không có menu khác. Liên kết TV có mã riêng, thu hồi được. Không để cookie của Admin trên máy chiếu | Vừa |
| 3.15 | **Thư viện JS lấy từ CDN có thể bị đổi** | LibMan tải từ CDN về `wwwroot/lib` | Ghim phiên bản, **commit luôn file đã tải** và lưu kèm mã băm SRI. CI chạy `dotnet list package --vulnerable` mỗi tuần, bật Dependabot | Vừa |
| 3.16 | **Admin không có lớp xác thực thứ hai** | Lộ mật khẩu Trưởng phòng là lộ toàn bộ dữ liệu và quyền sửa KPI | Bật **mã TOTP** (ứng dụng xác thực trên điện thoại) cho Admin và Bộ phận tổng hợp. Identity có sẵn tính năng này, **không cần gói mới**. Thêm Cloudflare Access cho `/admin` (đã gợi ý trong `security.md`) | **Cao** |
| 3.17 | **Lộ thông tin qua thông báo lỗi và nhật ký** | Trang lỗi in chuỗi kết nối hoặc stack trace. Serilog ghi cả mật khẩu và số điện thoại | `UseExceptionHandler` + trang lỗi chung ở môi trường thật. Lọc trường nhạy cảm trong Serilog. Thông báo đăng nhập sai không nói rõ sai số điện thoại hay mật khẩu | Vừa |
| 3.18 | **Nhúng trang vào web khác** (clickjacking) | Trang giả nhúng app trong khung để lừa bấm nút | Header `Content-Security-Policy: frame-ancestors 'none'`, `X-Content-Type-Options: nosniff`, `Referrer-Policy: same-origin` | Vừa |
| 3.19 | **Ranh giới ngày nghiệp vụ** | Phiếu lập 23:58, gửi lúc 00:05 thì rơi vào ngày nào? Máy chủ chạy UTC nên dễ tính nhầm ngày | `BusinessDate` tính từ **giờ lập** (giờ máy đã kiểm ở 3.6) theo `Asia/Ho_Chi_Minh` và lưu thành cột riêng. Test riêng cho các phiếu quanh nửa đêm | Vừa |
| 3.20 | **Tuân thủ Luật Bảo vệ dữ liệu cá nhân 2025** | Hệ thống xử lý vị trí nhân viên và số điện thoại, tên chủ điểm bán | Luật số 91/2025/QH15 và Nghị định 356/2025/NĐ-CP có hiệu lực từ 01/01/2026. Cần: văn bản đồng ý của nhân viên về vị trí; thông báo mục đích với chủ điểm bán; thời hạn lưu (đã có `LocationRetentionMonths`); quy trình xử lý yêu cầu xem hoặc xóa dữ liệu; báo cáo đánh giá tác động. **Nên nhờ pháp chế công ty rà lại** | **Cao** |

---

## 4. Các thành phần phối hợp ra sao

### 4.1 Một phiếu đơn đi qua hệ thống
```
Điện thoại                     Máy chủ (một giao dịch)                      Văn phòng
──────────                     ───────────────────────                      ─────────
Lập phiếu, chụp ảnh
  │ lưu IndexedDB (ClientId)
  │ có mạng?
  ├─ POST /field/photos ──────► kiểm byte đầu, kích thước, quyền
  │                             lưu uploads/yyyy/mm/<guid>.jpg → PhotoId
  ├─ POST /field/visits ──────► BEGIN
  │   (ClientId, PhotoId,       pg_advisory_xact_lock(RepId)
  │    giờ máy, GPS)            ON CONFLICT (RepId, ClientId) → trả phiếu cũ
  │                             kiểm tồn (snapshot + chứng từ hôm nay)
  │                             tính khoảng cách, gắn cờ (Far/NoGps/ClockSkew…)
  │                             INSERT Visit, VisitLine
  │                             INSERT LiveEvent  ◄── cùng giao dịch
  │                             đánh dấu SalesCube(ngày) cần tính lại
  │                             COMMIT
  ◄──────── 200 + phiếu ───────┘
  xóa khỏi IndexedDB                                     TV/A26: GET /live?after=id
                                                         ◄── sự kiện mới (≤ 15 s)
                               Ban đêm: SalesCube, KPI, Compliance, kiểm chuỗi băm
```

### 4.2 Khi một phần hỏng
| Thành phần hỏng | Ảnh hưởng | Hệ thống tự xử lý | Người phải làm |
|---|---|---|---|
| Sóng điện thoại | Không gửi được | Phiếu nằm trong máy, tự gửi lại (2.1) | Không |
| Ứng dụng web treo | Không ai vào được | Dịch vụ hệ điều hành tự khởi động lại; Job chạy bù (2.9) | Xem nhật ký |
| PostgreSQL dừng | Lỗi khi lưu | Điện thoại giữ phiếu, gửi lại sau | Khởi động lại, kiểm WAL |
| Ổ đĩa đầy | Không lưu được ảnh | Cảnh báo từ 80% | Dọn ảnh theo `RetentionJob`, thêm ổ |
| Mất điện | Dừng hẳn | UPS cho 15–30 phút, tắt máy an toàn; BIOS tự bật lại | Kiểm sau khi có điện |
| Mất Internet văn phòng | Chuyên viên không gửi được | Phiếu chờ trên máy | Văn phòng vào qua LAN (3.13) |
| Máy chủ điều phối Tailscale sự cố | Thiết bị đã kết nối vẫn chạy; thiết bị mới hoặc vừa khởi động lại có thể không vào được | Phiếu chờ trên máy | Văn phòng vào qua LAN; dùng phương án tự dựng (mục 8) thì tự khởi động lại |
| Mini PC hỏng hẳn | Dừng cho tới khi có máy mới | Không | Khôi phục từ sao lưu lên máy dự phòng, **mục tiêu dưới 4 giờ** |

### 4.3 Theo dõi
- Endpoint `/health` (có sẵn trong ASP.NET Core): kiểm CSDL, dung lượng ổ, tuổi bản sao lưu gần nhất, Job đêm qua.
- Dịch vụ theo dõi từ ngoài gọi `/health` mỗi phút, báo qua email hoặc Zalo cho người phụ trách.
- Mỗi sáng một email tóm tắt: số phiếu hôm qua, phiếu `NeedsFix`, cờ bất thường, dung lượng ổ, kết quả sao lưu.

---

## 5. Lộ trình khi mở rộng

| Giai đoạn | Quy mô | Cách chạy | Việc phải làm |
|---|---|---|---|
| 1 | ≤ 100–150 chuyên viên | Một mini PC: ứng dụng + PostgreSQL + ảnh | Mọi mục **Cao** ở phần 3; sao lưu WAL; máy dự phòng nguội đã cài sẵn |
| 2 | ≤ 500 | Tách PostgreSQL sang máy thứ hai; thêm **bản sao chạy song song** (streaming replication) để chuyển đổi khi máy chính hỏng | Báo cáo đọc từ bản sao; chuyển đổi dự phòng có hướng dẫn từng bước |
| 3 | > 500 hoặc nhiều đơn vị | 2+ máy chạy ứng dụng, phía trước là một máy chuyển tiếp trong mạng Tailscale | Khóa Data Protection dùng chung; ảnh chuyển sang kho lưu trữ dùng chung (ổ mạng hoặc kho kiểu S3 nội bộ); Job khóa bằng advisory lock (2.9) |

Mọi giai đoạn vẫn giữ stack đã chốt. Tới giai đoạn 3 mới cân nhắc thêm thành phần, và phải hỏi trước.

---

## 6. Duy trì lâu dài
- **Mỗi quy tắc BR có test**, kể cả các bẫy ở phần 3: tên điểm chứa HTML, mở ảnh khác phạm vi, gửi trùng `ClientId`, hai phiếu song song vượt tồn, phiếu quanh nửa đêm, đồng hồ máy sai.
- **CI trên GitHub Actions** mỗi lần đẩy code: build, `dotnet test` với Testcontainers, quét gói có lỗ hổng, kiểm định dạng. Nhánh `main` có bảo vệ, phải qua PR.
- **Thử tải trước khi chạy thật** bằng k6 (công cụ chạy ngoài, không thêm vào ứng dụng), mô phỏng 300 chuyên viên gửi dồn trong 5 phút (1.3). Mục tiêu: 95% yêu cầu dưới 500 ms, không lỗi.
- **Cập nhật an toàn:**
  - migration theo kiểu "mở rộng trước, thu hẹp sau": thêm cột mới, chạy song song, bản sau mới xóa cột cũ, để quay lại bản trước được;
  - giữ thư mục bản phát hành trước; quay lại bằng một lệnh;
  - sao lưu ngay trước khi chạy migration.
- **Cấu hình có nhật ký:** mọi tham số ở mục Cấu hình của `business-rules.md` sửa trên giao diện, ghi ai sửa, lúc nào, giá trị cũ.
- **Sổ tay vận hành** (`docs/runbook.md`, viết khi dựng máy): khởi động lại, khôi phục sao lưu, thêm ổ, cấp lại mật khẩu, khóa thiết bị mất, xử lý `NeedsFix`.
- **Cập nhật định kỳ:** vá hệ điều hành và .NET mỗi tháng; xem nhật ký truy vấn chậm và cờ bất thường mỗi tuần; diễn tập khôi phục mỗi quý.

---

## 7. Cần quyết định
| # | Việc | Vì sao phải hỏi |
|---|---|---|
| 1 | ~~Chép các đề xuất ở 2.1, 2.2, 2.7, 3.4, 3.6, 3.8, 3.14, 3.16 thành quy tắc BR~~ | **Đã duyệt 2026-12-15** → BR-199..206; biện pháp kỹ thuật ở `security.md` |
| 2 | Thư viện xử lý ảnh phía máy chủ (ImageSharp hoặc SkiaSharp) | Gói mới; ImageSharp có điều kiện giấy phép riêng |
| 3 | Tiện ích `pg_trgm` hoặc PostGIS | Thêm thành phần vào CSDL |
| 4 | Máy dự phòng và đường mạng dự phòng | Chi phí phần cứng |
| 7 | Tailscale trả phí (A) hay tự dựng Headscale trong nước (B) | Thành phần hạ tầng mới, chi phí (mục 8) |
| 5 | Người phụ trách nhận cảnh báo và trực sự cố | Tổ chức |
| 6 | Rà soát tuân thủ dữ liệu cá nhân với pháp chế | Pháp lý |

---

## 8. Truy cập qua Tailscale (quyết định 2026-12-15)

> Nơi đặt máy chủ và đường kết nối **chưa chốt** (2026-12-16). Các đoạn về Tailscale là phương án đang đề xuất, chọn cách khác thì phải sửa lại.

Thay Cloudflare Tunnel bằng **Tailscale** để dữ liệu không bị giải mã ở máy chủ nước ngoài (Luật 91/2025/QH15 Điều 20; xem mục 9).

### 8.1 Vì sao đỡ rủi ro hơn
| | Cloudflare Tunnel | Tailscale |
|---|---|---|
| Ai đọc được nội dung | Cloudflare giải mã HTTPS ở máy chủ của họ | Chỉ điện thoại và mini PC; mã hóa WireGuard đầu-cuối |
| Khi không nối thẳng được | — | Đi vòng qua máy chuyển tiếp (DERP), **vẫn mã hóa**, máy chuyển tiếp không đọc được |
| Máy chủ điều phối biết gì | Toàn bộ yêu cầu | Tên thiết bị, khóa công khai, địa chỉ mạng; **không thấy nội dung** |
| Ai vào được | Bất kỳ ai có địa chỉ trang | Chỉ thiết bị đã được duyệt vào mạng |

Còn lại: máy chủ điều phối của Tailscale (công ty Mỹ) giữ **siêu dữ liệu** thiết bị. Muốn không còn gì ở nước ngoài thì dùng phương án B dưới đây. Pháp chế vẫn cần xác nhận phương án chọn.

### 8.2 Hai phương án
| | A. Tailscale trả phí | B. Tự dựng máy điều phối (Headscale, mã nguồn mở) |
|---|---|---|
| Chi phí | Theo người dùng mỗi tháng (gói Personal miễn phí **chỉ cho mục đích phi thương mại, tối đa 6 người**, không dùng được) | Không mất phí phần mềm; cần một máy chủ ảo đặt tại Việt Nam |
| Siêu dữ liệu ở đâu | Máy chủ Tailscale ở nước ngoài | **Hoàn toàn trong nước**; tự chạy luôn máy chuyển tiếp DERP |
| Điện thoại | App Tailscale chính hãng | App Tailscale chính hãng, trỏ sang máy điều phối riêng (Android, iPhone đều hỗ trợ) |
| Công sức | Ít | Thêm một máy phải vận hành, cập nhật, sao lưu |
| Đề xuất | Chạy thử nhanh | **Chạy thật**, vì tuân thủ chắc hơn |

Đây là thành phần hạ tầng mới, cần quyết định chọn A hay B (mục 7).

### 8.3 Cách dựng
- Mini PC: cài Tailscale, gắn thẻ `tag:server`. Ứng dụng chỉ nghe `localhost:5000`. Chạy `tailscale serve --https=443 localhost:5000`. **Không bật Funnel.**
- HTTPS bắt buộc: trình duyệt chỉ cho lấy GPS và mở camera trên trang HTTPS. Dùng chứng chỉ Tailscale cấp cho tên `*.ts.net`. Phương án B: dùng tên miền nội bộ của công ty và chứng chỉ riêng.
- ACL tối thiểu:
  - `group:rep` → `tag:server:443`;
  - `group:office` → `tag:server:443`;
  - thiết bị không thấy nhau.
- Thiết bị: tên trung tính (`rep-07`, `tv-lang-son`). Khóa thiết bị hết hạn sau 180 ngày, duyệt lại. TV dùng thiết bị gắn thẻ `tag:kiosk` (BR-204).
- Ứng dụng nhận ra người dùng bằng tài khoản đăng nhập của chính nó (Identity). Header `Tailscale-User-Login` chỉ dùng thêm để giới hạn tần suất và ghi nhật ký (3.1).
- **Văn phòng đưa máy vào mạng, chuyên viên không tự làm** (BR-209): điện thoại chuyên viên là thiết bị gắn thẻ `tag:rep`, vào mạng bằng mã dùng một lần do văn phòng tạo, không cần tài khoản Tailscale cá nhân. Máy văn phòng gắn thẻ `tag:office`, TV gắn `tag:kiosk`. Cách tính phí với thiết bị gắn thẻ (phương án A) cần kiểm bảng giá trước khi mua. Hướng dẫn có ảnh trong `docs/runbook.md`.

### 8.4 Điều cần lưu ý
- Mỗi điện thoại phải cài thêm app Tailscale. Phần mềm vẫn là web, nhưng không còn "chỉ cần trình duyệt" như README ghi. Tắt VPN thì không vào được: màn hình báo "Bật Tailscale để gửi phiếu"; phiếu vẫn lưu trong máy (BR-185).
- Điện thoại đã dùng VPN khác (VPN công ty, VPN chặn quảng cáo) có thể xung đột. Cần thử trên các dòng máy chuyên viên đang dùng.
- Pin: WireGuard tiêu tốn ít, nhưng nên thử thực tế một tuần.
- Mạng di động thường không nối thẳng được (NAT nhiều lớp), nên hay đi qua DERP. Phương án A: DERP gần nhất có thể ở nước ngoài, vẫn mã hóa. Phương án B: tự chạy DERP trong nước.

---

## 9. Đối chiếu Luật Bảo vệ dữ liệu cá nhân 2025

Căn cứ: Luật 91/2025/QH15 và Nghị định 356/2025/NĐ-CP, cùng hiệu lực từ 01/01/2026. Đây là rà soát kỹ thuật, **không thay ý kiến pháp chế**.

| # | Chỗ thiếu | Điều luật | Xử lý | Trạng thái |
|---|---|---|---|---|
| 1 | Dữ liệu đi qua máy chủ nước ngoài (Cloudflare, sao lưu cloud nước ngoài) | Điều 20; phạt tới 5% doanh thu (Điều 8 khoản 4) | Đổi sang Tailscale (mục 8); sao lưu đặt tại Việt Nam | **Đã quyết 2026-12-15**; chờ chọn A/B |
| 2 | Chưa có hồ sơ đánh giá tác động, chưa có người phụ trách bảo vệ dữ liệu | Điều 21, 22, 33; doanh nghiệp nhỏ được hoãn 5 năm (Điều 38), nhưng không áp dụng khi xử lý dữ liệu nhiều người | Công ty lập hồ sơ, nộp trong 60 ngày từ ngày đầu xử lý; chỉ định người phụ trách; cập nhật khi thay đổi | Giữ như đề xuất; việc của công ty, làm **trước ngày chạy thật** |
| 3 | Chủ điểm bán chưa được thông báo, chưa đồng ý | Điều 9 (đồng ý rõ ràng, theo mục đích, kiểm chứng được; im lặng không phải là đồng ý) | BR-207: bước đồng ý khi thêm điểm; ghi chú chỉ về thói quen mua hàng; điểm cũ nhập vào phải có đồng ý ở lần ghé đầu | Giữ như đề xuất → **BR-207**; demo đã có bước này |
| 4 | Vị trí nhân viên chưa có văn bản thông báo cụ thể | Điều 31 khoản 3, Điều 25 khoản 3 | BR-208: văn bản ký khi nhận việc + màn giải thích ở lần mở app đầu; từ chối quyền vị trí vẫn dùng được, phiếu ghi "chưa có vị trí" (BR-33) | Giữ như đề xuất → **BR-208**; demo đã có màn này |
| 5 | TV hiện tên và vị trí nhân viên | Điều 25 khoản 3 | Đặt TV trong phòng; tùy chọn chỉ hiện chữ cái đầu | Vừa |
| 6 | Chưa có quy trình xem, xóa dữ liệu cho chủ điểm và nhân viên | Điều 4, 13, 14 | Quy trình tiếp nhận yêu cầu; chứng từ giữ theo luật kế toán (Điều 14 khoản 1) | Vừa |
| 7 | Nhân viên nghỉ việc | Điều 25 khoản 2 điểm c | Giữ chứng từ; xóa vị trí và ảnh không cần sau thời hạn | Vừa |
| 8 | Họ tên trong dữ liệu demo | — | Nếu là tên thật thì thay bằng tên giả trước khi chia sẻ demo | Chờ xác nhận |

Cần pháp chế kết luận:
- phương án A có còn tính là chuyển dữ liệu ra nước ngoài không;
- công ty có thuộc diện được hoãn không;
- danh mục dữ liệu nhạy cảm trong Nghị định 356 có tính vị trí không.

---

## 10. Máy chủ là máy tính cây đặt tại văn phòng

Đầu tư một máy tính cây (desktop tower) thay mini PC: nhiều khe ổ đĩa hơn, tản nhiệt tốt, dễ thay linh kiện. Đổi lại máy to hơn, tốn điện hơn.

### 10.1 Cấu hình đề xuất
| Bộ phận | Đề xuất | Lý do |
|---|---|---|
| CPU | 6–8 nhân đời mới (Core i5 / Ryzen 5) | Dư cho tới khi mở rộng gấp 10 (mục 1) |
| RAM | 32 GB, nếu bo mạch hỗ trợ thì dùng **ECC** | PostgreSQL dùng làm bộ đệm (technology-analysis 2.5); ECC tránh lỗi bit âm thầm làm hỏng dữ liệu |
| Ổ hệ thống + CSDL | **2 × SSD NVMe 1 TB, chạy gương (RAID 1)** | Hỏng một ổ vẫn chạy tiếp, thay ổ không mất dữ liệu |
| Ổ ảnh + bản sao lưu tại chỗ | **2 × HDD 4 TB, chạy gương** | Ảnh khoảng 20 GB/năm, 200 GB/năm khi mở rộng (mục 1.2) |
| Mạng | Cổng 1 Gbit, **cắm dây** vào router, IP nội bộ cố định | Không dùng Wi-Fi cho máy chủ |
| Nguồn | Bộ nguồn chất lượng có chứng nhận hiệu suất | Nguồn kém là nguyên nhân hỏng máy hay gặp nhất |
| UPS | Line-interactive 1000–1500 VA, **có cổng USB** báo tắt máy | Mất điện lâu thì máy tự tắt an toàn; có điện lại thì tự bật |
| Hệ điều hành | **Ubuntu Server 24.04 LTS** (hoặc bản LTS mới hơn tại thời điểm mua) | Miễn phí, cập nhật bảo mật dài hạn, chạy .NET 10 và PostgreSQL 16 (bản có sẵn của Ubuntu 24.04) tốt |

Phương án chắc hơn: **máy chủ dạng tháp** của hãng (có RAM ECC, cổng quản trị từ xa, bảo hành tại chỗ). Đắt hơn máy tính cây thường nhưng hợp khi công ty muốn bảo hành chính hãng.

### 10.2 Cách chia việc trong máy
```
Máy tính cây (Ubuntu Server)
├─ SSD gương:  hệ điều hành • .NET (FieldSalesDms.Web) • PostgreSQL 16 • WAL
├─ HDD gương:  uploads/ (ảnh, chữ ký) • bản sao lưu tại chỗ (basebackup + WAL)
├─ Tailscale:  tailscale serve :443 → localhost:5000   (không mở cổng trên router)
└─ Mã hóa toàn ổ LUKS, mở khóa tự động bằng chip TPM
```
- Ứng dụng và PostgreSQL chỉ nghe `localhost` (security.md).
- **Mã hóa toàn ổ phải tự mở khóa được.** Nếu không, mỗi lần mất điện và tự khởi động lại, máy sẽ đứng ở màn hình chờ nhập mật khẩu, và cả phòng dừng việc. Cách làm: gắn khóa LUKS với chip TPM của máy (`systemd-cryptenroll`). Ổ bị tháo mang đi nơi khác thì không mở được. Giữ một khóa khôi phục in giấy, cất cùng khóa khôi phục kho lưu trữ (BR-166).
- BIOS: đặt "bật lại khi có điện", tắt khởi động từ USB, đặt mật khẩu BIOS.

### 10.3 Truy cập trong văn phòng và từ xa, cùng một tên miền
- **Từ xa (chuyên viên):** qua Tailscale tới `tailscale serve`.
- **Trong văn phòng:** máy văn phòng cũng cài Tailscale (đơn giản nhất), **hoặc** đi thẳng mạng LAN với DNS nội bộ trỏ **cùng tên miền** về IP nội bộ của máy chủ, dùng cùng chứng chỉ.
- **Bắt buộc cùng một tên miền** ở cả hai đường (technology-analysis 4.3); khác tên là khác dữ liệu đăng nhập và phiếu chờ trên trình duyệt.
- Mất Internet: trong văn phòng vẫn làm việc qua LAN (mục 3.13).

### 10.4 Nếu tự dựng Headscale (phương án B, mục 8)
Máy điều phối phải **nhận được kết nối từ Internet**. Đặt nó trên chính máy tính cây thì phải mở cổng trên router, trái với nguyên tắc không mở cổng. Đề xuất: thuê **một máy chủ ảo nhỏ đặt tại Việt Nam** chỉ chạy Headscale và máy chuyển tiếp DERP. Máy tính cây vẫn đóng kín. Máy ảo đó không chứa dữ liệu nghiệp vụ, chỉ chứa danh sách thiết bị.

### 10.5 Sao lưu với máy tính cây
| Bản | Ở đâu | Tần suất | Ghi chú |
|---|---|---|---|
| 1 | HDD gương trong máy | Liên tục (WAL) + hằng tuần (basebackup) | Khôi phục nhanh khi lỗi phần mềm, xóa nhầm |
| 2 | Ổ cứng rời USB, **2 ổ thay phiên**, mã hóa | Hằng ngày; mỗi tuần mang một ổ về chỗ khác | Chống mã độc tống tiền: ổ không cắm thường trực |
| 3 | Nơi lưu đặt tại Việt Nam, mã hóa trước khi gửi | Hằng đêm | Chống cháy, mất trộm cả văn phòng |

RAID **không phải sao lưu**: xóa nhầm hay mã độc thì cả hai ổ gương cùng hỏng.

### 10.6 Máy dự phòng
- Giữ một máy cũ (mini PC hoặc máy văn phòng cũ) đã cài sẵn Ubuntu, .NET, PostgreSQL. Máy tính cây hỏng hẳn thì khôi phục bản sao lưu lên máy này, đưa vào Tailscale với **cùng tên**. Mục tiêu dưới 4 giờ (mục 4.2).
- Diễn tập mỗi quý: khôi phục lên máy dự phòng, mở thử, ghi lại thời gian.

### 10.7 Đặt máy và theo dõi
- Để trong tủ hoặc phòng có khóa, thoáng khí, tránh bụi và nắng. Không đặt dưới gầm bàn người ngồi.
- Theo dõi: nhiệt độ, tình trạng ổ (`smartctl`), trạng thái RAID (`mdadm` gửi email khi một ổ hỏng), dung lượng, UPS. Gộp vào `/health` và email mỗi sáng (mục 4.3).
- Vá hệ điều hành hằng tháng vào ngày nghỉ. Khởi động lại có kế hoạch, báo trước cho chuyên viên (phiếu vẫn lưu trong máy).

### 10.8 Chi phí ước tính (giá lẻ tháng 11–12/2026)
Giá tham khảo từ các trang bán lẻ và trang hãng; chênh lệch giữa các nơi bán có thể 20–40%. **Giá RAM và SSD đang cao bất thường** (thiếu chip nhớ toàn cầu, dự báo giảm từ 2028), nên khởi đầu với 16 GB RAM, nâng lên sau. Cần lấy báo giá có VAT trước khi trình duyệt.

**Đầu tư một lần**
| Hạng mục | Gói tiết kiệm | Gói chuẩn |
|---|---|---|
| CPU + bo mạch chủ | Ryzen 5 7600 + A620M: ≈ 8,1 tr | Core i5-14400 + B760: ≈ 10–10,5 tr |
| RAM | 16 GB DDR5: ≈ 5–6 tr | 32 GB DDR5: ≈ 10–12 tr |
| Ổ SSD gương | 2 × NVMe 512 GB: ≈ 4–5 tr (đủ cho CSDL hơn 10 năm) | 2 × NVMe 1 TB: ≈ 7–8 tr |
| Ổ HDD gương | 2 × 4 TB loại cho NAS: ≈ 6–8 tr | như bên trái |
| Nguồn, vỏ nhiều khe ổ, tản nhiệt, cáp | ≈ 3–3,5 tr | ≈ 3,5–4 tr |
| UPS 1500 VA line-interactive, có cổng USB | ≈ 2,7–3 tr | ≈ 3–4 tr |
| 2 ổ cứng rời thay phiên (sao lưu) | ≈ 4–5 tr | ≈ 4–5 tr |
| **Cộng** | **≈ 33–40 triệu** | **≈ 44–52 triệu** |

Thêm nếu chọn:
- máy dự phòng: tận dụng máy cũ thì 0 đồng; mua mini PC mới khoảng 8–12 triệu;
- máy chủ tháp của hãng (RAM ECC, bảo hành tại chỗ) thay máy tự ráp: cần báo giá, thường cao hơn gói chuẩn rõ rệt.

**Chi phí hằng tháng**
| Hạng mục | Ước tính |
|---|---|
| Điện cho máy chủ (khoảng 60–80 W liên tục, ≈ 50 kWh) | ≈ 150–200 nghìn |
| Nơi lưu bản sao lưu tại Việt Nam (100–200 GB) | ≈ 100–300 nghìn |
| Mạng Tailscale, phương án A (Standard 8 USD/người/tháng) | **Từ ≈ 0,5 triệu tới ≈ 8 triệu**, xem dưới |
| Mạng Tailscale, phương án B: máy chủ ảo nhỏ tại Việt Nam chạy Headscale | ≈ 100–250 nghìn |
| Tên miền, chứng chỉ | Dùng tên miền công ty sẵn có; chứng chỉ Let's Encrypt miễn phí |
| Phần mềm (.NET, PostgreSQL, Ubuntu, các thư viện) | 0 đồng, đều miễn phí |

Phương án A có hai khả năng:
- **Tính phí theo người** nếu mỗi chuyên viên là một người dùng Tailscale: 38 người × 8 USD ≈ 304 USD, khoảng **8 triệu/tháng**, gần 100 triệu/năm;
- **Gần như miễn phí theo người** nếu điện thoại vào mạng dưới dạng thiết bị gắn thẻ (BR-209): mỗi gói có sẵn 50 thiết bị gắn thẻ, chỉ tính phí 1–2 người quản trị, khoảng **0,5 triệu/tháng**. Cần hỏi Tailscale xem cách dùng này có đúng điều khoản không trước khi mua.

Phương án B rẻ nhất về lâu dài và giữ mọi thứ trong nước (mục 9), đổi lại tốn công vận hành thêm một máy.

**Chưa tính:** công viết phần mềm, công cài đặt, buổi bàn giao, đào tạo, và điện thoại của chuyên viên (dùng máy sẵn có).

