# Màn hình

> **Menu hiển thị theo [navigation.md](navigation.md)** (gộp nhiều màn dưới đây thành ≤ 6 mục/vai trò, đi sâu từ ngoài vào trong). Mã F*/A* chỉ để đối chiếu tài liệu, không hiện trên giao diện. Chữ trên giao diện theo [glossary.md](glossary.md).

Phân công vai trò: [roles.md](roles.md). Quy tắc: [business-rules.md](business-rules.md). Phác họa giao diện: [../design/mockups.html](../design/mockups.html) (bố cục tham khảo, không phải thiết kế cuối).

## A. Chuyên viên bán hàng — mobile (`/field/...`)
Nguyên tắc:
- cỡ chữ tối thiểu 16 px, nút cao ≥ 48 px;
- mỗi màn hình tối đa 1 việc chính;
- chạm để chọn thay vì gõ (BR-90..99).

| # | Màn hình | Nội dung |
|---|---|---|
| F1 | Đăng nhập | Số điện thoại + mật khẩu; nhớ đăng nhập 30 ngày |
| F2 | **Hôm nay** (trang chủ) | **Đầu trang:** thông báo bắt buộc xác nhận chưa đọc thì hiện toàn màn hình trước (BR-81); huy hiệu **"Cần bổ sung (n)"** (BR-71). **Hai nút lớn:** **+ Phiếu đơn** và **+ Nhận hàng**. **Danh sách điểm bán hôm nay:** điểm trong kế hoạch trước, sau đó các điểm thuộc xã đã lên kế hoạch, sắp theo lâu chưa ghé; mỗi dòng có tên, địa chỉ ngắn, trạng thái (chưa ghé / đã bán / không bán). **Cuối trang:** nút "Chốt ngày" |
| F3c | **Ảnh check-in** | Mở từ F3, bắt buộc với mọi phiếu đơn: camera sau chạy ngay trong trang, khung ngắm, dấu giờ + GPS + tên điểm in lên ảnh, nút chụp to; **không có nút chọn từ thư viện**; chụp lại được trước khi lưu (BR-161) |
| F3 | **Phiếu đơn** | Thứ tự từ trên xuống: (1) thông tin điểm bán điền sẵn (SĐT bấm để gọi), nút "Sửa" → đề xuất sửa (BR-57); (2) trạng thái GPS; (3) hai nút lớn **Bán** / **Không bán**; (4) Bán: sản phẩm theo BR-93, nút −/+, chip số lượng, "Như lần trước", tồn còn lại; Không bán: chạm chọn lý do; (5) chip phản hồi sản phẩm mới (BR-86); (6) **chụp ảnh xác nhận**; (7) chip ghi chú; (8) tổng tiền + nút **Lưu**. Bản nháp tự lưu vào localStorage |
| F4 | Nhập bù | Như F3, thêm ô chọn giờ ghé, không lấy GPS, có nhãn "Nhập bù" |
| F5 | Chốt ngày | Tóm tắt: số phiếu đơn, hàng nhận, hàng bán, doanh thu, tồn cuối ngày; ô ký tay; nút Xác nhận |
| F6 | Tồn trên tay | Sản phẩm và số lượng tồn (tồn thấp tô màu); lịch sử nhận hàng |
| F7 | Kế hoạch tuần | 6 thẻ T2–T7; mỗi ngày chạm chọn xã/phường (hoặc "Nhận hàng" / "Nghỉ"), gợi ý điểm bán lâu chưa ghé trong xã; nút "Chép tuần trước"; nút **Trình**; sửa được các ngày chưa tới |
| F8 | Thêm điểm bán | Bước 1: nhập SĐT → nếu trùng thì gợi ý điểm bán đã có. Bước 2: tên cửa hàng, tên chủ; xã và loại điểm bán chọn sẵn; địa chỉ chi tiết (không bắt buộc); GPS tự lấy; ảnh mặt tiền. Dùng được ngay, chờ giám sát xác minh |
| F9 | Lịch sử | Phiếu đơn và phiếu nhận 7 ngày gần nhất |
| F10 | Thông báo | Danh sách thông báo, chưa đọc in đậm; xem chi tiết; nút "Đã hiểu" |
| F11 | Sản phẩm | Sản phẩm đang bán, sản phẩm MỚI lên đầu: ảnh, giá, điểm nổi bật khi chào hàng |
| F12 | **Phiếu nhận hàng** | Ba màn lần lượt: (1) nhà phân phối trong tỉnh và **kho**; (2) **chụp ảnh phiếu xuất** (bắt buộc); (3) kiểm loại sản phẩm và số bao đọc từ phiếu, số chứng từ (không bắt buộc). Lưu → tồn cộng ngay (BR-22) |
| F16 | **Số liệu theo ngày** | Mở từ Tôi: chọn ngày → bán, doanh thu, phiếu đơn, nhập hàng, còn trên tay cuối ngày, từng việc. Chỉ số của mình (BR-195, BR-216) |
| F13 | **Cần bổ sung** | Danh sách yêu cầu của bộ phận tổng hợp: nội dung, hạn, chứng từ liên quan; mở ra là đến đúng chỗ cần bổ sung (chụp thêm ảnh, ký, ghi giải trình); nút "Đã bổ sung" (BR-71) |
| F14 | **Kiểm kê & đối chiếu tháng** | Cuối tháng: danh sách sản phẩm với tồn sổ sách điền sẵn, chỉ sửa chỗ lệch, ký → nộp (BR-72). Khi đối chiếu tháng chờ ký: xem bảng đối chiếu tháng, ký xác nhận (BR-73) |
| F15 | Kết quả của tôi | Doanh thu và sản lượng tháng so với tháng trước và cùng kỳ, số phiếu đơn hôm nay / tuần. Không hiện điểm KPI, không hiện xếp hạng (BR-118) |

