# Cấu trúc menu & luồng làm việc

Mục tiêu: **người mới dùng được trong 1 buổi**. Mỗi vai trò ≤ 6 mục menu, mỗi mục là **một việc thật**, không chia theo bảng dữ liệu. Ai cũng đi theo cùng một hướng: **từ tổng quan ngoài cùng → bấm vào để đi sâu dần**.

**Tham khảo thị trường:**
- **DMS Việt Nam** (MobiWork…): giám sát chuyên viên trên bản đồ số, viếng thăm có check-in, lịch sử mua của điểm bán, gợi ý đơn hàng, báo cáo độ phủ.
- **Salesforce Consumer Goods Cloud:** bản đồ theo địa bàn, gợi ý điểm cần ghé, bảng chỉ số theo đội và theo cửa hàng.

Phần mềm này giữ những gì cốt lõi đó, bỏ những gì không dùng tới: đơn hàng qua duyệt, công nợ, chấm công wifi, theo dõi GPS liên tục.

## 1. Nguyên tắc tổ chức
1. **Một trang = một việc.** Tiêu đề là **cụm danh từ ngắn** ("Phiên tháng 12/2026", "Hồ sơ thiếu chứng từ"), kèm nhãn trạng thái nếu có. Không dùng câu hỏi; dòng phụ dưới tiêu đề ≤ 1 dòng, chỉ ghi thông tin mới (kỳ, người mở, giờ cập nhật) — không lặp lại tên tab hay đường dẫn.
2. **Đi từ ngoài vào trong (drill-down).** Cấp hiện tại luôn hiện trên **thanh đường dẫn** (breadcrumb). Bấm cấp nào trên thanh là quay về cấp đó. Nút "Quay lại" của trình duyệt cũng chạy đúng, vì mỗi cấp có địa chỉ URL riêng.
3. **Bố cục chuẩn mọi trang** (học một lần, dùng mọi nơi):
   ```
   ┌ Thanh đường dẫn  ·  Tiêu đề (cụm danh từ)  ·  Chọn kỳ (Hôm nay/Tuần/Tháng/Quý/Năm)  ·  Hành động chính ┐
   │ Dải 3–5 ô số (bấm vào ô = lọc danh sách bên dưới)                                                │
   │ Vùng chính: bản đồ HOẶC bảng                │ Bảng chi tiết bên phải (mở khi chọn 1 dòng/1 chấm) │
   └──────────────────────────────────────────────────────────────────────────────────────────────┘
   ```
4. **Chọn để xem, không chuyển trang.** Bấm một dòng hay một chấm → mở **bảng chi tiết bên phải**, danh sách vẫn giữ nguyên. Nút "Mở đầy đủ" mới sang trang riêng.
5. **Việc cần làm lên đầu.** Mỗi vai trò có một trang chủ trả lời "hôm nay tôi phải làm gì". Số đỏ trên menu = số việc đang chờ mình.
6. **Không thuật ngữ lạ.** Chỉ dùng chữ trong [glossary.md](glossary.md).
7. **Trạng thái rỗng có hướng dẫn.** Danh sách trống thì ghi lý do và nút làm bước tiếp theo, ví dụ "Chưa có điểm bán — Nhập từ Excel".
8. **Lần đăng nhập đầu: hướng dẫn 4 bước** chỉ vào từng vùng của bố cục chuẩn. Bỏ qua được, xem lại ở menu "?".

## 2. Menu từng vai trò
### Trưởng phòng — "Thị trường đang ra sao, ai làm tốt, cần quyết gì?"
| Mục menu | Gộp từ (mã cũ) | Nội dung |
|---|---|---|
| **Điều hành** (trang chủ) | A1 + A26 + A2 | Bản đồ địa lý thật, đi sâu 5 cấp (mục 3); bấm một đường lên xuống thì mở Diễn biến tuần (menu Thị trường); dòng sự kiện trực tiếp; nút chế độ TV |
| **Số liệu ngày** | A38 + A43 | Tab: **Trong ngày** (chọn một ngày, cả phòng hoặc từng tỉnh) · **Báo cáo theo ngày** (nhiều ngày cạnh nhau) |
| **Thị trường** | A30 + A18 + A42 | Tab: **Theo thời gian và khu vực** · **Sản phẩm** · **Diễn biến tuần** · **Nhóm điểm bán** ([market-intelligence.md](market-intelligence.md) mục 4) |
| **Đội ngũ** | A41 + A23 + A24 | Tab: **Danh sách** (mở đầu, lọc theo tỉnh và tình trạng) · Hồ sơ, từng ngày · Xếp loại & KPI |
| **Hàng hóa** | A36 + A40 + A8 + A5 | Tab: **Chuỗi hàng** (mở đầu) · Truy xuất hàng · Hàng trên tay · Luồng hàng |
| **Báo cáo** | A39 + A9 + A37 + A28 + A3 + A14 | **Phân tích & dẫn chứng** (mở đầu); Báo cáo tổng hợp; **Báo cáo tùy chọn** (từ ngày – đến ngày); mẫu giấy; tab Tra cứu phiếu & nhật ký (tìm nhanh mọi thứ bằng ô tìm kiếm Ctrl K ở thanh trên) |
| *Thiết lập* (cuối menu) | A13 | Cấu hình, trọng số KPI |

