# Lộ trình xây dựng

**Cách dùng:**
- Làm **lần lượt từng milestone**; mỗi milestone là một nhánh git.
- Xong một milestone: tất cả mục `[ ]` được tick, `dotnet build` và `dotnet test` xanh, chạy thử bằng tay đúng phần **Nghiệm thu**.

---

## M0 — Khởi tạo nền tảng
- [x] Solution `FieldSalesDms.sln`: `src/FieldSalesDms.Web` (Razor Pages, .NET 10), `tests/FieldSalesDms.Tests` (xUnit)
- [x] `docker-compose.dev.yml` với PostgreSQL 16; chuỗi kết nối để trong user-secrets
- [x] EF Core + Npgsql, `AppDbContext`, migration đầu tiên
- [x] Identity với `AppUser`; 4 vai trò (`Admin`, `Supervisor`, `Analyst`, `Rep`); seed tài khoản Admin (lấy từ cấu hình, không hard-code)
- [x] Đăng nhập bằng số điện thoại; bắt đổi mật khẩu ở lần đầu
- [x] `_FieldLayout` (mobile, thanh điều hướng dưới) và `_AdminLayout` (sidebar, menu theo vai trò như `screens.md` mục C); Rep vào `/field`, các vai trò khác vào `/admin`
- [x] LibMan: bootstrap, htmx; Serilog ghi ra file
- [x] `AuditInterceptor` + `AuditLog` (có cột `Reason`)
- [x] Bảng `Setting` + seed giá trị mặc định
- [x] Testcontainers PostgreSQL, một test mẫu chạy được

**Đã xong 2026-12-15.** 29 test xanh (Testcontainers PostgreSQL 16); thử bằng trình duyệt ở 360 px và 1366 px: mỗi vai trò vào đúng khu, đúng menu, tài khoản mới bị bắt đổi mật khẩu, sửa cấu hình có nhật ký.

**Nghiệm thu:** đăng nhập bằng mỗi vai trò thấy đúng layout và đúng menu; Rep trên khung 360 px thấy layout mobile.

## M1 — Danh mục (Supervisor)
- [x] Import địa bàn hành chính (tỉnh, xã/phường) từ CSV trong `data/seed/`
- [x] CRUD: Branch, **Distributor**, Product (bảng giá, ngày ra mắt, ảnh, điểm nổi bật), NoSaleReason, QuickNote
- [x] Người dùng (A11): Supervisor không tạo hay sửa được Admin (BR-58)
- [x] Outlet (A10): CRUD, lọc, chọn tọa độ trên Leaflet, `SearchText` + tìm không dấu (BR-92), import/export Excel
- [x] Khu vực bán hàng `SalesArea` (BR-153)
- [x] Import điểm bán từ danh sách khách hàng cũ: chuẩn hóa SĐT, báo lỗi từng dòng (BR-152) + test đổi đầu số
- [x] Màn **Nạp dữ liệu** (A33): 6 bước, xem trước, sửa, nhập (BR-184); lệnh nạp dữ liệu demo bị chặn ở bản vận hành (BR-182) + test
- [x] Trường tùy biến (A12)
- [x] `ScopeService` + test phân quyền (BR-50..54)
- [x] Đội ngũ (A41) phần đầu: ô tỉnh, tìm không dấu, người cần để ý (BR-217). Số bán 7 ngày gần nhất và xếp loại nối ở M4, M6

**Đã xong 2026-12-16.** 227 test xanh (Testcontainers PostgreSQL 16); xem bằng trình duyệt ở 1366 px. Còn thiếu **dữ liệu thật**: `data/seed/communes.csv` và `commune_aliases.csv` mới có dòng tiêu đề, cần danh sách xã, phường sau sáp nhập 7/2025. **Chốt 2026-12-17:** phòng lấy danh mục hành chính chính thức của các tỉnh mình phụ trách và nạp bằng CSV (mẫu ở `data/seed/README.md`, các bước ở `runbook.md` mục 17); không tự bịa dữ liệu.

**Nghiệm thu:** Supervisor phân hiệu A không thấy điểm bán của phân hiệu B; thêm trường tùy biến thì form hiện ô mới; Supervisor không mở được trang sửa tài khoản Admin.

