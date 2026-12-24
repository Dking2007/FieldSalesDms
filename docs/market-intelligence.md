# Am hiểu thị trường: so các kỳ, dự báo, phân khúc

**Mục tiêu:** Phòng Thị trường trả lời được 3 câu hỏi dựa trên số liệu, không cảm tính:
1. Thị trường **đang** thế nào? (xu hướng)
2. Thị trường **sẽ** thế nào? (dự báo)
3. **Vì sao** như vậy? (nguyên nhân)

Phần mềm **không trả lời "nên làm gì"**: đó là việc của người, trao đổi qua điện thoại và họp (BR-220).

**Nguyên tắc:**
- Mọi thuật toán viết bằng **C# thuần** trong `Services/Insights/`, không thêm thư viện học máy.
- Mỗi con số dự báo đều kèm **khoảng tin cậy** và **độ chính xác quá khứ**.
- **Giới hạn:** phần mềm **không bao giờ đề xuất khuyến mại hay quảng cáo cho người tiêu dùng**; chỉ đưa số liệu và dẫn chứng.

## 1. Dữ liệu đầu vào
| Nguồn | Dùng cho |
|---|---|
| Dòng đơn (điểm bán × sản phẩm × ngày × số lượng × giá) | Mọi phân tích sản lượng |
| Lượt ghé không bán + lý do, ghi chú nhanh (đối thủ, chê giá, hết tiền…) | Nguyên nhân, áp lực cạnh tranh |
| Thuộc tính điểm bán (loại, hạng, giai đoạn, vị trí, khu vực) | Phân khúc, cơ hội |
| Phản hồi sản phẩm mới | Đường chấp nhận sản phẩm |
| Lịch âm (Tết, rằm, mùa vụ) | Mùa vụ |
| Số liệu sổ cũ khi nhập (`LegacyMonthlySale`) | Nền mùa vụ năm trước khi phần mềm chưa đủ 1 năm |

Bảng tổng hợp sẵn **`SalesCube`** (job 02:15 hằng đêm): sản lượng theo `tuần × khu vực × sản phẩm × loại điểm bán`. Mọi màn phân tích đọc bảng này nên rất nhanh, không quét lại dữ liệu gốc.

## 2. Các phân tích
### 2.1 Xu hướng (`TrendService`)
- Sản lượng theo tuần, đường trung bình 4 tuần; so với cùng kỳ năm trước (theo **tuần âm lịch** quanh Tết để Tết các năm khớp nhau).
- **Phát hiện đổi chiều:** độ dốc 8 tuần gần nhất đổi dấu và |thay đổi| > 10% → tạo "Điểm chú ý".
- **Đóng góp thay đổi:** tách mức tăng/giảm tổng thành phần của từng khu vực / sản phẩm / loại điểm bán. Ví dụ: "Giảm 6% chủ yếu do Ninh Bình −1.200 bao Sản phẩm A ở đại lý cấp 2".

### 2.2 Dự báo nhu cầu (`ForecastService`)
- **Đơn vị:** sản phẩm × khu vực × tuần, cho 8 tuần tới. Cộng lên phân hiệu và toàn phòng.
- **Mô hình theo lượng dữ liệu có:**
  | Lịch sử | Mô hình |
  |---|---|
  | < 8 tuần | Trung bình 4 tuần |
  | 8–52 tuần | Làm mượt hàm mũ có xu hướng (Holt) |
  | ≥ 52 tuần | Holt-Winters cộng tính, mùa 52 tuần, có hệ số Tết |
- **Khoảng tin cậy 80%:** ± 1,28 × độ lệch chuẩn sai số dự báo quá khứ.
- **Tự kiểm tra:** mỗi tuần so dự báo tuần trước với số thật → chỉ số sai số **MAPE** hiện cạnh biểu đồ ("Dự báo 8 tuần qua lệch trung bình 9%"). MAPE > 30% → gắn nhãn "Dự báo kém tin cậy".
- **Dùng để:**
  - gợi ý lượng hàng chuyên viên nên nhận (hàng trên tay + dự báo 2 tuần);
  - cảnh báo thiếu hàng trước Tết;
  - chuẩn bị hàng ở nhà phân phối sát nhu cầu (không dùng để giao chỉ tiêu).