**Đường dẫn đã làm ở M4:** F2 `/field` · F3 chọn điểm `/field/phieu-don`, phiếu `/field/phieu-don/{điểm}` (sửa `?sua={phiếu}`, nhập bù `?bu=yyyy-MM-ddTHH:mm`) · F4 `/field/nhap-bu` · F5 `/field/chot-ngay` · F8 danh sách `/field/diem-ban`, thêm `/field/diem-ban/moi`, thẻ điểm `/field/diem-ban/{id}` · F9 `/field/lich-su`, chi tiết `/field/lich-su/{id}`, phiếu nhận `/field/lich-su/nhan/{id}` · A3 `/admin/tra-cuu/phieu-don`. F3c là phần camera ngay trong F3; máy không mở được camera trong trang thì dùng ô chụp của máy (`capture`), không chọn từ thư viện được trên điện thoại.

**Thanh điều hướng dưới:** **Hôm nay · Thông báo (số chưa đọc) · Kế hoạch · Thêm**
Menu **Thêm** gồm: Kết quả của tôi, Tồn trên tay, Sản phẩm, Lịch sử, Nhập bù, Thêm điểm bán, Kiểm kê & đối chiếu tháng, Đăng xuất.

## B. Văn phòng — desktop (`/admin/...`)

### Trưởng phòng
| # | Màn hình | Nội dung |
|---|---|---|
| A26 | **Bản đồ trực tiếp** | Bản đồ lớn toàn phòng: vị trí lần cuối của từng chuyên viên (màu theo độ cũ, BR-142), sự kiện mới nhấp nháy tại chỗ (phiếu đơn, không bán, nhận hàng, điểm mới, chốt ngày); dải số liệu hôm nay chạy liên tục; danh sách chuyên viên theo trạng thái (Đang hoạt động / Im lặng / Chưa bắt đầu / Đã chốt); bảng tin sự kiện; lọc phân hiệu; **chế độ trình chiếu TV** (BR-143, 144) Bấm một người: đường nối các điểm đã đến trong ngày, dải ảnh theo giờ, nút phát lại, thẻ đối chiếu ảnh và GPS (BR-142, 143). |
| A1 | **Dashboard tổng quan** | **Khối KPI:** điểm trung bình toàn phòng tháng này, 5 chuyên viên cao nhất và thấp nhất, phân hiệu dẫn đầu (bấm vào → A24). **Ô số liệu:** doanh thu, sản lượng (hôm nay / tuần / tháng, % so kỳ trước), số điểm bán có đơn, số chuyên viên hoạt động hôm nay, tổng tồn toàn phòng. **Bảng phân hiệu/tỉnh:** doanh thu, sản lượng, tồn, số điểm bán, độ phủ sản phẩm mới, % ngày đã chốt; bấm vào để xem chi tiết. **Sản phẩm:** xu hướng 12 tuần, sản phẩm bán chạy/chậm, sản phẩm mới. **Cảnh báo:** tồn thấp/cao (BR-27), phân hiệu giảm doanh thu, chuyên viên không có phiếu đơn hôm nay, hồ sơ thiếu nhiều |
| A5 | **Luồng hàng: Nhận – Bán – Tồn** | **Bảng tin phiếu nhận hàng mới nhất** (thời gian thực, có ảnh chứng từ, trạng thái kiểm tra). **Bảng chuyên viên × sản phẩm:** tồn đầu tuần/tháng, nhận, bán, điều chỉnh, **tồn hiện tại**, số ngày bán còn đủ; tô màu theo cảnh báo. Lọc phân hiệu, kỳ; bấm vào một ô xem chứng từ chi tiết. Xuất Excel |
| A24 | **KPI & đánh giá** | **Tab Tháng:** bảng xếp hạng chuyên viên (tổng điểm, xếp loại A/B/C/D, ▲▼ so tháng trước, nhãn "tạm tính" hoặc "đã chốt"); **ma trận chuyên viên × K01..K12** tô màu theo điểm; xếp hạng phân hiệu; biểu đồ phân bố xếp loại; lọc phân hiệu. **Tab Năm:** đường điểm 12 tháng của từng chuyên viên và phân hiệu; lũy kế doanh thu so với cùng kỳ năm trước; tháng tốt nhất / kém nhất. Bấm tên chuyên viên → A23. Xuất Excel |
| A23 | **Hồ sơ chuyên viên** | **Đầu trang:** tên, phân hiệu, ngày vào làm, điểm KPI tháng, xếp loại, **biểu đồ radar 3 nhóm** (Kết quả / Hoạt động / Kỷ luật), xu hướng 6 tháng. Chọn tháng. **Các tab:** (1) **Tổng quan**: 12 KPI kèm thực tế / mục tiêu / điểm. (2) **Lịch & hành trình**: lịch tháng (BR-125) → bấm ngày → bản đồ các điểm đánh số theo giờ, nối thành đường, danh sách sự kiện theo giờ (nhận hàng, phiếu đơn, thời gian tại điểm, khoảng cách từ điểm trước, cờ), thanh phát lại (BR-121..123), tóm tắt ngày; chế độ "cả tháng" hiện mọi điểm tô màu theo ngày và bản đồ nhiệt. (3) **Địa điểm**: bảng xã/phường và điểm bán trong tháng (số lần đến, số lần bán, doanh thu, lần cuối) → bấm vào xem từng lần có mặt kèm ảnh (BR-124). (4) **Hàng hóa**: nhận – bán – tồn trong tháng, đối chiếu tháng. (5) **Hồ sơ**: hồ sơ thiếu, yêu cầu bổ sung. |
| A25 | Trọng số KPI | Không nhập chỉ tiêu (BR-114): mốc so sánh tự tính, chỉ xem; bật/tắt KPI, trọng số, mục tiêu mặc định, ngưỡng xếp loại (BR-111..114) |
| A44 | Phân quyền (Thiết lập, Trưởng phòng) | Bảng việc × vai trò bật/tắt, lưu kèm lý do, về mặc định; cấp thêm/bớt riêng từng người có hạn; quyền xem vị trí chỉ cấp riêng, tối đa 31 ngày; "Xem như người này" hiện menu người đó thấy (BR-213, BR-214) |