## M2 — Nhận hàng & tồn kho
- [x] F12 **Phiếu nhận hàng** trên mobile:
  - chọn nhà phân phối (nhớ lần trước);
  - chip số lượng;
  - ảnh chứng từ bắt buộc (BR-22)
- [x] `StockService.GetOnHand(repId, atTime?)` (BR-21) + test
- [x] F6 Tồn trên tay; A8 Tồn kho
- [x] A6 Kiểm tra phiếu nhận (Analyst): Đạt / Cần bổ sung (BR-24)
- [x] A7 Điều chỉnh tồn (Analyst, BR-26)
- [x] A5 **Luồng hàng: Nhận – Bán – Tồn** (bảng tin phiếu nhận + bảng chuyên viên × sản phẩm). Cột "Bán" tạm bằng 0 cho đến M4
- [x] Cảnh báo tồn thấp/cao (BR-27) + test

**Đã xong 2026-12-16.** 301 test xanh (Testcontainers PostgreSQL 16), có test nghiệm thu chạy qua HTTP: nhận 100 bao trên điện thoại → hiện trên bảng tin Luồng hàng → Tổng hợp điều chỉnh −5 → 95 ở Luồng hàng, Hàng trên tay văn phòng và F6. Xem bằng trình duyệt ở 360 px (F6) và 1366 px (A5–A8). Chưa thử điện thoại thật qua HTTPS. Cột Bán và cảnh báo tồn có số khi có phiếu đơn (M4); Chuỗi hàng làm ở M5.

**Nghiệm thu:**
- Rep nhận 100 bao trên điện thoại, chụp ảnh chứng từ → Trưởng phòng thấy ngay trên A5;
- Analyst điều chỉnh −5 → tồn còn 95 ở cả A5 lẫn F6.

## M3 — Kế hoạch tuần
- [x] F7:
  - chọn xã/phường từng ngày, đánh dấu Nhận hàng / Nghỉ;
  - gợi ý điểm bán lâu chưa ghé;
  - "Chép tuần trước";
  - Trình (BR-10..13)
- [x] Sửa các ngày chưa tới sau khi trình; lưu `SubmittedSnapshot` (BR-14) + test
- [x] A4: lưới chuyên viên × ngày, so bản trình với bản hiện tại, xuất Excel cả lưới hoặc một người (BR-15)
- [x] Nơi quen: thẻ "Bạn đang ở gần …" ở màn Hôm nay (BR-191, mục "Bổ sung 2026-12-15")

**Đã xong 2026-12-16.** 355 test xanh, 1 test để dành cho M4 (Testcontainers PostgreSQL 16), có test nghiệm thu chạy qua HTTP: chép tuần trước rồi trình trên điện thoại → Thứ Ba sửa Thứ Tư sang xã khác → Giám sát thấy "đã đổi" trên lưới và cả xã cũ lẫn xã mới ở bảng chi tiết. Xem bằng trình duyệt ở 360 px (Hôm nay, Tôi, F7 tuần và ngày: không tràn ngang, nút ≥ 48 px) và 1366 px (A4). Chưa thử thẻ nơi quen trên điện thoại thật qua HTTPS. Không có nhận xét kế hoạch (BR-220), không có bước duyệt (BR-13). "Nên nhập thêm" (F6) đã lấy ngày Nhận hàng từ kế hoạch tuần.

**Nghiệm thu:** Rep lập kế hoạch bằng "Chép tuần trước" rồi trình; sửa thứ 4 sau khi trình → Supervisor thấy cả bản cũ lẫn bản mới.

## M4 — Phiếu đơn & chốt ngày (lõi)
- [x] F2 Hôm nay: nút + Phiếu đơn / + Nhận hàng; danh sách điểm bán theo kế hoạch và xã (BR-91)
- [x] F3 **Phiếu đơn**:
  - GPS (`geo.js`);
  - thông tin điểm bán điền sẵn, đề xuất sửa (BR-57);
  - ảnh xác nhận (`photo.js`);
  - lưu nháp (`draft.js`)