### Giám sát — "Điểm bán ở phân hiệu tôi thế nào, chuyên viên đi đúng không?"

Giám sát xem cả phòng; mọi màn có bộ lọc phân hiệu mở sẵn phân hiệu được giao, chọn "Tất cả phân hiệu" để xem cả phòng (BR-51).
| Mục menu | Gộp từ | Nội dung |
|---|---|---|
| **Việc cần làm** (trang chủ) | mới | Điểm chờ xác minh, đề xuất sửa, điểm có nguy cơ, kế hoạch chưa trình |
| **Điểm bán** | A2 + A27 + A19 | Tab Bản đồ · Danh sách · Chờ xác minh · Đề xuất sửa · Báo đóng cửa. Danh sách có công tắc **Theo dõi** (giai đoạn, độ ổn định) · **Thông tin** (điện thoại, xã, nhập xuất Excel); bấm điểm → hồ sơ đầy đủ |
| **Số liệu ngày** | A38 + A43 | Tab: Trong ngày · Báo cáo theo ngày, chỉ tỉnh được giao |
| **Chuyên viên & kế hoạch** | A4 | Lịch tuần từng chuyên viên, đi đúng kế hoạch chưa; xuất Excel kế hoạch tuần |
| **Nhà phân phối** | A34 + A35 + A40 | Danh sách và đăng ký mới; ghi công ty xuất và nhà phân phối bán ra; truy xuất hàng |
| **Sản phẩm & thông báo** | A18 + A17 | Sức bán, độ phủ từng mặt hàng; gửi thông báo |
| **Báo cáo** | A9 + A42 + A37 (cả phòng, mở sẵn phân hiệu được giao) | Báo cáo phân hiệu, Diễn biến, Báo cáo tùy chọn |
| *Thiết lập* | A11 + A12 + A13 + A33 | Danh mục (phân hiệu, khu vực, sản phẩm, lý do, ghi chú, địa bàn), người dùng, thông tin thêm, nạp dữ liệu, cấu hình |

### Tổng hợp — "Chứng từ đủ chưa, tháng chốt được chưa, lưu lại gì?"
| Mục menu | Gộp từ | Nội dung |
|---|---|---|
| **Hồ sơ cần xử lý** (trang chủ) | A20 + A21 + A15 | `/admin/ho-so` (`/admin` chuyển hướng tới đây). Tab: Còn thiếu · Đã yêu cầu · Quá hạn · Theo phân hiệu. Chọn nhiều dòng → gửi yêu cầu bổ sung |
| **Số liệu ngày** | A38 + A43 | Tab: Trong ngày · Báo cáo theo ngày, cả phòng; không có vị trí (BR-126) |
| **Thị trường** | A30 | Như Trưởng phòng, xem cả phòng (BR-221, quyền xem thị trường mặc định của Tổng hợp). Thêm 2026-12-17 ở M7b |
| **Duyệt phiếu nhận** | A6 | Ảnh chứng từ cạnh số liệu → Đạt / Cần bổ sung |
| **Cuối tháng** | A22 + A7 + A28 + A16 | Thanh 4 bước: **Kiểm kê → Đối chiếu tháng → Báo cáo mẫu giấy → Chốt sổ**; mỗi chuyên viên một dòng tiến độ |
| **Truy xuất hàng** | A40 | Bao bán ra từ lần nhập nào, đi tới đâu (BR-215) |
| **Lưu trữ** | mới (A29) | Năm → Quý → Tháng → Tuần → Ngày; đóng góp, công việc, chứng từ của từng chuyên viên (mục 4) |
| **Tra cứu chứng từ** | A3 + A3e | Tìm và sửa phiếu (bắt buộc lý do) |
| **Báo cáo tùy chọn** | A37 | Từ ngày – đến ngày, nhóm theo, cột; xuất Excel; lưu mẫu (BR-192). Làm ở M5 |