### Chuyên viên kỹ thuật & giám sát
| # | Màn hình | Nội dung |
|---|---|---|
| A2 | **Bản đồ điểm bán (kiểu quản lý game)** | Bản đồ thật (đường phố / vệ tinh); biểu tượng theo loại, màu theo hạng, nhãn trạng thái, tự gom cụm (BR-100..105). **Thanh bên:** bảng tin "Điểm mới" (BR-106), bộ lọc (phân hiệu, chuyên viên, hạng, nhãn, loại), số liệu nhanh (số điểm theo hạng, % lâu chưa ghé). **Lớp phủ:** nhiệt doanh số, lộ trình ngày của chuyên viên, độ phủ xã (BR-107). Bấm điểm → **thẻ điểm bán** |
| A27 | **Hồ sơ điểm bán 360°** | **Danh sách:** phễu vòng đời (Tiềm năng → Mới → Đang mua → Nguy cơ → Ngủ đông → Mất), lọc theo giai đoạn, sức khỏe, hạng, chuyên viên; cột chu kỳ mua, ngày dự kiến mua. **Chi tiết:** thẻ liên hệ (SĐT bấm gọi, địa chỉ, ảnh, giấy phép), giai đoạn + lịch sử chuyển, thói quen mua (cơ cấu sản phẩm, số lượng quen, thứ/giờ hay mua, chu kỳ, xu hướng), dòng thời gian các lần ghé, phản hồi sản phẩm mới, lịch sử sửa (BR-139..141) |
| A4 | Kế hoạch tuần | Lưới chuyên viên × ngày (xã đã lên kế hoạch); trạng thái trình, trễ; so bản trình ban đầu với bản hiện tại; tổng lượt ghé; số điện thoại người chưa trình; xuất Excel cả tỉnh hoặc một người. **Không duyệt, không nhận xét** (BR-220) |
| A32 | **Phân công khu vực** | Bản đồ khu vực và người phụ trách; bàn giao khu vực 3 bước: chọn người nhận, kiểm tra (điểm bán, kế hoạch, hàng còn giữ), xác nhận ngày hiệu lực; hủy được trước ngày đó (BR-179..181) |
| A33 | **Nạp dữ liệu** | 6 bước nạp dữ liệu thật, nhận cột theo tên, xem trước từng dòng (đúng, đã tự sửa, cần xem, có thể trùng); thanh cho biết có dữ liệu bao lâu thì dùng được phần nào (BR-183, 184) |
| A10 | Danh mục | Phân hiệu, **Nhà phân phối**, Sản phẩm (+bảng giá, sản phẩm mới), Điểm bán (danh sách, sửa, import/export Excel), Địa bàn, Lý do không bán, Câu ghi chú nhanh |
| A11 | Người dùng | Tạo, khóa tài khoản; gán vai trò, phân hiệu; đặt lại mật khẩu (Supervisor không tạo hay sửa được Admin) |
| A12 | Trường tùy biến (tab "Thông tin thêm" trong Thiết lập) | Định nghĩa trường thêm cho Điểm bán / Sản phẩm |
| A13 | Cấu hình | Các tham số trong business-rules.md |
| A17 | Thông báo | Soạn, chọn đối tượng, bắt buộc xác nhận, ảnh kèm; bản nháp tự sinh; theo dõi đã xem / đã xác nhận, người chưa đọc kèm số điện thoại để gọi (không có nút nhắc, BR-219); gỡ thông báo đang hiện |
| A18 | **Sản phẩm** (Trưởng phòng: trong Thị trường; Giám sát: theo phân hiệu) | Bốn thẻ mặt hàng (vỏ bao, số bao tháng này, tỷ trọng, so cùng kỳ) → bấm một mặt hàng: giá, đã bán, doanh thu, số điểm đã mua, tỷ lệ mua lại, hàng trên tay đủ mấy ngày; sức bán theo thời gian (cùng biểu đồ A30); khu vực nào bán nhiều; độ phủ theo khu vực so với mức chung. Sản phẩm mới thêm lý do điểm bán chưa lấy (số đếm, không kèm lời khuyên). Bảng **Đánh giá các mặt hàng** (BR-223): nhãn, có mặt, mua lại, nhịp 12 tuần, hàng trên tay; danh sách điểm chưa có xếp theo khả năng lấy khi tự kiểm đạt |
| A19 | Xác minh điểm bán | Điểm bán mới chưa xác minh (ảnh, vị trí trên bản đồ, cảnh báo trùng gần đó → Gộp); đề xuất sửa thông tin (cũ / mới) → Duyệt / Từ chối |