- [x] **Nhập liệu thông minh** (BR-90..99)
- [x] `VisitService`:
  - khoảng cách và các cờ (BR-32, 33, 16);
  - chặn bán vượt tồn (BR-25);
  - chụp lại giá (BR-35);
  - đề xuất tọa độ (BR-38);
  - kèm test
- [x] F4 Nhập bù (BR-34); F8 Thêm điểm bán (BR-96); F9 Lịch sử
- [x] Sửa/hủy trước khi chốt (BR-56); Rep không vào được `/admin` (BR-55)
- [x] F5 Chốt ngày + ký (BR-40); khóa sau chốt; Analyst sửa có lý do (BR-41) + test
- [x] A3 danh sách phiếu đơn
- [x] Lập phiếu khi mất mạng: `outbox.js` (IndexedDB), mã phiếu sinh từ máy, gửi lại không trùng (BR-185) + test
- [x] Ghi `LocationPing` (BR-120): khi lưu phiếu đơn, phiếu nhận, chốt ngày, mở màn hình Hôm nay; chỉ trong giờ làm việc; `Visit.StartedAt` (BR-122)
- [x] Nối từ M3: cờ `OffPlan` dùng `PlanService.PlannedCommuneIdsAsync` (BR-16); F2 dùng `PlannedOutletIdsAsync`; `VisitService` cập nhật `Outlet.LastVisitAt` khi lưu phiếu để gợi ý "lâu chưa ghé" không trễ một ngày; sửa `FieldLinks` (Lập phiếu, Lưu chỗ này thành điểm bán mới) trỏ vào F3, F8 thật; bỏ `Skip` ở test `BR211_F6_explains_restock_date_from_plan` (test đã chạy thật, không còn `Skip`)

**Nghiệm thu:** trên điện thoại thật qua HTTPS, cả ngày dùng được không cần sổ:
- nhận hàng, ghé 3 điểm (1 bán, 1 không bán, 1 ngoài kế hoạch), nhập bù 1 lượt;
- bán vượt tồn bị chặn;
- phiếu đơn lặp lại ≤ 10 lần chạm, ≤ 60 giây;
- chốt ngày xong không sửa được;
- A5 cập nhật đúng số bán và tồn.

**Đã xong 2026-12-16.** 500 test xanh (Testcontainers PostgreSQL 16), có test chạy qua HTTP: phiếu đơn bán 15 bao → Luồng hàng A5 hiện 15 ở cột Bán và tồn 85; gửi lại cùng mã phiếu không thành phiếu thứ hai; chốt ngày có chữ ký rồi chuyên viên không sửa, hủy được, Tổng hợp sửa có lý do. Xem bằng trình duyệt ở 360 px mọi trang `/field` mới (không tràn ngang, nút ≥ 48 px, chữ ô nhập ≥ 16 px; lập phiếu, chốt ngày có ký chạy thật) và 1366 px (A3); trang thử `outbox.test.html` 9/9, `visit-form.test.html` 10/10. **Chưa thử điện thoại thật qua HTTPS**, chưa đo ≤ 10 chạm / ≤ 60 giây trên máy thật. FIFO theo lô (BR-215) thuộc M5.

## M5 — Giám sát: thông báo, sản phẩm mới, bản đồ điểm bán
- [x] A17 Thông báo + F10 + màn hình chặn "Đã hiểu" (BR-80..82); bản nháp tự sinh (BR-83, 84)
- [x] F11 Sản phẩm; nhãn MỚI; chip phản hồi (BR-84, 86)
- [x] A18 Sản phẩm: độ phủ theo khu vực (BR-85, chỉ hiện số, không đặt mức phủ) + test; phần sức bán theo thời gian nối vào ở M7b
- [x] A19 Xác minh điểm bán, gộp trùng, duyệt đề xuất sửa (BR-57)
- [x] Vòng đời điểm bán: `OutletLifecycleService`, `OutletHabit`, `OutletStageHistory` + **test từng chuyển giai đoạn** (BR-130..139); gợi ý ghé F2/F7 (BR-134)
- [x] A27 Hồ sơ điểm bán 360° (BR-140, 141); đóng cửa / lưu trữ (BR-137, 138)
- [x] `OutletStatsJob` (BR-103) + test xếp hạng, nhãn (BR-101, 102)
- [x] A2 **Bản đồ điểm bán kiểu quản lý game**:
  - nền đường phố và vệ tinh;
  - biểu tượng theo loại và hạng, gom cụm ở máy chủ;
  - thẻ điểm bán;
  - bảng tin "Điểm mới" tự làm mới 60 giây (htmx);
  - bộ lọc;
  - các lớp phủ (BR-100..107)

