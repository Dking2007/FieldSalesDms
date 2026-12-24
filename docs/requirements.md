# Yêu cầu

**Khách hàng:** Công ty ABC — Phòng Thị trường (dự án do phòng tự triển khai, ngân sách thấp)
**Mục tiêu:** Thay sổ sách giấy của chuyên viên bán hàng bằng phần mềm web; phòng nắm được doanh số, tồn kho, lộ trình theo thời gian thực.

## Hiện trạng
- ~30 chuyên viên, tuyển tại chỗ theo tỉnh; mỗi tỉnh là một **phân hiệu**.
- Chuyên viên lấy hàng từ **nhà phân phối** tại tỉnh → mang đi bán cho **điểm bán** (đại lý cấp 2, tạp hóa, cửa hàng) → hằng tháng nhận thêm hàng (refill).
- Làm việc **thứ 2 – thứ 7**. Cuối tuần lập kế hoạch lộ trình tuần sau theo **xã/phường**.
- Hiện ghi sổ từng lượt bán, cuối tháng tổng hợp gửi về phòng.

## Vấn đề cần giải quyết
1. Nhiều sổ sách, tổng hợp thủ công, chậm và sai.
2. Không biết nhân viên đã đến đâu, bán được gì.
3. Kế hoạch tuyến tuần không được quản lý chặt.

## Phạm vi đã chốt
- **Thuần web**, một ứng dụng duy nhất:
  - giao diện **mobile** cho chuyên viên;
  - giao diện **desktop** cho văn phòng.
- **Không** theo dõi GPS liên tục. GPS chỉ lấy tại thời điểm chuyên viên ghi lượt ghé thăm khi đang ở cửa hàng.
- Chuyên viên được **nhập tại chỗ** (khuyến khích, có GPS) hoặc **nhập bù** cuối ngày (bị đánh dấu).
- Máy chủ: nơi đặt và đường kết nối chưa chốt (quyết định 2026-12-16), các cách ở `deploy.md`.

## Người dùng
Chi tiết phân công: **[roles.md](roles.md)**.

| Vai trò | Mã | Thiết bị | Việc chính |
|---|---|---|---|
| Trưởng phòng | `Admin` | Desktop | Dashboard tổng quan các phân hiệu, tỉnh, sản phẩm; luồng hàng nhận – bán – tồn theo từng chuyên viên; cảnh báo |
| Chuyên viên kỹ thuật & giám sát | `Supervisor` | Desktop | Đầu não kỹ thuật: cập nhật sản phẩm, giá, danh mục, cấu hình, thông báo cho cấp dưới; bản đồ điểm bán kiểu "quản lý game"; xác minh điểm bán mới; xem kế hoạch tuần (không duyệt) |
| Bộ phận tổng hợp | `Analyst` | Desktop | Hồ sơ, sổ sách: kiểm tra hình thức, yêu cầu bổ sung, kiểm tra phiếu nhận hàng, đối chiếu tháng, báo cáo tổng hợp, chốt sổ |
| Chuyên viên bán hàng | `Rep` | Điện thoại | Chỉ thực hiện: phiếu nhận hàng, phiếu đơn, chốt ngày, kế hoạch tuần, kiểm kê, làm yêu cầu bổ sung |

**Đặc điểm chuyên viên:** ít rành công nghệ → giao diện cực đơn giản, nút to, ít gõ chữ, hệ thống tự tính mọi thứ. Xem nguyên tắc **Nhập liệu thông minh** (BR-90..99): chạm chọn thay vì gõ, tự điền, nhớ lựa chọn lần trước.