### Bộ phận tổng hợp
| # | Màn hình | Nội dung |
|---|---|---|
| A20 | **Kiểm tra hồ sơ** | Danh sách hồ sơ thiếu C1..C8 (BR-70), nhóm phân hiệu → chuyên viên → loại; số lượng từng loại; chọn nhiều dòng → **Tạo yêu cầu bổ sung** (nội dung soạn sẵn theo loại, hạn mặc định 2 ngày) |
| A21 | Yêu cầu bổ sung | Theo dõi trạng thái: Đang chờ / Đã bổ sung / Đã đóng / Quá hạn; mở xem phần đã bổ sung → Đóng hoặc Trả lại |
| A6 | Phiếu nhận hàng | Danh sách phiếu chờ kiểm tra; xem ảnh chứng từ cạnh các dòng hàng → **Đạt** / **Cần bổ sung** (BR-24) |
| A7 | Điều chỉnh tồn | Lập phiếu điều chỉnh kèm lý do (BR-26) |
| A22 | **Đối chiếu tháng** | Bảng chuyên viên × trạng thái kiểm kê/đối chiếu tháng; mở một bản: theo sản phẩm có tồn đầu, nhận, bán, điều chỉnh, tồn sổ sách, tồn kiểm kê, chênh lệch; yêu cầu giải trình, lập điều chỉnh, gửi ký, duyệt (BR-72, 73); in hoặc xuất Excel từng bản |
| A28 | **Báo cáo theo mẫu giấy** | Chọn chuyên viên × tháng → xem trước 2 mẫu (Báo cáo bán hàng tháng, Danh sách khách hàng tháng), sửa ≤ 3 dòng nhận xét thị trường, xuất Excel / in; tải lên ảnh bản đã ký, đóng dấu; cột trạng thái "Đã có bản dấu" (BR-150, 151, 155) |
| A29 | **Lưu trữ** | Cây thời gian Năm → Quý → Tháng → Tuần → Ngày; bảng chuyên viên của kỳ; hồ sơ đóng góp + chứng từ từng người; tải gói lưu trữ zip (navigation.md §4) |
| A15 | Tình trạng số liệu | Tóm tắt theo phân hiệu: số hồ sơ thiếu, yêu cầu quá hạn, đối chiếu tháng đã duyệt / tổng |
| A16 | Tổng hợp & chốt sổ tháng | Báo cáo tổng hợp (BR-74) → xuất Excel → Chốt sổ (BR-75); các tháng đã chốt, tải lại file |

### Dùng chung
| # | Màn hình | Nội dung |
|---|---|---|
| A3 | Phiếu đơn | Bảng lọc theo ngày, phân hiệu, chuyên viên, cờ; xem chi tiết (ảnh, vị trí); sửa sau chốt ngày (Analyst, ghi lý do) |
| A8 | Tồn kho | Tồn theo chuyên viên × sản phẩm; theo phân hiệu |
| A9 | Báo cáo | Doanh số/sản lượng theo chuyên viên, phân hiệu, sản phẩm, kỳ; tỷ lệ nhập tại chỗ; tỷ lệ thực hiện kế hoạch; tất cả **xuất Excel** |
| A14 | Nhật ký | Tra cứu AuditLog |
| A30 | **Thị trường** (Trưởng phòng) | 4 tab: **Theo thời gian và khu vực** · **Sản phẩm** (A18) · **Diễn biến tuần** (A42) · **Nhóm điểm bán** (5 nhóm theo thói quen mua, xã còn dư địa). Tab đầu: chọn khu vực và mặt hàng; ba ô kỳ trước / đang xem / kỳ sau; biểu đồ dài Nhiều năm → Năm → Quý → Tháng → Tuần → Ngày, kiểu trải dài hoặc chồng các năm, tách theo mặt hàng, bảng số, Excel; xếp hạng mặt hàng và khu vực; bảng khu vực × mặt hàng (tỷ trọng, so cùng kỳ, số bao); bảng 12 tháng × các năm (BR-221) |