**Nghiệm thu:**
- thông báo bắt buộc gửi phân hiệu A chặn đúng chuyên viên phân hiệu A;
- bán sản phẩm mới ở 2/10 điểm → độ phủ 20%;
- Rep tạo điểm bán mới → trong 60 giây hiện trên bảng tin "Điểm mới" của A2 với nhãn 🆕 ❓;
- bấm vào điểm bán thì mở đúng thẻ thông tin.

**Đã xong 2026-12-16.** 762 test xanh (Testcontainers PostgreSQL 16), có 4 test nghiệm thu chạy qua HTTP (`M5AcceptanceTests`): thông báo bắt buộc gửi phân hiệu A chặn đúng chuyên viên phân hiệu A; bán sản phẩm mới ở 2/10 điểm hiện độ phủ 20%; điểm chuyên viên vừa thêm hiện trên bảng tin "Điểm mới" với nhãn Mới, Chưa xác minh (trang bản đồ tự hỏi mỗi 60 giây); bấm điểm bán mở đúng thẻ. Làm thêm từ phần bổ sung 2026-12-15: Chuỗi hàng (A36), Báo cáo tùy chọn (A37, BR-192), Truy xuất hàng (A40, BR-215, tính lại khi mở, không lưu bảng) và một nguồn số cho mọi màn chuỗi (BR-222). Xem bằng trình duyệt ở 1366 px Chuỗi hàng, Truy xuất hàng, Báo cáo tùy chọn, Nhà phân phối với dữ liệu demo (không lỗi JS, không tràn ngang). Gom cụm bản đồ và lớp nhiệt tự viết, không dùng Leaflet.markercluster / Leaflet.heat; biểu đồ vẽ SVG phía máy chủ, chưa dùng Chart.js. **Chưa thử điện thoại thật qua HTTPS** cho F10, F11, Báo đóng cửa.

## M6 — Trưởng phòng: dashboard, KPI, hồ sơ chuyên viên
- [x] **Điều hành** (trang chủ Trưởng phòng): bản đồ đi sâu 5 cấp Toàn phòng → Phân hiệu → Khu vực → Chuyên viên → Điểm bán, đường dẫn + URL từng cấp, GeoJSON ranh giới trong `data/geo/` (navigation.md §3)
- [x] Giám sát: trang **Việc cần làm**; bố cục chuẩn trang + menu con dùng chung (`_Layout`, partial `_SubNav`, `_Breadcrumb`)
- [x] A26 Bản đồ trực tiếp: `LiveFeedService`, htmx poll 15 giây, chế độ trình chiếu (BR-142..144)
- [x] A1 Dashboard:
  - ô số liệu và so kỳ trước;
  - bảng phân hiệu/tỉnh (bấm vào xem chi tiết);
  - xu hướng sản phẩm 12 tuần (Chart.js);
  - cảnh báo
- [x] A9 Báo cáo + xuất Excel
- [x] `KpiService` tính K01..K12 (BR-111..115) + **test từng KPI** với dữ liệu mẫu; `KpiJob` chạy hằng đêm; chốt KPI khi chốt sổ (BR-116)
- [x] A25 Trọng số KPI (bật/tắt, trọng số, mục tiêu chung); mốc so sánh tự tính (BR-114), không nhập chỉ tiêu
- [x] A24 KPI & đánh giá:
  - tab Tháng: xếp hạng, ma trận màu;
  - tab Năm: đường 12 tháng, lũy kế
- [x] A23 Hồ sơ chuyên viên:
  - radar, các tab;
  - lịch tháng (BR-125);
  - hành trình ngày + phát lại + quãng đường ước tính + khoảng trống (BR-121..123);
  - theo địa điểm (BR-124)