### 2.3 Phân khúc điểm bán (`SegmentService`)
- **Đặc trưng mỗi điểm** (chuẩn hóa 0–1): sản lượng/tháng, chu kỳ mua, độ đều, số sản phẩm lấy, tỷ trọng sản phẩm mới, tỷ lệ ghé có đơn, loại điểm.
- **K-means**, k = 5, chạy hằng tháng, giữ tâm cụm cũ để tên nhóm ổn định qua các tháng. Tự đặt tên theo đặc trưng nổi bật:
  - "Đại lý lớn, lấy đều";
  - "Tạp hóa nhỏ, lấy thưa";
  - "Điểm ưa sản phẩm mới";
  - "Điểm thất thường";
  - "Điểm mới đang tăng".

### 2.4 Dự đoán điểm bán sắp mất (`ChurnModel`)
- **Nhãn huấn luyện:** điểm đang mua mà 60 ngày sau thành Ngủ đông / Mất.
- **Đặc trưng:**
  - `D/C` (số ngày chưa mua so với chu kỳ);
  - xu hướng số lượng;
  - chuỗi ghé không bán;
  - ghi chú đối thủ;
  - sức khỏe;
  - phân khúc;
  - mật độ điểm cạnh tranh trong 500 m.
- **Mô hình:** hồi quy logistic (tự viết, gradient descent, ~100 dòng C#), huấn luyện lại hằng tháng.
- **Trước khi đủ ~300 ca mất:** dùng điểm sức khỏe theo quy tắc (lifecycle.md §1.4).
- **Đầu ra:** xác suất mất 0–100% kèm **3 lý do lớn nhất** (đóng góp đặc trưng), ví dụ "Trễ 2,4 lần chu kỳ · giảm 35% số lượng · 2 lần ghi chú đối thủ".

### 2.5 Sản phẩm mua kèm (`AffinityService`)
- Với mỗi cặp sản phẩm A, B, tính **lift** = P(cùng lấy A và B) / (P(A) × P(B)) trên các điểm bán trong 90 ngày.
- Lift > 1,3 và hỗ trợ ≥ 20 điểm → gợi ý cho chuyên viên: "Điểm lấy Sản phẩm A thường lấy thêm Sản phẩm B — điểm này chưa có".

### 2.6 Sản phẩm mới có "sống" không (`AdoptionService`)
- **Theo dõi theo ngày kể từ ra mắt:**
  - độ phủ (% điểm đã lấy thử);
  - **tỷ lệ mua lại** (% điểm đã thử mà lấy lần 2);
  - sản lượng/điểm.
- **Dự báo độ phủ ngày 90:** khớp đường cong chữ S (logistic) với số liệu đã có.
- **Đánh giá:**
  - tỷ lệ mua lại < 30% sau 45 ngày → "Khách thử rồi bỏ — xem lại giá/chất lượng";
  - độ phủ thấp mà mua lại cao → "Sản phẩm tốt, cần phủ rộng hơn".
- Từ 2026-12-19 đường cong này hiện ở A18 với mặt hàng có ngày ra mắt. Mẫu số là điểm đang hoạt động, giống độ phủ BR-85.

### 2.6b Đánh giá mặt hàng (`ProductHealthService`, BR-223)
- **Câu hỏi:** mặt hàng nào đang đứng vững, mặt hàng nào nhiều nơi lấy mà không quay lại, điểm nào dễ lấy thêm?
- **Vì sao chọn cách này:** mỗi con số trả lời được "vì sao" bằng phép đếm, chạy trong một lần truy vấn, không cần huấn luyện. Theil–Sen và Mann–Kendall không bị một đơn lớn kéo lệch; Wilson tránh kết luận từ vài điểm.
- **Giới hạn:** khả năng lấy chỉ nói điểm nào *giống* các điểm đã lấy, không nói vì sao chưa lấy. Độ đúng mới đo trên dữ liệu thử; có dữ liệu thật phải xem lại.
- **Tuần Tết không bán:** Holt-Winters coi tuần có hệ số Tết dưới 0,05 là tuần nghỉ, giữ mức tuần trước.

### 2.7 Cơ hội & khoảng trống (`OpportunityService`)
- **Theo từng xã/khu vực:**
  - số điểm đang mua;
  - số điểm tiềm năng / đã mất;
  - sản lượng/điểm so với khu vực tương tự;
  - **tiềm năng ước tính** = số điểm × sản lượng trung bình của phân khúc tương ứng.
- **Khoảng trống** = tiềm năng − thực tế → xếp hạng nơi nên **mở điểm** hoặc **tăng tần suất ghé**.
- **Áp lực cạnh tranh** theo khu vực = (lý do "đối thủ" + "chê giá") / tổng lượt ghé 30 ngày.

## 3. Đề xuất chính sách — ĐÃ BỎ (2026-12-15, BR-220)
Không làm `PolicyAdvisor`, luồng Chấp nhận / Bỏ qua, bản tin tháng.

## 4. Màn hình (Trưởng phòng › **Thị trường**; Giám sát xem phần Sản phẩm cả phòng, mở sẵn phân hiệu được giao, BR-51)
Tab: **Theo thời gian và khu vực** · **Sản phẩm** · **Diễn biến tuần** · **Nhóm điểm bán**. Quy tắc tính: BR-221.

| Câu hỏi | Đọc ở đâu |
|---|---|
| Năm nay so các năm trước ra sao? | Xem theo Nhiều năm, hoặc kiểu Chồng các năm |
| Trong năm, tháng nào lên, tháng nào xuống? | Xem theo Năm, chia thành Quý, Tháng hoặc Tuần; bấm một cột để đi sâu tiếp đến từng ngày |
| Mặt hàng nào phổ biến ở khu vực nào? | Bảng khu vực × mặt hàng: xanh là mạnh hơn mức chung, cam là yếu hơn |
| Sắp tới bán được khoảng bao nhiêu? | Ô Kỳ sau, các cột gạch chéo kèm khoảng lệch |

- **Dữ liệu:** `SalesCube` thêm mức **ngày** (`ngày × khu vực × sản phẩm`); tuần, tháng, quý, năm cộng từ ngày để mọi cấp luôn khớp nhau.
- Chart.js cho cột và đường; bảng số và Excel dùng chung một hàm tính với biểu đồ.

## 5. Lịch chạy
| Giờ | Job | Việc |
|---|---|---|
| 02:15 hằng đêm | `SalesCubeJob` | Tổng hợp bảng `SalesCube` |
| 03:00 thứ Hai | `ForecastJob` | Dự báo 8 tuần, tính MAPE tuần trước |
| 04:00 ngày 1 hằng tháng | `InsightMonthlyJob` | Phân khúc, huấn luyện lại mô hình điểm sắp mất, mua kèm |

## 6. Kiểm thử
- Chuỗi có mùa vụ giả lập → Holt-Winters dự báo đỉnh Tết đúng tuần.
- Backtest MAPE tính đúng.
- K-means ổn định tên nhóm khi dữ liệu đổi ít.
- Logistic trả 3 lý do đúng thứ tự đóng góp.
- Cộng các kỳ con bằng kỳ cha ở mọi cấp (năm, quý, tháng, tuần, ngày), mọi khu vực, mọi mặt hàng; cùng kỳ đúng cả năm nhuận.

## 7. AI tự chủ — ĐỀ XUẤT, CHƯA QUYẾT (lưu 2026-12-14)
> Phương án để tham khảo. Chưa đưa vào phạm vi làm; chờ Trưởng phòng quyết (xem requirements.md › Câu hỏi mở).

**Nguyên tắc đề xuất:** mọi mô hình chạy **trên máy chủ của công ty**, không gửi dữ liệu ra dịch vụ bên ngoài, không phí theo lượt. Ưu tiên tự chủ hơn tối ưu chi phí ban đầu.

| Lớp | Cách làm | Thành phần | Trạng thái |
|---|---|---|---|
| Dự báo, phân khúc, điểm sắp mất | Thuật toán **tự viết bằng C#** (Holt-Winters, k-means, hồi quy logistic — mục 2). **Tự học lại** hằng tháng trên dữ liệu của phòng | Không cần thư viện | Đã có ở mục 2 |
| Gợi ý lượng hàng mỗi điểm, hàng cần nhận đầu phiên | Mở rộng mô hình tự viết: hồi quy theo chu kỳ mua, mùa vụ, xu hướng | Không cần thư viện | Đề xuất |
| Phát hiện bất thường (GPS ảo, dồn số cuối tháng, phiếu trùng) | Quy tắc + điểm lệch chuẩn (z-score) theo chuyên viên | Không cần thư viện | Đề xuất |
| Viết, tóm tắt bằng tiếng Việt | **Mô hình ngôn ngữ mã nguồn mở** cỡ 7–9 tỷ tham số, nén 4-bit, chạy qua **Ollama** trên máy chủ nội bộ; phần mềm gọi qua HTTP nội bộ (không thêm gói NuGet). Chọn mô hình bằng bộ thử tiếng Việt của phòng | Ollama (dịch vụ cài trên máy chủ) | **Chờ duyệt** |
| Nhận diện ảnh cửa hàng | Mô hình ảnh dạng ONNX chạy tại chỗ | `Microsoft.ML.OnnxRuntime` | **Chờ duyệt** |

**Việc giao cho mô hình ngôn ngữ (chạy theo lô ban đêm, không cần nhanh):**
- tóm tắt "Tình hình thị trường" tháng từ ghi chú nhanh, lý do không bán (BR-155);
- gom ghi chú tự do thành nhóm (đối thủ, giá, hết tiền…);
- soạn **nháp** tổng kết phiên và gợi ý hướng xử lý cho phiên mới (BR-172) — Trưởng phòng sửa rồi mới phát hành;
- trả lời câu hỏi bằng lời trên **số đã tổng hợp** ("Vì sao Ninh Bình giảm?"), luôn kèm bảng số gốc.

Không giao cho mô hình ngôn ngữ: tính toán con số, dự báo, quyết định thay người.

**Tự học an toàn (thay mô hình mới):**
1. Hằng tháng huấn luyện bản mới trên dữ liệu đến hết tháng trước.
2. Chạy thử trên 3 tháng gần nhất; chỉ thay bản cũ khi sai số giảm rõ (cấu hình `ModelPromoteMinGain`, mặc định 5%).
3. Lưu mọi phiên bản mô hình, kết quả thử, người duyệt; Trưởng phòng quay về bản cũ được.

**Phần cứng gợi ý cho máy chủ:**
- Chỉ CPU, RAM ≥ 32 GB: đủ cho lô ban đêm (tóm tắt chậm, vài phút mỗi bản).
- Thêm GPU 12–16 GB: đủ cho ô "Hỏi số liệu" trả lời trong vài giây.

**Giới hạn pháp lý:** đầu ra của mô hình ngôn ngữ đi qua bộ lọc từ khóa (khuyến mại, quảng cáo, tặng, giảm giá…) **trước khi** hiện; chặn bằng quy tắc, không tin vào mô hình tự tránh.

**Kiểm thử thêm:** mô hình bị từ chối thay khi kém hơn bản cũ; bộ lọc pháp lý chặn câu chứa từ cấm; khi Ollama không chạy, phần mềm vẫn hoạt động, chỉ ẩn phần tóm tắt.

## Chuỗi hàng (bổ sung 2026-12-15, BR-186..190)
Phân tích thị trường đọc cả 4 tầng chứ không chỉ phần chuyên viên bán:
- **Hàng đọng ở đâu:** công ty xuất − nhà phân phối bán ra = đọng tại nhà phân phối; chuyên viên nhập − chuyên viên bán = đọng trên tay. Tính theo ngày đủ bán.
- **Tỷ trọng phòng tại từng nhà phân phối** = chuyên viên nhập / nhà phân phối bán ra. Tỷ trọng giảm trong khi nhà phân phối vẫn bán đều nghĩa là kênh khác đang chiếm chỗ.
- **Độ trễ chuỗi:** số ngày từ lúc công ty xuất đến khi hàng ra điểm bán (ước tính theo tồn và nhịp bán). Sản phẩm mới đo riêng.
- **Xu hướng** mỗi tầng so cùng kỳ năm trước. Không có chỉ tiêu: mọi so sánh đều với chính mình trong quá khứ (BR-114).