## C. Quyền truy cập theo vai trò
> Đây là **bộ quyền mặc định**. Trưởng phòng đổi được từng quyền cho từng vai trò hoặc từng người ở Thiết lập → Phân quyền (BR-213).

✅ toàn quyền · ✏️ ghi một phần · 👁 chỉ xem · — không truy cập

| Màn hình | Trưởng phòng (Admin) | KT & Giám sát (Supervisor) | Tổng hợp (Analyst) | Bán hàng (Rep) |
|---|---|---|---|---|
| F1–F14 | — | — | — | ✅ dữ liệu của mình |
| A1 Dashboard tổng quan | ✅ | 👁 cả phòng, mở sẵn phân hiệu được giao | 👁 | — |
| A24 KPI & đánh giá, A25 Trọng số KPI | ✅ | — (bật được quyền xem điểm, BR-213) | — | — |
| A44 Phân quyền | ✅ | — | — | — |
| A23 Hồ sơ chuyên viên | ✅ | 👁 hành trình, địa điểm, hàng hóa cả phòng (theo quyền) | — | — |
| A5 Luồng hàng | ✅ | 👁 | 👁 | — |
| A38 Số liệu ngày | ✅ | 👁 cả phòng, mở sẵn phân hiệu được giao | 👁 không có vị trí | ✅ của mình (F16) |
| A39 Phân tích & dẫn chứng | ✅ | — | 👁 | — |
| A40 Truy xuất hàng | ✅ | 👁 cả phòng, mở sẵn phân hiệu được giao | 👁 | — |
| A41 Đội ngũ | ✅ | — | — | — |
| A42 Diễn biến | ✅ | 👁 cả phòng, mở sẵn phân hiệu được giao | — | — |
| A43 Báo cáo theo ngày | ✅ | 👁 cả phòng, mở sẵn phân hiệu được giao | 👁 cả phòng | — |
| A26 Bản đồ trực tiếp | ✅ | 👁 cả phòng, mở sẵn phân hiệu được giao | — | — |
| A2 Bản đồ điểm bán | ✅ | ✅ | 👁 | — |
| A27 Hồ sơ điểm bán 360° | ✅ | ✅ | 👁 | — |
| A4 Kế hoạch tuần | 👁 | 👁 cả phòng, mở sẵn phân hiệu được giao | 👁 | — |
| A30 Thị trường | ✅ | — (chỉ phần Sản phẩm, A18) | 👁 | — |
| A32 Phân công khu vực | ✅ | ✏️ cả phòng | — | — |
| A10–A13 Danh mục, người dùng, trường tùy biến, cấu hình | ✅ | ✅ (trừ tài khoản Admin) | 👁 danh mục | — |
| A17 Thông báo, A18 Sản phẩm | ✅ | ✅ | 👁 | — |
| A19 Xác minh điểm bán | ✅ | ✅ | — | — |
| A20, A21 Kiểm tra hồ sơ, yêu cầu bổ sung | ✅ | 👁 | ✅ | — |
| A6 Kiểm tra phiếu nhận, A7 Điều chỉnh tồn | ✅ | 👁 | ✅ | — |
| A28 Báo cáo theo mẫu giấy | ✅ | ✅ cả phòng | ✅ | — |
| A29 Lưu trữ | ✅ | 👁 cả phòng | ✅ | 👁 (của mình, mục "Tôi") |
| A22 Đối chiếu tháng, A15, A16 Chốt sổ | ✅ (+ mở sổ) | 👁 | ✅ | — |
| A3 Phiếu đơn | ✅ | 👁 | ✏️ sửa sau chốt ngày có lý do | — |
| A8 Tồn kho, A9 Báo cáo | ✅ | 👁 | 👁 | — |
| A14 Nhật ký | ✅ | — (cấp được, BR-213) | — (cấp được) | — |

## D. Bổ sung 2026-12-14
- **Bản đồ** (A2, A26, A19, Điều hành): bản đồ thật Leaflet — nền dịu / tối / đường phố OSM / ảnh vệ tinh, nhãn có đường dẫn, khung ngắm, thanh tua ở Điều hành và Trực tiếp (design-system.md 6h), thước tỷ lệ, gom cụm điểm khi nhiều, bay tới khi đi sâu. Mất mạng → hình giản lược.
- **F3c** chụp check-in: thanh **nhận diện cửa hàng** ("Cửa hàng Minh Thu · khớp ảnh 94% · cách 35 m"); không khớp → hỏi "Có phải…?" (BR-163, giai đoạn 2).
- **A19** xác minh điểm mới: gợi ý "mặt tiền giống 93% với điểm đã có" + nút Gộp (người quyết định là Giám sát).
- **A29** Lưu trữ: cây kỳ chỉ mở năm/quý hiện tại, tuần chỉ hiện khi chọn tháng; bảng chuyên viên tìm kiếm + lọc nhanh + phân trang 5–25 dòng; **Kho gói có khóa** (Mở / Đổi mật khẩu, mã kiểm nguyên vẹn, người niêm phong) và hộp thoại **Niêm phong kỳ này** (mật khẩu ≥ 10 ký tự, đo độ mạnh, cảnh báo không khôi phục được).