Đến hết M6: **Diễn biến** (A42) là tab của Điều hành (Trưởng phòng, cạnh bản đồ) và của Báo cáo (Giám sát) cho tới khi mục Thị trường có thật ở M7b. Từ M7b, Trưởng phòng mở Diễn biến ở tab **Diễn biến tuần** của Thị trường; Giám sát vẫn mở ở Báo cáo; mục **Số liệu ngày** có đủ hai tab Trong ngày (A38) và Báo cáo theo ngày (A43) từ 2026-12-18. Người được cấp riêng quyền xem hành trình có thêm mục "Hành trình chuyên viên", mở Kế hoạch tuần để chọn người rồi vào hồ sơ đúng ngày.

Từ 2026-12-18: mục **Báo cáo** của Trưởng phòng mở **Phân tích & dẫn chứng** (A39, `/admin/bao-cao/phan-tich`, cần quyền xem thị trường); Giám sát mở Báo cáo tổng hợp (`/admin/bao-cao`); **Hàng hóa** của Trưởng phòng mở Chuỗi hàng; trang Nhà phân phối có nút sang Truy xuất hàng cho người có quyền.

Trang con không có mục riêng vẫn làm sáng mục chứa nó, ví dụ với Trưởng phòng: Bản đồ điểm bán thuộc Điều hành, Kế hoạch tuần thuộc Đội ngũ, Nhà phân phối thuộc Hàng hóa, Tra cứu, Cuối tháng và Lưu trữ thuộc Báo cáo (`NavMenu.Item.Also`).

Vai trò chỉ là khung menu: mục thiếu quyền thì ẩn; việc được cấp riêng ngoài bộ mặc định thì hiện thêm một mục ở cuối (BR-213), ví dụ "Chờ xác minh", "Xếp loại & KPI".

### Chuyên viên (điện thoại) — thanh dưới 4 mục + nút chính
| Mục | Gộp từ | Nội dung |
|---|---|---|
| **Hôm nay** | F2 + F13 + F10 | Điểm nên ghé (theo "việc nên làm tiếp"), việc cần bổ sung, thông báo |
| **Điểm bán** | F8 + F9 | Danh sách/bản đồ điểm của tôi, thêm điểm, lịch sử từng điểm |
| **(+) Phiếu đơn** | F3 + F3c | Nút tròn giữa thanh, luôn bấm được |
| **Hàng** | F6 + F12 + F14 | Hàng trên tay, nhận hàng, kiểm kê cuối tháng |
| **Tôi** | F7 + F15 + F16 + F5 + F11 | Kế hoạch tuần, kết quả, số liệu theo ngày, chốt ngày, sản phẩm |

## 3. Bản đồ điều hành (Trưởng phòng) — đi từ ngoài vào trong
| Cấp | Bản đồ hiện | Dải số | Bảng bên phải khi bấm |
|---|---|---|---|
| **1. Toàn phòng** | Vùng tô màu theo % so cùng kỳ từng phân hiệu; chấm chuyên viên đang hoạt động | Doanh thu, sản lượng, % so cùng kỳ, chuyên viên đang ngoài thị trường | Xếp hạng phân hiệu |
| **2. Phân hiệu** | Ranh giới khu vực bán hàng, tô màu theo sản lượng; chuyên viên | Như trên, của phân hiệu | Danh sách khu vực + chuyên viên phụ trách |
| **3. Khu vực** | Từng điểm bán (màu = sức khỏe, cỡ = hạng); đường đi hôm nay của chuyên viên | Điểm rải, lượt ghé, điểm có nguy cơ | Danh sách điểm bán xếp theo sức khỏe |
| **4. Chuyên viên** | Hành trình trong ngày/kỳ, các điểm đã ghé, đánh số thứ tự | Lượt ghé, điểm rải, sản lượng, đúng kế hoạch % | Dòng thời gian phiếu đơn |
| **5. Điểm bán** | Phóng tới điểm | Chu kỳ mua, hẹn mua, sức khỏe | Hồ sơ điểm bán: liên hệ, thói quen, tín hiệu, lịch sử |

