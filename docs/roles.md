# Phân công 4 vai trò

| Vai trò | Mã | Thiết bị | Một câu |
|---|---|---|---|
| **Trưởng phòng** | `Admin` | Desktop | Nhìn toàn cảnh: tình hình các phân hiệu, sản phẩm, luồng hàng nhận – bán – tồn của từng chuyên viên |
| **Chuyên viên kỹ thuật & giám sát** | `Supervisor` | Desktop | Đầu não kỹ thuật: cập nhật mọi thứ mới cho cấp dưới làm theo; nắm điểm bán bằng bản đồ trực quan |
| **Bộ phận tổng hợp** | `Analyst` | Desktop | Hồ sơ, sổ sách, đối chiếu tháng, báo cáo; kiểm tra hình thức còn thiếu gì và yêu cầu bổ sung |
| **Chuyên viên bán hàng** | `Rep` | Điện thoại | Chỉ thực hiện: nhận hàng, đi bán, lập phiếu đơn, chốt ngày |

> **Linh động (BR-213):** phân công dưới đây là **mặc định**. Trưởng phòng bật/tắt từng việc cho từng vai trò, hoặc cấp thêm cho một người cụ thể (ví dụ người làm thay khi đồng nghiệp nghỉ), ở Thiết lập → Phân quyền.

---

## 1. Trưởng phòng (`Admin`)
**Mục tiêu:** mở một màn hình là biết toàn phòng đang thế nào, không phải hỏi ai.

**Việc chính**
- **Bản đồ trực tiếp (A26):** bản đồ lớn thấy ngay chuyên viên nào đang ở đâu (lần cuối dùng app), phiếu đơn và nhận hàng hiện lên tức thì; có chế độ trình chiếu TV.
- **Dashboard tổng quan (A1):**
  - doanh thu, sản lượng theo ngày/tuần/tháng, so với kỳ trước;
  - bảng so sánh các phân hiệu/tỉnh;
  - tình hình từng sản phẩm.
- **Luồng hàng (A5):**
  - mỗi phiếu nhận hàng chuyên viên báo lên hiện ngay trên bảng;
  - trong tuần thấy hàng đã bán đi bao nhiêu và **tồn còn lại của từng chuyên viên**;
  - các con số khớp nhau: Nhận − Bán ± Điều chỉnh = Tồn.
- **KPI & đánh giá (A24):**
  - 12 KPI theo 3 nhóm: Kết quả / Hoạt động / Kỷ luật;
  - mỗi chuyên viên có tổng điểm và xếp loại A–D theo tháng và theo năm;
  - bảng xếp hạng, ma trận chuyên viên × KPI, so sánh phân hiệu;
  - Trưởng phòng **không giao chỉ tiêu**: KPI so với mốc tự tính (cùng kỳ năm trước, BR-114); Trưởng phòng chỉnh trọng số KPI (A25).
- **Hồ sơ chuyên viên (A23):** đi sâu vào từng chuyên viên của phân hiệu:
  - lịch làm việc tháng;
  - **hành trình từng ngày** trên bản đồ (phát lại theo giờ);
  - **công tác tại từng địa điểm** (xã, điểm bán) kèm ảnh;
  - hàng hóa, hồ sơ.
- **Thị trường (A30):** so các năm, quý, tháng, tuần, ngày; mặt hàng nào mạnh ở khu vực nào; dự kiến các kỳ tới (BR-221).
- **Cảnh báo:** tồn thấp (sắp hết hàng), tồn cao (hàng chậm bán), phân hiệu doanh thu giảm, chuyên viên không hoạt động.
- Xem mọi báo cáo, bản đồ, hồ sơ; mở lại sổ tháng đã chốt (ghi lý do).

**Quyền:** toàn quyền, nhưng công việc hằng ngày chủ yếu là **xem và ra quyết định**. Việc kỹ thuật giao cho Supervisor, việc sổ sách giao cho Analyst.

## 2. Chuyên viên kỹ thuật & giám sát (`Supervisor`)
**Mục tiêu:** là đầu não cập nhật "luật chơi" cho cấp dưới; nắm thị trường đến từng điểm bán.

**Việc chính**
- **Hồ sơ điểm bán 360° (A27):** nắm toàn bộ thông tin chuyên viên thu thập được — số điện thoại, địa chỉ, giấy phép, thói quen mua (sản phẩm nào, bao nhiêu, mấy ngày mua một lần, thứ mấy hay mua), giai đoạn vòng đời; theo dõi điểm **có nguy cơ**, **ngủ đông**, **quay lại**.
- **Cập nhật yếu tố mới, cấp dưới tự động làm theo:**
  - sản phẩm, bảng giá, sản phẩm mới;
  - nhà phân phối, địa bàn;
  - lý do không bán, câu ghi chú nhanh, trường tùy biến, cấu hình hệ thống;
  - tài khoản người dùng (trừ tài khoản Trưởng phòng).
- **Thông báo** từ công ty xuống chuyên viên, có xác nhận "Đã hiểu" (A17).
- **Sản phẩm (A18):** sức bán theo thời gian, độ phủ, nơi bán mạnh trong phân hiệu.
- **Bản đồ điểm bán kiểu "quản lý game" (A2):**
  - bản đồ thật (đường phố hoặc vệ tinh);
  - mỗi điểm bán là một biểu tượng có **hạng** (Kim cương / Vàng / Bạc / Đồng) và **nhãn trạng thái** (Mới, Lâu chưa ghé, Ngủ đông, Giấy phép sắp hết hạn…);
  - bấm vào là ra thẻ thông tin;
  - bảng tin **"Điểm mới"** từ các đơn vị nhỏ cập nhật liên tục.