- [x] F15 Kết quả của tôi (BR-118)
- [x] Test quyền: Supervisor không xem điểm, Rep không xem điểm, Analyst không xem hành trình (BR-118, 126)
- [x] Tối ưu truy vấn dashboard: tải < 2 giây với dữ liệu giả lập 1 năm (30 chuyên viên, khoảng 3.000 điểm bán)

**Nghiệm thu:**
- số liệu trên A1 khớp với A5 và A9 cho cùng kỳ;
- với dữ liệu mẫu, tính tay K01–K12 của một chuyên viên khớp với hệ thống;
- từ A24 bấm vào một chuyên viên → A23 → chọn một ngày → phát lại hành trình đúng thứ tự giờ của các phiếu;
- bấm một điểm bán → thấy mọi lần chuyên viên có mặt trong tháng.

**Đã xong 2026-12-17.** 967 test xanh, 8 test để riêng (1 chờ M7, 7 test hiệu năng chỉ chạy khi đặt `FIELDSALES_PERF=1`), Testcontainers PostgreSQL 16; có ma trận quyền 18 đường dẫn × 5 vai trò chạy qua HTTP và test quét chữ cấm (chỉ tiêu, mã KPI, mã BR, mã màn hình) trên các màn M6. **Hiệu năng** với 1 năm dữ liệu giả lập (30 chuyên viên, 3.000 điểm bán, ~113 nghìn phiếu đơn, ~146 nghìn dòng, 144 nghìn điểm vị trí), giữa 5 lần đo: Điều hành 152 ms, Tổng quan tháng 694 ms, Tổng quan năm 1.324 ms (trước khi sửa 3.171 ms), Xếp loại & KPI tháng 30 ms / năm 121 ms, hành trình ngày 81 ms, báo cáo theo chuyên viên cả năm 386 ms, Trực tiếp hôm nay 105 ms, trình chiếu 166 ms; không thêm chỉ mục. Xem bằng trình duyệt với dữ liệu demo: Trực tiếp hôm nay và trình chiếu ở 1366 px và 1920 px, Kết quả của tôi ở 360 px; Diễn biến (đủ ba kiểu xem, thử phương án, đi sâu tới chuyên viên, ghim) và Báo cáo theo ngày ở 1366 px với Trưởng phòng, Giám sát, Tổng hợp (không tràn ngang, không lỗi JS). Diễn biến (A42) và Báo cáo theo ngày (A43) làm xong cùng ngày, xem decisions.md. Chưa làm: bộ lọc trình chiếu theo tỉnh (đang theo phân hiệu); mốc đổi thuế, giá trên Diễn biến.

## M7 — Bộ phận tổng hợp: hồ sơ, đối chiếu tháng, chốt sổ
- [x] `ComplianceService`: quét C1..C8 (BR-70) + test từng loại
- [x] A20 Kiểm tra hồ sơ; tạo yêu cầu bổ sung hàng loạt
- [x] A21 + F13 Yêu cầu bổ sung: Rep được bổ sung đúng phần yêu cầu kể cả khi ngày đã chốt (BR-71) + test
- [x] F14 Kiểm kê cuối tháng (BR-72)
- [x] A22 Đối chiếu tháng: tạo, giải trình, điều chỉnh, Rep ký, duyệt (BR-73) + test các con số
- [x] A15 Tình trạng số liệu; A16 báo cáo tổng hợp (BR-74), chốt sổ (BR-75), mở sổ (BR-76) + test khóa chứng từ
- [x] A28 Báo cáo theo mẫu giấy: 2 mẫu Excel, tải ảnh bản có dấu (BR-150, 151, 154, 155) + test số khớp phiếu đơn
- [x] Cờ dồn cuối tháng (BR-156) + test
- [x] A29 Lưu trữ: cây Năm → Quý → Tháng → Tuần → Ngày, hồ sơ đóng góp từng chuyên viên, tải gói zip (navigation.md §4) + test số liệu tháng đã chốt không đổi
- [x] Khi đối chiếu tháng được duyệt thì tính K12; khi chốt sổ thì chốt KPI tháng (BR-115, 116)