- Bấm vùng/chấm để đi xuống; thanh đường dẫn "Toàn phòng › Ninh Bình › Yên Khánh – Kim Hải › Bùi Quang Huy" để đi lên.
- **Bộ chọn kỳ** giữ nguyên khi đi sâu.
- Lớp bật/tắt: Chuyên viên · Điểm bán · Nhà phân phối · Vùng nhiệt sản lượng.
- **Dòng sự kiện trực tiếp** (htmx 15 giây) lọc theo cấp đang xem.
- **Bản đồ địa lý thật:** Leaflet, nền **OpenStreetMap** (đường phố) và **ảnh vệ tinh** bật/tắt; ranh giới tỉnh/xã theo địa giới **sau sáp nhập 7/2025** (GeoJSON trong `data/geo/`, đơn giản hóa để file nhẹ — cần tìm nguồn dữ liệu ranh giới mới).
- Mỗi cấp **bay (flyTo) tới khung vừa** các đối tượng con; vị trí phân hiệu/khu vực = trọng tâm các điểm bán thật.
- Điểm bán nhiều thì **gom cụm** theo lưới bằng code tự viết, không thêm thư viện.
- Nền bản đồ: OSM giới hạn lượt dùng cho tile server công cộng — 30 người dùng nội bộ là chấp nhận được, kèm ghi công OSM; nếu tải nặng thì tự host tile hoặc dùng gói miễn phí của nhà cung cấp tile. Ảnh vệ tinh: kiểm tra điều khoản trước khi dùng (BR-100). Ảnh nền phải gửi Referer, nếu không OSM trả ô "403 Access blocked": mọi `L.tileLayer` đặt `referrerPolicy: 'strict-origin-when-cross-origin'` (chỉ gửi tên miền gốc), header trang vẫn giữ `Referrer-Policy: same-origin` (security.md).

## 4. Lưu trữ (Tổng hợp) — Năm → Quý → Tháng → Tuần → Ngày
- **Cột trái:** cây thời gian `2026 › Quý 4 › Tháng 11 › Tuần 47 › 18/11`. Mỗi nút ghi số chuyên viên, sản lượng, và trạng thái "đã chốt sổ" (khóa).
- **Vùng chính** của cấp đang chọn:
  - dải số của kỳ;
  - bảng chuyên viên với các cột: lượt ghé, điểm rải, sản lượng, điểm mới, điểm quay lại, hồ sơ thiếu, xếp loại.
- **Bấm một chuyên viên → hồ sơ đóng góp trong kỳ:**
  - kết quả;
  - việc đã làm: số ngày làm, khu vực đã đi, điểm mới mở;
  - **chứng từ của kỳ**: báo cáo mẫu giấy có dấu, đối chiếu tháng, ảnh kiểm kê.
- **Kho có khóa** (BR-164..167): mỗi kỳ đã chốt được niêm phong thành gói mã hóa AES-256, mật khẩu do Tổng hợp đặt; mở phải nhập mật khẩu; có mã kiểm chống sửa, nhật ký truy cập, khóa khôi phục do Trưởng phòng giữ. Trang riêng `/admin/luu-tru/kho` (Trưởng phòng tạo kho, Tổng hợp niêm phong / đổi mật khẩu, cả hai mở bằng mật khẩu); cuối A29 có vùng tóm tắt gói của kỳ đang xem. Gói đang mở tải ra được dạng ZIP mã hóa AES-256 `LuuTru_{kỳ}_{phân hiệu}.zip` với mật khẩu riêng của tệp (BR-167); kỳ đã niêm phong không còn nút tải zip thường.
- **Gọn khi nhiều dữ liệu:** cây chỉ mở năm/quý hiện tại; bảng chuyên viên phân trang 10 dòng, có tìm nhanh và nhóm theo phân hiệu.
- **Dữ liệu lấy từ ảnh chụp số liệu khi chốt sổ** (BR-75), nên số liệu tháng đã chốt **không đổi** khi dữ liệu gốc thay đổi về sau. Tuần, quý, năm cộng từ các tháng; tuần đang dở thì tính trực tiếp.
- **Quyền:** Tổng hợp và Trưởng phòng xem tất cả; Giám sát xem cả phòng, mở sẵn phân hiệu được giao (BR-51); chuyên viên xem của chính mình ở mục "Tôi".

## 5. Đối chiếu mã màn hình cũ
`screens.md` vẫn giữ mã F*/A* để đối chiếu với tài liệu. Menu thì theo bảng ở mục 2. Màn A12 (Trường tùy biến) không còn là mục menu riêng mà thành tab "Thông tin thêm" trong Thiết lập › Danh mục.