## E. Bổ sung 2026-12-14 (lần 2)
- **Phiên tháng** (văn phòng, cả 3 vai trò; Trưởng phòng sửa được): vòng đời 4 bước, chỉ số phiên, hướng xử lý + tiến độ, "Vừa nhận hàng" trực tiếp, bảng hàng theo chuyên viên (tồn đầu · nhận · bán · trên tay · đủ bán · đã xem đầu tháng), các phiên trước; nút **Chuẩn bị phiên mới** mở trình 4 bước (Nhìn lại · Hướng xử lý · Tham khảo · Phát hành). Bước Tham khảo ghi rõ "Chỉ để tham khảo, không giao xuống" (BR-114, đổi 2026-12-17). Mở từ **thanh phiên** trên cùng mọi màn văn phòng.
- **F0 Đầu tháng** (điện thoại): tồn chuyển sang, hướng xử lý của phòng, so với tháng trước. Không chặn lập phiếu (BR-175).
- **A2 Bản đồ điểm bán (Giám sát)** làm lại: bộ lọc có số đếm (tình trạng, loại, chuyên viên, lớp hiện thêm), gom cụm khi nhìn xa, vùng phụ trách tô màu theo chuyên viên, vị trí chuyên viên, danh sách "trong khung" xếp theo cần ghé gấp (phân trang), tab Tổng hợp, chi tiết điểm + nút Mở hồ sơ / Giao ghé / Gọi.
- "Sức khỏe" đổi thành **Độ ổn định mua hàng**, hồ sơ điểm bán tách 5 thành phần điểm.

## F. Bổ sung 2026-12-14 (lần 3)
- **Phiên tháng** đi sâu như Lưu trữ: cây **Năm → Quý → Tháng → Tuần** bên trái.
  - Năm/Quý: sản lượng, so cùng kỳ, hướng xử lý đạt, biểu đồ cột từng tháng so cùng kỳ (bấm cột mở phiên), bảng theo quý/phiên.
  - Tháng đang chạy: như mục E; tháng đã chốt: kết quả từng hướng xử lý, tổng kết phiên, gói lưu trữ.
  - Tuần: bảng theo ngày (phiếu đơn, sản lượng, phiếu nhận, trạng thái chốt ngày), trọng tâm tuần.
- **Bản đồ đi sâu (Trưởng phòng)**: bảng chỉ số nổi + nút "Tô theo" (xem design-system §6c); tiêu đề theo cấp: Toàn phòng → Phân hiệu … → Khu vực … → Hành trình ….
- **Bản đồ trực tiếp**: bộ chọn phạm vi mới thay dải chữ phân hiệu.
- **Hồ sơ chuyên viên**: đủ 5 tab — Tổng quan (12 tiêu chí, 6 tháng, điểm mạnh/cần cải thiện), Lịch & hành trình, Địa điểm (khu vực phụ trách), Hàng hóa (trên tay, phiếu nhận), Hồ sơ (chứng từ).
- **Danh mục (Giám sát)**: đủ 6 tab — Phân hiệu, Nhà phân phối, Sản phẩm & giá, Điểm bán, Lý do không bán, Ghi chú nhanh.

## G. Bổ sung 2026-12-14 (lần 4)
- **Bản đồ điểm bán (Giám sát)**: đường dẫn "Lạng Sơn › Khu vực 1 › Xã …" cho biết đang xem ở đâu; hàng 7 ô số tình trạng (bấm để lọc); cây khu vực nổi trên bản đồ; thanh công cụ biểu tượng; danh sách "Trong khung" bên phải giữ nguyên. Bản thử có dữ liệu một huyện (4 xã, 4 chuyên viên); huyện khác hiện số liệu tổng.
- **Phiên tháng**: bỏ dòng giải thích dưới từng hướng xử lý, các bước chỉ ghi ngày.