**Nghiệm thu:**
- phiếu đơn thiếu ảnh hiện trong A20 → gửi yêu cầu → Rep chụp bổ sung (ngày đã chốt) → Analyst đóng;
- kiểm kê lệch 2 bao → đối chiếu tháng hiện chênh lệch −2 → điều chỉnh → Rep ký → Analyst duyệt;
- chốt sổ xong không ai sửa được chứng từ trong tháng; Admin mở sổ phải ghi lý do.

**Đã xong 2026-12-17.** 1.066 test xanh, 7 test hiệu năng để riêng (chỉ chạy khi đặt `FIELDSALES_PERF=1`); `dotnet build -warnaserror` sạch. Nghiệm thu bằng test tự động (yêu cầu bổ sung ngày đã chốt, đối chiếu tháng lệch → điều chỉnh → ký → duyệt, chốt sổ khóa mọi vai trò, mở sổ bắt buộc lý do) và xem bằng trình duyệt với dữ liệu demo: Cuối tháng (4 bước), đối chiếu tháng, mẫu giấy, chốt sổ rồi mở sổ, Lưu trữ ở 1366 px với Tổng hợp và Trưởng phòng; chuyên viên ký đối chiếu tháng, Tháng đã chốt ở 360 px (nút ký cao 52 px, không tràn ngang, không lỗi JS). Chưa làm: kho gói có khóa (M7b), sửa mẫu báo cáo trên giao diện (mẫu nằm ở `ReportTemplate`, sửa bằng dữ liệu).

## M6b — Phiên tháng (BR-171..178)
- [x] `MonthSession` + trình chuẩn bị phiên, thanh phiên dùng chung (`SessionBar`), màn Phiên tháng, F0 Đầu tháng, tồn đầu phiên tự chuyển khi chốt sổ.

**Nghiệm thu:** phát hành phiên → 00:00 ngày 1 chuyển Đang chạy; thẻ đầu tháng hiện ở lần mở app đầu tiên nhưng không chặn lập phiếu (BR-175, đổi 2026-12-15); phiếu nhận mới hiện ngay trên màn Phiên tháng của 3 vai trò; chốt sổ T(n) → tồn đầu phiên T(n+1) cập nhật.

**Đã xong 2026-12-17.** 1.129 test xanh, 7 test hiệu năng để riêng; `dotnet build -warnaserror` sạch. Nghiệm thu bằng test tự động (phát hành → 00:00 ngày 1 Đang chạy; thẻ Đầu tháng hiện một lần, không chặn phiếu đơn, phiếu nhận, hàng đợi; phiếu nhận mới hiện trên màn Phiên tháng của Trưởng phòng, Giám sát, Tổng hợp; chốt sổ → tồn đầu phiên sau hết tạm tính, mở sổ → tạm lại) và xem bằng trình duyệt với dữ liệu demo: thanh phiên, Phiên tháng (năm, quý, tháng, tuần), trình chuẩn bị 4 bước ở 1366 px với 3 vai trò; thẻ Đầu tháng ở 360 px (nút cao 52 px, không tràn ngang, không lỗi JS). Bỏ, đổi so với kế hoạch: xem `decisions.md` 2026-12-17 M6b. Chưa làm: niêm phong gói lưu trữ khi chốt phiên (M7b).

## M7b — Am hiểu thị trường & lưu trữ có khóa
- [x] `SalesCubeJob` 02:15, `ForecastJob` thứ Hai 03:00, `InsightMonthlyJob` ngày 1 lúc 04:00; màn **Thị trường** (A30, BR-221) gồm biểu đồ thời gian, sản phẩm, diễn biến tuần, nhóm điểm bán.
- [x] Kho lưu trữ có khóa A29 (`ArchiveService`, AES-256-GCM có sẵn trong .NET), khóa khôi phục, kiểm mã hằng đêm (`ArchiveIntegrityJob`).
- [x] Xuất ZIP có mật khẩu (BR-167, Task 14): `SharpZipLib` duyệt 2026-12-17; gói đang mở tải ra dạng ZIP AES-256 với mật khẩu riêng của tệp, có nhật ký (`ArchiveExportTests`).
- [ ] Giai đoạn 2 (sau 3 tháng có ảnh thật): nhận diện cửa hàng qua ảnh — **chờ duyệt `Microsoft.ML.OnnxRuntime`** (Task 15).