## Yêu cầu chức năng (từ quản lý) → cách đáp ứng
| Yêu cầu gốc | Đáp ứng | Giai đoạn |
|---|---|---|
| Quản lý doanh thu và tồn kho | Chuyên viên báo phiếu nhận hàng (kèm ảnh chứng từ nhà phân phối), phiếu đơn bán hàng; tồn trên tay tự tính; Trưởng phòng xem luồng hàng theo thời gian thực | MVP |
| Chia theo phân hiệu tỉnh | Mọi dữ liệu gắn phân hiệu; phân quyền theo phân hiệu | MVP |
| Sản lượng sản phẩm, tồn kho | Báo cáo sản lượng, tồn theo chuyên viên/phân hiệu | MVP |
| Thứ 2 – thứ 7 | Lịch làm việc, kế hoạch tuần T2–T7 | MVP |
| Tuyến bán hàng, lên kế hoạch theo tuyến | Chuyên viên tự lập kế hoạch tuần theo xã/phường, trình lên (không duyệt), sửa được trong tuần | MVP |
| Khách hàng: tên, địa chỉ, SĐT, từng đơn vị nhỏ | Danh mục điểm bán đến cấp xã/phường, có tọa độ | MVP |
| Thêm chức năng, trường dữ liệu | Trường tùy biến cho Điểm bán, Sản phẩm | MVP |
| Tích hợp GPS | GPS khi ghi lượt ghé thăm tại chỗ | MVP |
| Bản đồ di chuyển | Bản đồ các điểm đã ghé trong ngày, nối theo giờ | MVP |
| Bản đồ nhiệt | Bản đồ điểm bán kiểu "quản lý game" (hạng, nhãn, thẻ thông tin) + bản đồ nhiệt doanh số | MVP |
| Chữ ký số của chuyên viên | Ký tay trên màn hình khi **chốt ngày** | MVP (xem câu hỏi mở) |
| (Bổ sung) Phiếu đơn mỗi lần ra điểm bán: thông tin chủ, SĐT, địa chỉ, ảnh xác nhận | Phiếu đơn điền sẵn, ảnh bắt buộc | MVP |
| (Bổ sung) Hạn chế nhập tay cho người ít rành công nghệ | Nhập liệu thông minh BR-90..99 | MVP |
| (Bổ sung) Giám sát truyền thông tin từ công ty, sản phẩm mới | Thông báo có xác nhận đã đọc, theo dõi sản phẩm mới và độ phủ | MVP |
| (Bổ sung) Trưởng phòng nắm tổng quan, tồn kho theo từng chuyên viên | Dashboard tổng quan + luồng hàng nhận – bán – tồn, cảnh báo tồn | MVP |
| (Bổ sung) Trưởng phòng đánh giá sâu tiến độ, KPI công việc và con người | 12 KPI 3 nhóm, xếp loại A–D theo tháng/năm, bảng xếp hạng | MVP |
| (Bổ sung) Đi sâu vào từng chuyên viên: lịch sử di chuyển, công tác trong tháng, tại từng địa điểm | Hồ sơ chuyên viên: lịch tháng, hành trình ngày (từ các điểm vị trí khi dùng app, không theo dõi nền), theo địa điểm | MVP |
| (Bổ sung) Bộ phận tổng hợp: hồ sơ, đối chiếu tháng, kiểm tra hình thức | Kiểm tra hồ sơ tự động, yêu cầu bổ sung, kiểm kê + đối chiếu tháng, chốt sổ | MVP |
| GPS liên tục, bản đồ nhiệt di chuyển | Ngoài phạm vi — cần app hoặc thiết bị, khi có ngân sách | Sau |

Quy tắc nghiệp vụ chi tiết: [business-rules.md](business-rules.md). Màn hình: [screens.md](screens.md).

## Giả định cho MVP (cần xác nhận với quản lý)
- Giá bán cố định theo bảng giá, không chiết khấu theo đơn.
- Không bán nợ (không quản lý công nợ).
- Một phân hiệu ứng với một tỉnh.
- Hàng trả nhà phân phối hoặc hàng hỏng: chuyên viên báo bằng ghi chú + ảnh, bộ phận tổng hợp lập phiếu điều chỉnh.
- Phiếu nhận hàng do chuyên viên tự báo; không đối soát tự động với số liệu của nhà phân phối (bộ phận tổng hợp đối chiếu bằng ảnh chứng từ).

## Câu hỏi mở
- [ ] **AI tự chủ** (market-intelligence.md §7, roadmap M9): có làm không? Nếu làm: cài Ollama + mô hình ngôn ngữ mở trên máy chủ công ty, thêm gói OnnxRuntime, cấu hình máy chủ (CPU 32 GB RAM hoặc thêm GPU 12–16 GB). Đã lưu phương án, chưa quyết.
- [x] (Đã chọn ký tay) "Chữ ký số": ký tay trên màn hình là đủ, hay cần chữ ký số pháp lý (SmartCA, MySign)?
- [ ] Các giả định MVP ở trên có đúng không?
- [ ] Báo cáo tổng hợp và đối chiếu tháng gửi lên cấp nào, theo mẫu nào?
- [ ] Bộ 12 KPI và trọng số mặc định có phù hợp không? Công ty có sẵn tiêu chí đánh giá nhân viên thị trường không? (Đã rõ 2026-12-15: **không giao chỉ tiêu**, BR-114.) Chỉ tiêu doanh thu, sản lượng giao theo tháng hay theo quý?
- [ ] Có cần đối soát với số liệu xuất hàng của nhà phân phối không (nhà phân phối có gửi bảng kê hằng tháng)?
- [ ] Chuyên viên có tự trả hàng cho nhà phân phối không? Nếu nhiều thì nên có phiếu trả hàng riêng.
- [x] Mẫu báo cáo tháng hiện tại: đã có 2 mẫu giấy (ảnh), phân tích ở `paper-reports.md`. Vẫn xin file Excel gốc nếu có, bỏ vào `data/samples/`.
- [ ] **Trưởng tuyến** là chức danh riêng hay là Giám sát phân hiệu? Có ký trên phần mềm không?
- [ ] Nhà phân phối ký, đóng dấu xác nhận sản lượng bán hằng tháng: có bắt buộc bản có dấu để chốt sổ không (`RequireSignedMonthlyReport`)?
- [ ] Vì sao cột "Thành tiền" trên mẫu giấy bỏ trống: chuyên viên không cần biết giá?
- [ ] Danh sách sản phẩm, quy cách (bao/cây/thùng), bảng giá.
- [ ] Danh sách phân hiệu, nhà phân phối, chuyên viên, điểm bán hiện có (nếu có Excel thì import).