## H. Bổ sung 2026-12-15: chuỗi hàng, bỏ chỉ tiêu
| Mã | Màn hình | Nội dung |
|---|---|---|
| A34 | **Nhà phân phối** (Giám sát) | Danh sách theo tỉnh: trạng thái (Đang đăng ký, Đang hoạt động, Tạm ngừng, Đã ngừng), giấy phép và hạn, tồn tại nhà phân phối, tỷ trọng phòng, cờ. Nút **Đăng ký nhà phân phối mới**: 3 bước (thông tin, giấy tờ, vị trí) → Đang đăng ký → Duyệt (BR-187) |
| A35 | **Ghi số nhà phân phối** (Giám sát) | 2 việc: **Công ty xuất** (ngày, số phiếu, sản phẩm × bao; nhập nhiều từ Excel, BR-188) và **Nhà phân phối báo bán ra** (kỳ từ ngày đến ngày, sản phẩm × bao, BR-189). Bên phải: kỳ này nhập, bán ra, tồn, phần bán cho chuyên viên phòng, cờ lệch (BR-190) |
| A36 | **Chuỗi hàng** (Trưởng phòng, mở đầu menu Hàng hóa) | Bốn tầng **Công ty xuất → Nhà phân phối bán ra → Chuyên viên nhập → Chuyên viên bán**, có thanh hàng đọng giữa các tầng; lọc tỉnh, sản phẩm, khoảng ngày. Bảng từng nhà phân phối: nhập, bán ra, tồn, ngày đủ bán, tỷ trọng phòng, cờ; xu hướng 12 tuần. Nút **Xem từng phiếu** sang A40 |
| A37 | **Báo cáo tùy chọn** (Trưởng phòng, Giám sát, Tổng hợp) | Chọn từ ngày nào đến ngày nào (nút nhanh), nhóm theo, cột; xem trước; **Xuất Excel**; lưu mẫu (BR-192) |
| A38 | **Số liệu ngày** (Trưởng phòng, Tổng hợp; Giám sát theo phân hiệu) | Chọn ngày, lọc tỉnh; 5 số trong ngày so với ngày trước cùng giờ; dòng thời gian từng chuyên viên (bán, không bán, nhập ở nhà phân phối, điểm mới), bấm để xem chi tiết và mở hồ sơ; nhập theo nhà phân phối; bán theo giờ (BR-195). `/admin/so-lieu-ngay`, có từ 2026-12-18 |
| A39 | **Phân tích & dẫn chứng** (Trưởng phòng, mở đầu menu Báo cáo) | 4 số chính có đường 12 tháng; các **phát hiện** (Rủi ro, Cơ hội, Xu hướng, Chuỗi hàng) mỗi cái có biểu đồ, bằng chứng, việc nên làm, nút xem chi tiết (BR-197); **độ ưa chuộng**: bảng nhiệt mua thường xuyên theo loại điểm/tỉnh, độ trung thành, khách đổi sản phẩm, mua kèm (BR-196). `/admin/bao-cao/phan-tich`, kỳ Tháng / Quý / Năm, xuất Excel; mỗi người tự ẩn phát hiện không đúng, hiện lại được; có từ 2026-12-18 |
| A40 | **Truy xuất hàng** (Trưởng phòng, Tổng hợp; Giám sát theo phân hiệu, không thấy nút chọn tỉnh khác) | **Đường đi của hàng** ở đầu trang, từ 1/12 đến lúc này: Công ty → Nhà phân phối → Chuyên viên → Điểm bán. Dưới mũi tên là hàng đã đi, ở mỗi nơi là hàng còn lại (BR-222). Lọc tỉnh, nhà phân phối, sản phẩm. Hai kiểu xem: (1) **Vào và ra ở nhà phân phối**: mỗi nhà phân phối một dòng theo ngày, cột lên là công ty xuất, cột xuống là chuyên viên nhập, kèm bán kênh khác và còn trong kho; bấm mở hai sổ cạnh nhau "Công ty xuất cho…" và "Chuyên viên nhập từ…". (2) **Chuyên viên nhập rồi bán cho ai**: dòng thời gian dạng nhánh, màu theo chặng; bấm lần nhập hay lần bán để xem đủ bốn chặng; lọc chuyên viên, khoảng ngày, tìm điểm bán. Xuất Excel theo kiểu đang xem (BR-215) |
| A41 | **Đội ngũ** (Trưởng phòng, mở đầu menu Đội ngũ) | Ô tỉnh, nhãn lọc tình trạng và loại, ô tìm, 6 người nên xem trước, 7 ngày gần nhất bấm được → A23 đúng ngày đó (BR-217) |
| A42 | **Diễn biến** (Trưởng phòng; Giám sát theo phân hiệu) | Mở từ tab hoặc bấm bất kỳ đường lên xuống nào ở Bản đồ đi sâu, Phân tích. Trái: danh sách theo dõi, giảm mạnh, tăng mạnh. Phải: một số lớn của tuần, hai mức so sánh (đầu khoảng, cùng kỳ), biểu đồ (sản lượng, từng sản phẩm, tỷ trọng; 8 tuần đến 1 năm); số của từng tuần và từng sản phẩm **chỉ hiện khi rê chuột hoặc dùng phím mũi tên**. Dưới: cái gì kéo lên kéo xuống, do số điểm hay sức lấy, cơ cấu tỷ trọng, phương án gợi ý thử được trên biểu đồ; Xuất Excel (BR-218). Không đặt quá ba con số cạnh nhau trong một khối; số phụ để trong ô nổi |
| A43 | **Báo cáo theo ngày** (Trưởng phòng, Tổng hợp; Giám sát theo phân hiệu) | Tab cạnh Số liệu ngày. Tuần này, tuần trước, từ đầu tháng; lọc tỉnh. Bảng từng ngày và bảng chuyên viên × ngày, bấm một ô mở đúng ngày đúng người; cách tính từng số; Xuất Excel (BR-195) |
| A26 | **Trình chiếu TV** (đổi 2026-12-15) | Nền sáng, bản đồ lớn có biểu tượng (điểm bán, nhà phân phối, chuyên viên, phân hiệu, hành trình), bật/tắt lớp, vệ tinh, lọc tỉnh; 6 số bấm được; 5 bảng bấm chọn; bấm chuyên viên xem hành trình (BR-198) |