**Nghiệm thu:** dự kiến có khoảng lệch; các kỳ con cộng đúng bằng kỳ cha ở mọi cấp, mọi bộ lọc; gói đã niêm phong không mở được khi sai mật khẩu, mã kiểm phát hiện tệp bị sửa.

**Đã xong 2026-12-17** (Task 14 làm thêm cùng ngày sau khi duyệt `SharpZipLib`; Task 15 còn chờ giai đoạn 2). 1.204 test xanh, 7 test hiệu năng để riêng; `dotnet build -warnaserror` sạch. Nghiệm thu bằng test tự động: dự kiến có khoảng lệch và các kỳ con cộng đúng kỳ cha (`MarketServiceTests`, `MarketPageTests`); sai mật khẩu không mở được gói, sai 5 lần khóa 15 phút, đổi mật khẩu thì mật khẩu cũ hết tác dụng mà tệp không bị viết lại, khóa khôi phục mở được gói khi quên mật khẩu; sửa 1 byte, cắt tệp, đảo khối đều bị phát hiện, job kiểm mã đêm báo "Bị thay đổi" (`tests/FieldSalesDms.Tests/Archive`). Xem bằng trình duyệt ở 1366 px với dữ liệu demo: tạo kho và in khóa khôi phục (Trưởng phòng), niêm phong tháng 11 (Tổng hợp, có đo độ mạnh mật khẩu), mở gói sai rồi đúng mật khẩu, xem trang tính trong gói, A30 có nhãn "Đã bán tính đến hết hôm qua"; Giám sát vào kho bị chặn; không lỗi JS, không tràn ngang. Bỏ, đổi so với kế hoạch: `decisions.md` 2026-12-17 (hai dòng M7b). **Còn chờ người dùng:** ai giữ khóa khôi phục và ai đặt mật khẩu gói (đang làm theo mặc định: Trưởng phòng giữ khóa khôi phục, Tổng hợp đặt mật khẩu).

## M9 — AI tự chủ (ĐỀ XUẤT, chưa quyết — market-intelligence.md §7)
- Gợi ý lượng hàng theo điểm bán và theo phiên; phát hiện bất thường; quy trình tự học, thay mô hình an toàn.
- Khi được duyệt: Ollama + mô hình ngôn ngữ mở cho tóm tắt, nháp hướng xử lý, "Hỏi số liệu"; OnnxRuntime cho nhận diện ảnh.

**Nghiệm thu:** mô hình mới chỉ thay bản cũ khi chạy thử tốt hơn; tắt Ollama phần mềm vẫn chạy; không câu nào của AI chứa từ cấm.

## M8 — Hoàn thiện & triển khai
- [x] A13 Cấu hình, A14 Nhật ký
- [x] Kiểm tra bảo mật theo `docs/security.md` (`docs/security-checklist.md`: phần mềm có bằng chứng; phần hạ tầng chờ máy thật)
- [x] Script backup (`pg_dump` + uploads + gói lưu trữ + khóa, tự khôi phục thử, mã hóa), tài liệu khôi phục (`docs/runbook.md`)
- [ ] Chốt nơi đặt máy chủ và đường kết nối — **chờ quyết định**; hướng dẫn cài (`docs/deploy.md`) đã viết cho máy văn phòng + systemd, đường kết nối để ba cách
- [x] Hướng dẫn sử dụng 1 trang cho từng vai trò (`docs/huong-dan/`) — **chưa có ảnh chụp màn hình** (danh sách ảnh cần chụp: `scripts/screenshots/README.md`)

**Nghiệm thu:** cài mới từ đầu trên máy sạch theo `docs/deploy.md` chạy được; backup rồi khôi phục sang máy khác thành công.