- **Xác minh điểm bán mới và đề xuất sửa thông tin** (A19): kiểm tra ảnh, vị trí, gộp điểm trùng.
- **Xem kế hoạch tuần** chuyên viên trình lên (A4). **Không duyệt, không nhận xét**; cần trao đổi thì gọi điện (BR-220). Kế hoạch được phép thay đổi trong tuần vì yếu tố thời tiết, đường sá…

**Phạm vi:** xem cả phòng (BR-51, đổi 2026-12-17). Phân hiệu được giao là bộ lọc chọn sẵn trên các màn có lọc phân hiệu, đổi sang "Tất cả phân hiệu" hay phân hiệu khác được. Quản lý tài khoản vẫn chỉ trong phân hiệu được giao; không giao phân hiệu nào thì quản lý cả phòng.

## 3. Bộ phận tổng hợp (`Analyst`)
**Mục tiêu:** hồ sơ đủ, sổ khớp, báo cáo đúng hạn.

**Việc chính**
- **Kiểm tra hình thức tự động (A20):** hệ thống liệt kê chỗ còn thiếu theo từng đơn vị và chuyên viên, ví dụ:
  - phiếu thiếu ảnh;
  - phiếu nhận hàng chưa kiểm tra;
  - ngày chưa chốt hoặc chưa ký;
  - điểm bán thiếu SĐT hoặc giấy phép;
  - chưa kiểm kê cuối tháng.
- **Yêu cầu bổ sung:** gửi cho chuyên viên, có hạn xử lý. Theo dõi đến khi đủ.
- **Kiểm tra phiếu nhận hàng:** đối chiếu với ảnh chứng từ của nhà phân phối, đánh dấu Đạt hoặc Cần bổ sung.
- **Đối chiếu tháng từng chuyên viên (A22):**
  - tồn đầu kỳ + nhận − bán ± điều chỉnh = tồn sổ sách, so với tồn kiểm kê thực tế;
  - có chênh lệch thì yêu cầu giải trình và lập phiếu điều chỉnh;
  - chuyên viên ký xác nhận, rồi Analyst duyệt.
- **Báo cáo tổng hợp tháng** và **chốt sổ** (A16).
- Sửa số liệu sau khi chuyên viên đã chốt ngày (bắt buộc ghi lý do, có nhật ký), khi tháng chưa chốt sổ.

**Quyền:** xem toàn bộ. Chỉ được ghi vào: kiểm tra, yêu cầu bổ sung, điều chỉnh tồn, đối chiếu tháng, sửa có lý do, chốt sổ. Không sửa danh mục và cấu hình.

## 4. Chuyên viên bán hàng (`Rep`)
**Mục tiêu:** chỉ lo bán hàng; mọi thứ khác hệ thống tự làm.

**Việc chính (đều trên điện thoại, chạm để chọn)**
- **Phiếu nhận hàng:** mỗi lần lấy hàng, đi lần lượt 3 bước: nhà phân phối và kho → chụp phiếu xuất → loại và số bao (BR-22).
- **Hôm nay:** danh sách điểm bán theo kế hoạch, lập **phiếu đơn** tại mỗi điểm bán.
- **Chốt ngày** và ký tay.
- **Kế hoạch tuần:** tự lập rồi trình lên; sửa được các ngày chưa tới.
- **Đọc thông báo**, xem thông tin sản phẩm mới.
- **Việc cần bổ sung** do bộ phận tổng hợp yêu cầu.
- **Kiểm kê cuối tháng** (số liệu điền sẵn, chỉ sửa chỗ lệch) và **ký đối chiếu tháng**.
- **Kết quả của tôi:** xem doanh thu, sản lượng so với tháng trước và cùng kỳ (không xem điểm KPI hay xếp hạng).

**Không được:** sửa giá, sửa danh mục, xem dữ liệu người khác, sửa phiếu sau khi chốt ngày (trừ khi đang làm yêu cầu bổ sung).

## Bổ sung 2026-12-15
- **Kỹ thuật & Giám sát** nắm **nhà phân phối**: hồ sơ và đăng ký mới (BR-187), ghi số công ty xuất (BR-188) và số nhà phân phối báo bán ra (BR-189), theo dõi tồn và cờ lệch (BR-190).
- **Trưởng phòng** đọc **Chuỗi hàng** (A36): công ty xuất → nhà phân phối bán ra → chuyên viên nhập → chuyên viên bán. Không giao chỉ tiêu.
- **Chuyên viên** tự bỏ tiền nhập hàng ở nhà phân phối vào thời điểm không cố định, đi chào hàng, báo số mỗi lần. Hàng còn cuối tháng chuyển sang tháng sau. Chỉ thấy tỉnh được phân công và số của mình (BR-216).
- **Số liệu ngày** và **Báo cáo theo ngày** có ở mọi vai trò văn phòng theo phạm vi, chuyên viên xem từng ngày của mình trên điện thoại; phần mềm không giao việc cho từng chuyên viên (BR-219); Tổng hợp không thấy vị trí (BR-195). **Truy xuất hàng** cho ba vai trò văn phòng (BR-215).
- **Giám sát** xuất Excel kế hoạch tuần cả tỉnh hoặc từng người (BR-15). **Trưởng phòng** xem đội ngũ theo tỉnh, theo tình trạng, bấm từng ngày (BR-217).