- **F (ảnh):** nơi quen chụp **ảnh hàng vừa giao**, không bán thì không cần ảnh; nơi mới chụp mặt tiền (BR-161, BR-193). Màn **Hàng trên tay** chỉ còn một số tổng to, từng sản phẩm, các lần nhập gần đây ở nhiều nhà phân phối; **Nhập hàng** chọn sẵn nhà phân phối gần nhất theo GPS (BR-194).
- **F2 Hôm nay:** thêm thẻ **"Bạn đang ở gần …"** ở đầu màn (BR-191): một chạm là lập phiếu; gần nhà phân phối thì gợi ý lập phiếu nhận hàng.
- **F0** đổi thành **Đầu tháng**, không chặn (BR-175). **F15** so với tháng trước và cùng kỳ.
- **A25** chỉ còn **Trọng số KPI**. **A22** đổi tên **Kiểm kê & đối chiếu**.

## I. Đã làm ở M5 (2026-12-16)
- **A2 Bản đồ điểm bán** (`/admin/diem-ban`): gom cụm ở máy chủ, lớp nhiệt là ô lưới tự vẽ, thẻ điểm bán (`/admin/diem-ban/the/{id}`) có nút "Mở hồ sơ"; thanh bên bảng tin "Điểm mới" tự hỏi mỗi 60 giây (nhãn Mới, Chưa xác minh); lộ trình ngày ghi "Thứ tự các điểm đã đến, không phải đường đi thật". Chữ nhãn: Mới · Lâu chưa ghé · Ngủ đông · Giấy phép · Chưa xác minh · Chưa có sản phẩm mới · Quay lại.
- **A19** tách ba tab: Chờ xác minh (Xác minh, Gộp hai điểm), Đề xuất sửa (Duyệt, Từ chối, quá 3 ngày tô đỏ), Báo đóng cửa (Xác nhận đóng cửa, Không đóng, bắt buộc ghi chú). Văn phòng không tự đóng cửa điểm (BR-138).
- **A27** danh sách có phễu giai đoạn, hồ sơ có Độ ổn định mua hàng kèm giải thích từng phần, thói quen, dòng thời gian (cả lịch sử giai đoạn), nút Lưu trữ / Khôi phục / Mở lại (bắt buộc lý do).
- **Trang chủ Giám sát** "Việc cần làm hôm nay": điểm có nguy cơ, chờ xác minh, đề xuất sửa, báo đóng cửa, đề xuất lưu trữ, kế hoạch chưa trình, khu vực chưa có người phụ trách chính, thông báo bắt buộc chưa đọc. Không có nhóm "quá tải", không có nút giao việc (BR-219, BR-220).
- **A17, F10, F11, A18** như mục B; theo dõi thông báo liệt kê người chưa đọc kèm số điện thoại, không có nút nhắc.
- **A36 Chuỗi hàng** (`/admin/hang-hoa/chuoi-hang`): quyền xem báo cáo (Trưởng phòng, Tổng hợp cả phòng; Giám sát cả phòng, mở sẵn phân hiệu được giao, BR-51, BR-213). Bốn tầng, phễu, thanh "Hàng đọng ở nhà phân phối · Kênh khác (hoặc lệch … bao) · Hàng trên tay chuyên viên", bảng nhà phân phối (Tỷ trọng phòng, Đủ bán, cờ Số lệch / Hàng đọng / Chưa báo bán ra / Đang đăng ký / Giấy phép sắp hết hạn), biểu đồ 12 tuần ba đường (công ty xuất, chuyên viên nhập, chuyên viên bán; nhà phân phối báo theo kỳ nên không có đường tuần), danh sách "Cần để ý". Báo cáo bán ra nằm một phần trong khoảng ngày không tính, ghi số báo cáo bị loại.
- **A37 Báo cáo tùy chọn** (`/admin/bao-cao/tuy-chon`): nút nhanh Tuần này / Tháng này / Quý này / Năm nay / Cùng kỳ năm trước; xem theo Tỉnh, Khu vực, Chuyên viên, Nhà phân phối, Sản phẩm, Ngày, Tuần, Tháng; cột không áp dụng cho kiểu nhóm hiện "—", không hiện 0; xem trước 200 dòng; Xuất Excel `BaoCaoTuyChon_{từ}_{đến}.xlsx`; Lưu làm mẫu theo tên (trùng tên thì ghi đè). Ngày bắt đầu sau ngày kết thúc: báo lỗi, không xem, không xuất.
- **A40 Truy xuất hàng** (`/admin/hang-hoa/truy-xuat`, quyền truy xuất hàng): Đường đi của hàng (Công ty → Nhà phân phối → Chuyên viên → Điểm bán) dùng đúng số của Chuỗi hàng; hai kiểu xem "Vào và ra ở nhà phân phối" (hai sổ công ty xuất, chuyên viên nhập cạnh nhau) và "Chuyên viên nhập rồi bán cho ai" (dòng thời gian: mở lần nhập thấy bán cho ai, còn bao nhiêu; mở lần bán thấy từ lần nhập nào, kho nào, chuyến công ty xuất gần nhất trước đó); tổng hợp sản phẩm, người bán, tồn đầu kỳ (lần nhập số 0); Xuất Excel từng dòng bán kèm lần nhập. Câu nhắc: "Hàng bán ra được gắn với lần nhập theo cách nhập trước bán trước … Đây là cách tính, không phải theo dõi từng bao." Giám sát không thấy nút chọn tỉnh khác.