**Đã xong phần code 2026-12-17.** 1.266 test xanh, 8 test hiệu năng và thử tải để riêng (chỉ chạy khi đặt `FIELDSALES_PERF=1`); `dotnet build -warnaserror` sạch; CI (`.github/workflows/ci.yml`) chạy khi mở PR và đẩy `main`. Sao lưu: test Testcontainers khôi phục bản dump vào CSDL sạch, khớp số dòng mọi bảng và chuỗi băm nhật ký; `backup.sh` và `restore.sh` chạy thử trong container PostgreSQL 16 (khôi phục sang CSDL khác, đè có `--replace`, từ chối khi sai mã kiểm). Thử tải trong tiến trình: 30 chuyên viên gửi dồn 300 phiếu, không lỗi, 95% 650 ms (mục tiêu 500 ms, nghẽn ở khóa nối chuỗi băm nhật ký; tải thật thấp hơn nhiều). **Chưa nghiệm thu** hai việc phải làm trên máy thật: cài từ đầu theo `deploy.md`, khôi phục sang máy khác (ghi biên bản ở `runbook.md` mục 16). Còn chờ: nơi đặt máy chủ và đường kết nối, nơi lưu bản sao ngoài văn phòng, ảnh chụp màn hình, thử tải trên máy thật. Mã QR cho hai lớp đã có (QRCoder, duyệt 2026-12-17); PostgreSQL 16 đã chốt cho bản vận hành.

## Bổ sung 2026-12-15
- **M1:** Sổ nhà phân phối (A34), ghi công ty xuất và nhà phân phối bán ra (A35): BR-186..190, mỗi quy tắc có test.
- **M3:** Nơi quen trên điện thoại (BR-191). Đã xong 2026-12-16.
- **M5:** Chuỗi hàng (A36), Báo cáo tùy chọn (A37, BR-192). Đã xong 2026-12-16, kèm Truy xuất hàng (A40, BR-215).

## Bổ sung 2026-12-18
- [x] Giao diện văn phòng theo bản mẫu `design/mockups.html`; thêm **Trong ngày** (A38), **Phân tích & dẫn chứng** (A39), ô tìm Ctrl K; dữ liệu demo 6 tỉnh, hơn một năm. 1.314 test xanh, 8 test hiệu năng để riêng.
- [x] **Làm tiếp:** hình, ký hiệu sinh động, hiệu ứng rê chuột và bấm đi đúng chỗ như bản mẫu `design/mockups.html` (người dùng yêu cầu 2026-12-18; mới giống bố cục, chưa so từng hiệu ứng). Kèm hai phần còn thiếu: biểu đồ từng người so năm trước ở Báo cáo của Giám sát, cột nhỏ nhập/xuất theo ngày ở Truy xuất hàng. **Xong 2026-12-19:** ô gợi ý chung `data-tt`, thẻ rê chuột trên bản đồ Điều hành, ô số và cột bấm đi sâu, cột xếp được ở bảng KPI, hai phần còn thiếu đã thêm (cùng số với báo cáo, BR-222; không đặt mức phải đạt, BR-114); rà ba vai trò ở 1440, 1100, 820 px và sửa các lỗi tìm thấy (tràn ngang, tiêu đề tháng "T@m", vệt xám bản đồ, liên kết dẫn tới trang không có quyền).

## Bổ sung 2026-12-19
- [x] Văn phòng: chuyển trang êm giữ chỗ đang xem, nền động, rà và căn chỉnh từng màn (design-system.md 6f).
- [x] Đánh giá mặt hàng (BR-223), công cụ xem bảng và mức thu phóng (design-system.md 6g), nhớ tạm kết quả màn tổng hợp (architecture.md mục 3).

## Bổ sung 2026-12-21
- [x] Bản đồ văn phòng làm lại bằng bộ đồ dùng chung: bốn kiểu nền, nhãn có đường dẫn, khung ngắm, xem lại 8 tuần và xem lại hôm nay (design-system.md 6h).
- [ ] Đường hàng đi từ nhà máy tới nhà phân phối trên bản đồ: cần tọa độ nhà máy và kho.

## Bổ sung 2026-12-22
- [x] Giao diện văn phòng kiểu dashboard cao cấp, trung tính: thẻ bo 16 px, menu nền sáng có nút tròn thu/mở và nút đóng ngăn kéo, thẻ gợi ý bản đồ không bị che, màu theo nhóm việc ở menu, đầu trang và thẻ số, thẻ số chính chuyển sắc xanh, % tăng giảm dạng viên nhãn, kiểu chung cho biểu đồ; bỏ nền động, cảnh đường ở menu, ô biểu tượng màu; đăng nhập nền phẳng; tải sẵn phông (design-system.md 6i).
