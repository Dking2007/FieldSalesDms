# Quy tắc nghiệp vụ

Mỗi quy tắc có mã `BR-xx` để tham chiếu trong code và test. Phân công vai trò: [roles.md](roles.md).

## Thời gian
- **BR-01** Tuần làm việc: thứ 2 – thứ 7. Chủ nhật không có kế hoạch.
- **BR-02** Múi giờ nghiệp vụ: `Asia/Ho_Chi_Minh`. Lưu DB theo UTC; "ngày" nghiệp vụ tính theo giờ VN.

## Kế hoạch tuần (không có tuyến cố định, không duyệt)
- **BR-10** Chuyên viên **tự lập** kế hoạch tuần sau. Không có tuyến cố định, vì lộ trình thay đổi theo thời tiết, đường sá, tình hình thị trường.
- **BR-11** Mỗi ngày T2–T7 trong kế hoạch gồm:
  - **xã/phường dự kiến** (bắt buộc ít nhất 1), hoặc đánh dấu cả ngày là "Nhận hàng" hay "Nghỉ";
  - **điểm bán dự kiến** (không bắt buộc).
- **BR-12** Hỗ trợ lập nhanh:
  - nút **"Chép tuần trước"**;
  - khi chọn xã, gợi ý các điểm bán trong xã **lâu chưa ghé nhất** để chạm chọn.
- **BR-13** Bấm **Trình** → `Submitted`. Hạn trình: Chủ nhật 23:59; quá hạn thì đánh dấu `Late`. **Không có bước duyệt.**
- **BR-14** Sau khi trình, chuyên viên **vẫn sửa được các ngày chưa tới**. Mỗi lần sửa lưu thành một phiên bản; Supervisor xem được bản trình ban đầu và bản hiện tại.
- **BR-15** Supervisor và Admin xem kế hoạch, chỉ để tham chiếu: không duyệt, không ghi nhận xét, không chuyển lượt ghé giữa các chuyên viên (BR-220). **Xuất Excel kế hoạch tuần** được cho cả tỉnh (mỗi chuyên viên một dòng, mỗi ngày một cột, tổng lượt, trạng thái trình) hoặc cho một chuyên viên (mỗi ngày một dòng, kèm nơi đi lúc trình nếu đã đổi); file chỉ gồm người trong phạm vi của người xuất (BR-53).
- **BR-16** Phiếu đơn tại xã không có trong kế hoạch của ngày đó → cờ `OffPlan`, chỉ để tham khảo.
- **BR-17** **Tỷ lệ thực hiện kế hoạch** = số ngày có phiếu đơn tại ít nhất một xã đã lên kế hoạch / số ngày làm việc trong kế hoạch. Chỉ để tham khảo, không phải chỉ tiêu phạt.

## Nhận hàng & tồn kho
- **BR-20** Mỗi chuyên viên là một **"kho di động"**. Nguồn hàng là **nhà phân phối** (`Distributor`) tại tỉnh. Chuyên viên **tự bỏ tiền** nhập hàng, vào thời điểm không cố định; hàng nhập về thuộc chuyên viên. Phần mềm không quản tiền giữa chuyên viên và nhà phân phối, **không giao chỉ tiêu** (BR-114). Chuỗi hàng đầy đủ xem BR-186.
- **BR-21** Tồn trên tay = Σ phiếu nhận hàng − Σ số lượng đã bán + Σ phiếu điều chỉnh. **Luôn tính từ chứng từ**, không lưu số dư riêng.
- **BR-22** **Phiếu nhận hàng do chuyên viên lập trên điện thoại** ngay khi lấy hàng, đi **lần lượt 3 bước, mỗi bước một màn** (đổi 2026-12-15); chưa xong bước trước thì không mở bước sau:
  1. **Nơi lấy hàng**: chọn nhà phân phối trong tỉnh, rồi chọn **kho** của nhà phân phối đó (chỉ có một kho thì chọn sẵn). Đang đứng ở kho nào thì chọn sẵn kho đó (BR-194);
  2. **Chụp ảnh phiếu xuất** hoặc hóa đơn của nhà phân phối (bắt buộc);
  3. **Loại sản phẩm và số bao**: điền sẵn theo phiếu đọc được, chuyên viên kiểm và sửa; số chứng từ không bắt buộc.
  Quay lại đổi nhà phân phối hoặc kho thì phải chụp lại ảnh.
  Lưu xong thì **tồn được cộng ngay**, chuyên viên bán được luôn.
- **BR-23** Phiếu nhận hàng mới **hiện ngay** trên luồng hàng của Trưởng phòng (A5) và trong danh sách chờ kiểm tra của bộ phận tổng hợp.
- **BR-24** Bộ phận tổng hợp kiểm tra phiếu nhận: `Pending` → `Checked` (đạt) hoặc `NeedsSupplement` (tạo yêu cầu bổ sung, BR-71).
- **BR-25** **Không cho bán vượt tồn trên tay** tính tại thời điểm lưu. Báo lỗi rõ ràng: "Chỉ còn X bao <tên SP>".
- **BR-26** Phiếu điều chỉnh tồn (trả nhà phân phối, hàng hỏng, chênh lệch kiểm kê) **do bộ phận tổng hợp lập**, bắt buộc ghi lý do. Chuyên viên báo hàng hỏng hoặc trả hàng bằng ghi chú, kèm ảnh.
- **BR-27** **Cảnh báo tồn** theo chuyên viên × sản phẩm, với bán bình quân/ngày tính trên 28 ngày gần nhất:
  - **tồn thấp:** tồn < bán bình quân/ngày × `LowStockDays` (mặc định 5);
  - **tồn cao:** tồn > bán bình quân/ngày × `OverStockDays` (mặc định 45).
- **BR-28** Chuyên viên sửa được phiếu nhận trước khi chốt ngày. Sau khi chốt, chỉ sửa được qua yêu cầu bổ sung hoặc do bộ phận tổng hợp sửa (BR-41).

## Phiếu đơn (lượt ghé thăm & đơn bán)
- **BR-29** Trên giao diện, mỗi lượt ghé thăm gọi là **Phiếu đơn**; trong code dùng tên `Visit`. Một phiếu đơn gồm:
  - thông tin điểm bán: tên, chủ, SĐT, địa chỉ — **điền sẵn**, chuyên viên chỉ xác nhận;
  - kết quả bán và các dòng hàng;
  - ảnh xác nhận;
  - GPS và giờ (tự động);
  - ghi chú.
- **BR-30** Kết quả phiếu đơn: `Sold` (có dòng hàng) hoặc `NotSold` (bắt buộc chọn lý do).
- **BR-31** Lý do không bán: danh mục do Supervisor quản lý, mặc định gồm Còn hàng, Đóng cửa, Chủ vắng, Chê giá, Dùng hàng đối thủ, Khác (bắt buộc ghi chú).
- **BR-32** **Nhập tại chỗ:**
  - trình duyệt lấy GPS và giờ;
  - tính khoảng cách tới tọa độ điểm bán;
  - quá `CheckInRadiusMeters` (mặc định 200 m) thì **vẫn lưu**, nhưng đánh cờ `FarFromOutlet`.
- **BR-33** Không lấy được GPS → vẫn lưu, cờ `NoGps`.
- **BR-34** **Nhập bù:**
  - chuyên viên tự chọn giờ ghé, không lấy GPS, cờ `Backfilled`;
  - chỉ nhập bù được cho hôm nay và `BackfillMaxDays` ngày trước (mặc định 2), với ngày chưa chốt.
- **BR-35** Đơn giá lấy từ bảng giá **tại thời điểm lưu** và chụp lại vào dòng đơn.
- **BR-36** Nút "Như lần trước": điền sẵn số lượng theo đơn `Sold` gần nhất tại điểm bán đó.
- **BR-37** **Ảnh xác nhận:**
  - bắt buộc khi `RequireVisitPhoto = true` (mặc định); nơi quen chỉ cần ảnh hàng, không bán thì không cần ảnh (BR-161, BR-193);
  - ưu tiên mở thẳng camera sau;
  - nén về cạnh dài 1280 px, JPEG chất lượng khoảng 70%.
- **BR-38** Điểm bán chưa có tọa độ: phiếu đơn tại chỗ đầu tiên có GPS sẽ đề xuất lấy làm tọa độ điểm bán. Chuyên viên xác nhận thì lưu.

## Chốt ngày & chữ ký
- **BR-40** Cuối ngày, chuyên viên bấm **Chốt ngày**:
  - xem tóm tắt: số phiếu đơn, hàng nhận, sản lượng bán, doanh thu, tồn cuối ngày;
  - **ký tay trên màn hình**;
  - xác nhận.
- **BR-41** Sau khi chốt ngày:
  - chuyên viên **không sửa được** chứng từ của ngày đó, trừ phần được yêu cầu bổ sung (BR-71);
  - bộ phận tổng hợp (hoặc Admin) được sửa, **bắt buộc ghi lý do**, có nhật ký, miễn là tháng chưa chốt sổ.
- **BR-42** Ngày làm việc chưa chốt sau 23:59 → đưa vào danh sách kiểm tra hồ sơ (BR-70).

## Phân quyền dữ liệu
- **BR-50** `Rep` chỉ thấy dữ liệu của mình và các điểm bán mình phụ trách.
- **BR-51** `Supervisor` **xem dữ liệu cả phòng** (sửa 2026-12-17). Phân hiệu được giao (`SupervisorBranch`) chỉ là **bộ lọc chọn sẵn**:
  - màn có bộ lọc phân hiệu mở sẵn phân hiệu được giao khi người dùng chưa chọn; luôn chọn được "Tất cả phân hiệu" hoặc bất kỳ phân hiệu nào. Được giao nhiều phân hiệu thì mở sẵn cả phòng. Đã lọc theo một chuyên viên hay một khu vực thì không chọn sẵn phân hiệu;
  - Diễn biến (A42) và Thị trường mở sẵn ở phân hiệu được giao, đi lên "Toàn phòng" được; soạn thông báo mới tích sẵn phân hiệu được giao;
  - việc ghi làm theo quyền từng việc (BR-213) trên cả phòng, **trừ quản lý tài khoản**: Giám sát được giao phân hiệu chỉ tạo, sửa, khóa tài khoản chuyên viên và Giám sát thuộc phân hiệu được giao, không tạo được tài khoản Tổng hợp; không ai ngoài Trưởng phòng tạo hay sửa tài khoản Trưởng phòng (BR-58). Không được giao phân hiệu nào thì quản lý tài khoản cả phòng như trước;
  - không nới quyền: xem hành trình, vị trí vẫn cần `travel.view`, `map.live` (BR-126, BR-213).
- **BR-52** `Admin` thấy và làm được mọi thứ.
- **BR-53** Lọc theo phạm vi phải làm ở **tầng truy vấn** (`ScopeService`), không chỉ ẩn trên giao diện. Từ 2026-12-17 phạm vi chỉ còn giới hạn chuyên viên (BR-50); Giám sát, Trưởng phòng, Tổng hợp xem cả phòng (BR-51, 52, 54). Các chỗ khác ghi "Giám sát theo BR-53" hiểu là cả phòng, mở sẵn phân hiệu được giao.
- **BR-54** `Analyst` **xem toàn bộ**. Chỉ được ghi vào:
  - kiểm tra phiếu (BR-24);
  - yêu cầu bổ sung (BR-71);
  - phiếu điều chỉnh tồn (BR-26);
  - đối chiếu tháng (BR-73);
  - sửa có lý do sau khi chuyên viên đã chốt ngày (BR-41);
  - chốt sổ (BR-75).
  Không sửa danh mục và cấu hình.
- **BR-55** `Rep` chỉ làm nghiệp vụ thực hiện:
  - phiếu nhận hàng, phiếu đơn, chốt ngày;
  - kế hoạch tuần;
  - đọc thông báo;
  - đề xuất điểm bán mới hoặc đề xuất sửa thông tin;
  - làm yêu cầu bổ sung;
  - kiểm kê và ký đối chiếu tháng.
  **Không được:** sửa giá, danh mục, cấu hình; xem dữ liệu người khác.
- **BR-56** Trước khi chốt ngày, Rep được sửa hoặc **hủy** (kèm lý do, xóa mềm) phiếu đơn và phiếu nhận của mình.
- **BR-57** **Điểm bán mới** do Rep tạo: hoạt động ngay, nhưng `IsVerified = false` cho tới khi Supervisor **xác minh** (kiểm tra ảnh, vị trí, gộp nếu trùng). **Đề xuất sửa thông tin** điểm bán: tạo `OutletChangeRequest`, thông tin cũ giữ nguyên cho đến khi Supervisor duyệt.
- **BR-58** `Supervisor` là **đầu não kỹ thuật**, quản lý:
  - sản phẩm, bảng giá, địa bàn;
  - **nhà phân phối**: đăng ký mới, số công ty xuất, số nhà phân phối báo bán ra (BR-187..190);
  - lý do không bán, câu ghi chú nhanh, trường tùy biến, cấu hình;
  - tài khoản người dùng (không tạo hay sửa được tài khoản `Admin`).
  Thay đổi **áp dụng ngay cho mọi người dùng cấp dưới** và được ghi nhật ký.

## Hồ sơ, đối chiếu tháng & chốt sổ (bộ phận tổng hợp)
- **BR-70** **Kiểm tra hình thức tự động:** hệ thống quét và liệt kê "hồ sơ thiếu", nhóm theo phân hiệu → chuyên viên → loại lỗi. Mã C1..C8 **chỉ dùng trong tài liệu/code**; giao diện hiện tên lỗi (glossary.md §3):
  | Mã | Lỗi |
  |---|---|
  | C1 | Phiếu đơn thiếu ảnh xác nhận |
  | C2 | Phiếu đơn `NoGps` hoặc `FarFromOutlet` chưa có giải trình |
  | C3 | Phiếu nhận hàng `Pending` quá 2 ngày, hoặc `NeedsSupplement` |
  | C4 | Ngày làm việc chưa chốt hoặc chưa ký |
  | C5 | Kế hoạch tuần chưa trình |
  | C6 | Điểm bán thiếu SĐT, thiếu tọa độ, chưa xác minh, giấy phép bán lẻ thiếu hoặc sắp hết hạn |
  | C7 | Chưa nộp kiểm kê cuối tháng |
  | C8 | Đối chiếu tháng chưa ký hoặc chưa duyệt |
  | C9 | Chưa có ảnh báo cáo bán hàng tháng có dấu — **chỉ khi** `RequireSignedMonthlyReport` = true (BR-151, thêm ở M7) |

  Cách quét (M7, 2026-12-17): tính thẳng từ chứng từ, không lưu bảng riêng. Đỏ = **thiếu** (chuyên viên phải bổ sung), vàng = **cần xem lại** (việc của Tổng hợp):
  - C1: phiếu cần ảnh theo BR-37/161/193 mà chưa có → thiếu; có ảnh nhưng "Chụp dự phòng", "Ảnh trùng", "Ảnh cũ" → cần xem lại. Phiếu đã hủy không tính;
  - C3: `NeedsSupplement` → thiếu; `Pending` quá 2 ngày → cần xem lại;
  - C4: ngày làm việc = có phiếu đơn, phiếu nhận, hoặc kế hoạch là Đi bán / Nhận hàng; hôm nay chưa tính (BR-42);
  - C5: tuần đã qua hạn trình (Chủ nhật 23:59 trước tuần) mà chưa có kế hoạch đã trình;
  - C6: mỗi điểm bán một dòng, giấy phép coi là sắp hết hạn khi còn ≤ 30 ngày;
  - C7, C8, C9 xét các tháng đã kết thúc; C7, C9 chỉ liệt kê sau hạn nộp kiểm kê (BR-72); nộp kiểm kê trễ thì thôi liệt kê;
  - C8: chờ chuyên viên ký → thiếu; bản nháp hoặc đã ký chờ duyệt → cần xem lại.
- **BR-71** **Yêu cầu bổ sung** (`SupplementRequest`):
  - Analyst tạo từ một dòng hồ sơ thiếu (hoặc tự soạn), gửi cho chuyên viên, có hạn xử lý;
  - chuyên viên thấy trong mục **"Cần bổ sung"** (có huy hiệu ở màn hình Hôm nay) và được phép bổ sung **đúng phần được yêu cầu** (ảnh, chữ ký, ghi chú giải trình, thông tin) **kể cả khi ngày đã chốt**;
  - chuyên viên bấm "Đã bổ sung" → Analyst kiểm tra → đóng yêu cầu, hoặc trả lại;
  - quá hạn thì hiện màu đỏ.

  Chi tiết (M7, 2026-12-17): mỗi chứng từ chỉ một yêu cầu đang mở, gửi hàng loạt thì bỏ qua dòng đã có yêu cầu; hạn mặc định hôm nay + `SupplementDueDays`.
  Phần được bổ sung theo loại hồ sơ: thiếu ảnh, phiếu nhận chưa đạt → **ảnh** (phiếu nhận quay về chờ kiểm tra); sai vị trí → **giải trình**; chưa chốt ngày → **chữ ký**
  (ngày chưa chốt thì chốt bù kèm chữ ký, ghi là chốt muộn); điểm bán thiếu thông tin → **đề xuất sửa** (Giám sát duyệt, BR-57) hoặc ghi chú; loại khác → làm trên màn của phần mềm rồi bấm "Đã bổ sung".
  Bổ sung được khi ngày đã chốt nhưng **không** khi tháng đã chốt sổ (BR-75); nhật ký ghi lý do "Bổ sung theo yêu cầu". Trả lại bắt buộc ghi lý do, hạn mới tính từ hôm trả lại.
- **BR-72** **Kiểm kê cuối tháng** (`StockCount`):
  - chuyên viên nộp từ ngày làm việc cuối tháng đến hết ngày `StockCountDeadlineDay` của tháng sau (mặc định ngày 2);
  - số lượng **điền sẵn bằng tồn sổ sách**, chuyên viên chỉ sửa chỗ lệch;
  - ký tay.

  Chi tiết (M7, 2026-12-17): "ngày làm việc cuối" theo `WorkingWeekdays`; trước ngày mở thì báo "Chưa tới ngày kiểm kê (từ dd/MM)"; sau hạn vẫn nộp được, ghi là nộp trễ.
  Danh sách là sản phẩm còn tồn hoặc có phát sinh trong tháng; tồn sổ sách là hàng trên tay lúc mở form. Lúc nộp tính lại trong khóa theo chuyên viên (BR-200):
  có phiếu mới làm đổi số sổ sách thì không lưu, báo "Số sổ sách vừa đổi do có phiếu mới, kiểm lại các dòng tô vàng.". Mỗi tháng nộp một lần.
- **BR-73** **Đối chiếu tháng** (`MonthlySettlement`; trước gọi "đối chiếu tháng"), mỗi chuyên viên một bản. Chỉ đối chiếu **số bao**: hàng là của chuyên viên nên không có công nợ với công ty; tồn cuối kỳ **chuyển sang tháng sau** (BR-173). Theo từng sản phẩm:
  - tồn đầu kỳ, nhận, bán, điều chỉnh, **tồn sổ sách cuối kỳ**;
  - **tồn kiểm kê**, **chênh lệch**;
  - doanh thu, số phiếu đơn, số phiếu nhận.

  Luồng xử lý:
  1. `Draft`: tự tạo khi có kiểm kê.
  2. Có chênh lệch thì Analyst yêu cầu giải trình rồi lập điều chỉnh.
  3. `WaitingRep`: chuyên viên ký xác nhận → `Signed`.
  4. Analyst duyệt → `Approved`.

  Chi tiết (M7, 2026-12-17):
  - mọi số tính theo **ngày nghiệp vụ** (ngày 1 tháng đến hết ngày cuối tháng), không theo giờ lưu; tồn đầu kỳ = tồn sổ sách trước ngày 1, tồn đầu tháng sau = tồn sổ sách cuối tháng này cộng điều chỉnh theo kiểm kê;
  - kiểm kê nộp sau cuối tháng (đến hạn ngày 2): chênh lệch tính tại lúc kiểm (đếm − sổ lúc kiểm) rồi đặt vào tháng kiểm kê: tồn kiểm kê = tồn sổ sách cuối tháng + chênh lệch; chưa có kiểm kê thì tồn kiểm kê = tồn sổ sách;
  - phiếu điều chỉnh lập từ đối chiếu tháng (lý do "Điều chỉnh theo kiểm kê") ghi **23:59:59 ngày cuối tháng** đó (giờ Việt Nam) dù lập vào tháng sau; hàng trên tay hiện tại và tồn đầu tháng sau đổi theo;
  - chỉ gửi chuyên viên ký khi mọi chênh lệch đã điều chỉnh hết ("Còn chênh lệch chưa điều chỉnh.") và có giải trình nếu từng có chênh lệch ("Cần giải trình chênh lệch."); giải trình do chuyên viên ghi trên màn kiểm kê hoặc Tổng hợp ghi lại sau khi gọi điện (BR-220);
  - chứng từ của tháng đổi sau khi gửi ký: bản đối chiếu về `Draft`, bỏ chữ ký, nhật ký ghi "Số liệu thay đổi sau khi gửi ký"; đổi sau khi duyệt thì bản duyệt được đánh dấu "số đã đổi" và chặn chốt sổ (BR-75);
  - đối chiếu tháng trước chưa duyệt thì tồn đầu kỳ ghi "tạm" (BR-173).
- **BR-74** **Báo cáo tổng hợp tháng:** gom số liệu từ các phân hiệu:
  - chuỗi hàng: công ty xuất, nhà phân phối bán ra, chuyên viên nhập, chuyên viên bán (BR-186);
  - doanh thu, sản lượng theo sản phẩm;
  - nhập – xuất – tồn theo chuyên viên và phân hiệu;
  - số phiếu đơn, số điểm bán phát sinh đơn, độ phủ sản phẩm mới;
  - tỷ lệ nhập tại chỗ, tỷ lệ thực hiện kế hoạch.
  Có dòng tổng toàn phòng, xuất Excel theo mẫu.
- **BR-75** **Chốt sổ tháng** (toàn phòng):
  - chỉ chốt được khi mọi đối chiếu tháng đã `Approved`; muốn chốt khi chưa đủ thì phải ghi lý do;
  - khi chốt, lưu **ảnh chụp số liệu** báo cáo tổng hợp và file Excel;
  - sau khi chốt, mọi chứng từ trong tháng bị khóa với **mọi vai trò**.
  - Chi tiết (M7, 2026-12-17): chỉ chốt được tháng đã kết thúc (theo ngày nghiệp vụ). "Mọi đối chiếu tháng" = mọi chuyên viên có kiểm kê, có chuyển động hàng (nhận, bán, điều chỉnh) trong tháng hoặc đã có bản đối chiếu; người cả tháng không cầm hàng thì không cần. Đối chiếu đã duyệt mà số liệu đổi sau đó (mã băm khác) thì **chặn** chốt, kể cả khi có lý do, cho đến khi duyệt lại. Ảnh chụp số liệu (`MonthClose.Snapshot`, `SchemaVersion = 1`) gồm báo cáo tổng hợp, từng chuyên viên, từng ngày, cờ dồn cuối tháng; file `reports/TongHop_{yyyy-MM}_v{Version}.xlsx`. Việc kèm theo (chốt KPI BR-116, …) chạy trong cùng giao dịch, lỗi thì hủy cả lần chốt.
- **BR-76** **Mở sổ:** chỉ `Admin`, bắt buộc ghi lý do, có nhật ký. Chốt lại thì tạo ảnh chụp số liệu mới.

## Thông báo & sản phẩm mới
- **BR-80** **Thông báo** do Supervisor hoặc Admin soạn:
  - tiêu đề, nội dung, ảnh hoặc tệp đính kèm;
  - loại: `CompanyNews`, `NewProduct`, `PriceChange`, `Urgent`;
  - đối tượng: các phân hiệu được chọn (để trống = toàn phòng). Supervisor gửi được cho mọi phân hiệu, màn soạn tích sẵn phân hiệu được giao (BR-51);
  - thời hạn hiển thị.
- **BR-81** Thông báo **bắt buộc xác nhận**: Rep mở app thấy thông báo toàn màn hình, phải bấm **"Đã hiểu"** mới vào được màn hình Hôm nay.
- **BR-82** Ghi lại ai đã xem, ai đã xác nhận, lúc nào. Supervisor xem danh sách người **chưa đọc** để nhắc.
- **BR-83** Bảng giá thay đổi → tự tạo bản nháp thông báo loại `PriceChange`.
- **BR-84** **Sản phẩm mới:**
  - có `LaunchDate`, ảnh, mô tả, **điểm nổi bật khi chào hàng**;
  - trong `NewProductDays` ngày (mặc định 90): nhãn **MỚI**, đứng đầu danh sách trong phiếu đơn;
  - kích hoạt sản phẩm mới → tự tạo bản nháp thông báo `NewProduct`.
- **BR-85** **Độ phủ sản phẩm mới** = số điểm bán `Active` đã mua ít nhất 1 lần kể từ `LaunchDate` / tổng số điểm bán `Active`. Tính theo phân hiệu và chuyên viên. **Chỉ hiện con số và danh sách điểm chưa có**, không có mục đặt "mức phủ mong muốn" (bỏ 2026-12-15: nhìn số và bản đồ là biết chỗ nào còn trống).
- **BR-86** **Phản hồi thị trường:** với sản phẩm mới mà điểm bán không mua, chuyên viên chạm chọn 1 phản hồi: Quan tâm, chưa lấy / Chê giá / Chưa biết sản phẩm / Không có nhu cầu. Không bắt buộc.

## Nhập liệu thông minh (cho người ít rành công nghệ)
Nguyên tắc: **chạm để chọn thay vì gõ**; cái gì hệ thống đã biết thì tự điền; nhớ lựa chọn lần trước.
- **BR-90** **Tự điền mọi thứ đã biết:** thông tin điểm bán, ngày giờ, GPS, chuyên viên, phân hiệu, đơn giá, nhà phân phối lần trước. Ô đã điền sẵn hiện dạng chữ, có nút "Sửa" nhỏ.
- **BR-91** **Chọn điểm bán:**
  - mặc định là điểm bán trong kế hoạch hôm nay, rồi các điểm thuộc xã đã lên kế hoạch;
  - ngoài danh sách đó thì hiện các điểm bán **gần vị trí hiện tại nhất** (trong `NearbyOutletRadiusMeters`, tối đa 10 điểm);
  - không thấy mới tìm kiếm.
- **BR-92** **Tìm kiếm không dấu:** khớp một phần tên điểm bán, tên chủ, SĐT. Dùng cột `SearchText` đã bỏ dấu, viết thường.
- **BR-93** **Thứ tự sản phẩm trong phiếu đơn:**
  1. sản phẩm MỚI;
  2. sản phẩm điểm bán này hay mua;
  3. sản phẩm chuyên viên hay bán;
  4. còn lại.
  Sản phẩm hết tồn hiện mờ.
- **BR-94** **Số lượng:** nút −/+ to, chip chọn nhanh (`QuantityChips`), "Như lần trước". Chỉ gõ số khi thật cần. Áp dụng cho cả phiếu nhận hàng và kiểm kê.
- **BR-95** **Ghi chú:** chip câu ghi chú nhanh cộng 5 ghi chú gần nhất của chính chuyên viên. Vẫn gõ được, hoặc dùng micro của bàn phím.
- **BR-96** **Thêm điểm bán mới:**
  - nhập SĐT trước; nếu trùng thì gợi ý điểm bán đã có;
  - xã/phường mặc định là xã trong kế hoạch hôm nay;
  - loại điểm bán mặc định là loại chọn lần trước;
  - tọa độ lấy từ GPS.
- **BR-97** **Kiểm tra ngay khi nhập:**
  - SĐT 10 số, bắt đầu bằng 0 (`inputmode="tel"`);
  - ô số lượng dùng `inputmode="numeric"`;
  - lỗi hiện ngay dưới ô, bằng câu tiếng Việt dễ hiểu.
- **BR-98** **Ghi nhớ lựa chọn gần nhất** (lưu phía server): xã/phường, loại điểm bán, lý do không bán, nhà phân phối.
- **BR-99** **Mục tiêu dễ dùng** (đo thao tác, không phải chỉ tiêu bán):
  - phiếu đơn lặp lại: **≤ 10 lần chạm, ≤ 60 giây**;
  - phiếu nhận hàng: **≤ 90 giây**, tính cả chụp ảnh.

## Bản đồ & hạng điểm bán (kiểu "quản lý game")
- **BR-100** **Nền bản đồ:** đường phố (OpenStreetMap) và **vệ tinh**, bật/tắt được; nền đường phố có thêm bản dịu màu (mặc định) và bản tối (design-system.md 6h). Lớp vệ tinh cần kiểm tra điều khoản của nhà cung cấp; có thể phải đăng ký key miễn phí.
- **BR-101** **Hạng điểm bán** theo doanh thu 90 ngày, ngưỡng cấu hình trong `OutletTierThresholds`: 💎 Kim cương / 🥇 Vàng / 🥈 Bạc / 🥉 Đồng.
- **BR-102** **Nhãn trạng thái** (một điểm có thể có nhiều nhãn):
  | Nhãn | Điều kiện |
  |---|---|
  | 🆕 Mới | Tạo trong `NewOutletDays` ngày (mặc định 30) |
  | ⏰ Lâu chưa ghé | Không có phiếu đơn trong `StaleOutletDays` ngày (mặc định 30) |
  | 💤 Ngủ đông | Giai đoạn `Dormant` (BR-130): không mua hàng quá `DormantOutletDays` ngày (mặc định 60) |
  | 📄 Giấy phép | Giấy phép bán lẻ thiếu, hoặc hết hạn trong vòng 30 ngày |
  | ❓ Chưa xác minh | `IsVerified = false` |
  | ⭐ Chưa có sản phẩm mới | Chưa mua sản phẩm nào đang trong thời gian MỚI |
- **BR-103** Job chạy hằng đêm `OutletStatsJob` tính lại và lưu vào `Outlet`: hạng, doanh thu 90 ngày, lần ghé gần nhất, lần mua gần nhất. Nhờ vậy bản đồ tải nhanh. Riêng nhãn 🆕 và ❓ tính trực tiếp, không chờ job.
- **BR-104** **Biểu tượng điểm bán:**
  - hình theo loại (đại lý cấp 2 / tạp hóa / cửa hàng);
  - màu theo hạng; nhãn nhỏ góc trên cho trạng thái;
  - tự gom cụm khi thu nhỏ bản đồ.
- **BR-105** **Thẻ điểm bán** (bấm vào biểu tượng):
  - ảnh mặt tiền, hạng, nhãn, chủ, SĐT, chuyên viên phụ trách;
  - doanh thu 90 ngày (biểu đồ nhỏ), lần ghé/mua gần nhất, sản phẩm hay mua;
  - 5 phiếu đơn gần nhất (kèm ảnh).
- **BR-106** **Bảng tin "Điểm mới"** bên cạnh bản đồ: điểm bán mới, phiếu đơn mới, phiếu nhận hàng mới từ các đơn vị. Tự làm mới mỗi 60 giây. Bấm vào thì bản đồ bay tới điểm đó.
- **BR-107** **Lớp phủ:**
  - bản đồ nhiệt doanh số;
  - các điểm ghé trong ngày của một chuyên viên, nối theo giờ;
  - tô màu xã/phường theo độ phủ — **chỉ làm khi có dữ liệu ranh giới xã/phường sau sáp nhập**; chưa có thì dùng bản đồ nhiệt.

## KPI & đánh giá chuyên viên (Trưởng phòng)
- **BR-110** KPI tính **theo tháng cho từng chuyên viên**:
  - KPI phân hiệu = tổng hợp từ các chuyên viên trong phân hiệu;
  - **KPI năm** = trung bình điểm các tháng, có trọng số theo số ngày làm việc;
  - kèm lũy kế doanh thu so với cùng kỳ năm trước.
- **BR-111** **Bộ KPI mặc định.** Trưởng phòng sửa được trọng số, mục tiêu, bật/tắt từng KPI. Mọi KPI đều theo nguyên tắc **càng cao càng tốt**.

  | Mã | Nhóm | KPI | Cách tính | Mục tiêu mặc định | Trọng số |
  |---|---|---|---|---|---|
  | K01 | Kết quả | Doanh thu | Σ doanh thu / mốc so sánh (BR-114) | 100% mốc | 25 |
  | K02 | Kết quả | Sản lượng | Σ số lượng bán / mốc so sánh (BR-114) | 100% mốc | 15 |
  | K03 | Kết quả | Độ phủ sản phẩm mới | BR-85 tính cho chuyên viên | độ phủ trung bình toàn phòng của chính sản phẩm đó (tự tính, không ai nhập) | 10 |
  | K04 | Hoạt động | Phiếu đơn / ngày làm việc | Σ phiếu đơn / số ngày làm việc | 15 | 8 |
  | K05 | Hoạt động | Độ phủ điểm bán phụ trách | % điểm bán phụ trách có ≥ 1 phiếu đơn trong tháng | 90% | 8 |
  | K06 | Hoạt động | Tỷ lệ thành công | phiếu `Sold` / tổng phiếu đơn | 60% | 7 |
  | K07 | Hoạt động | Điểm bán mới có đơn | số điểm bán tạo trong tháng có ≥ 1 đơn | 5 | 7 |
  | K08 | Kỷ luật | Phiếu đúng vị trí | phiếu `OnSite` không có cờ `FarFromOutlet`/`NoGps` / tổng phiếu | 90% | 6 |
  | K09 | Kỷ luật | Chốt ngày đúng hạn | số ngày chốt trước 23:59 / số ngày làm việc | 100% | 4 |
  | K10 | Kỷ luật | Kế hoạch | trung bình của (trình đúng hạn: 0 hoặc 1) và tỷ lệ thực hiện kế hoạch (BR-17) | 90% | 4 |
  | K11 | Kỷ luật | Hồ sơ | yêu cầu bổ sung có hạn trong kỳ được bổ sung không sau ngày hạn (lần bổ sung gần nhất, giờ Việt Nam) / tổng (không có yêu cầu = 100%) | 100% | 3 |
  | K12 | Kỷ luật | Độ chính xác kiểm kê | 1 − Σ\|chênh lệch\| / Σ tồn sổ sách | 99% | 3 |

  K03 khi có nhiều sản phẩm MỚI: lấy trung bình độ phủ của chuyên viên và trung bình độ phủ toàn phòng trên các sản phẩm mà toàn phòng đã có điểm mua; toàn phòng chưa điểm nào mua (hoặc không có sản phẩm MỚI) thì K03 không vào tổng tháng đó, như K12 khi chưa duyệt đối chiếu (bổ sung 2026-12-16, M6).
- **BR-112** **Điểm từng KPI** = min(thực tế / mục tiêu, 1,2) × 100, tức tối đa 120 điểm. **Tổng điểm** = Σ(điểm × trọng số) / Σ trọng số của các KPI đang bật.
- **BR-113** **Xếp loại** theo `KpiGradeThresholds` (mặc định 90 / 75 / 60): **A** ≥ 90, **B** ≥ 75, **C** ≥ 60, **D** < 60.
- **BR-114** **Không giao chỉ tiêu — dùng mốc so sánh tự tính** (đổi 2026-12-15):
  - chuyên viên tự nhập hàng, tự bán, tự báo lại; phòng **không giao** chỉ tiêu doanh thu hay sản lượng;
  - **mốc so sánh** của K01, K02 = số của chính khu vực đó **cùng kỳ năm trước**; khu vực chưa đủ 12 tháng dữ liệu thì dùng **bình quân 3 tháng gần nhất**; chưa đủ 1 tháng thì K01, K02 chưa tính (BR-183);
  - mốc do phần mềm tính, không ai sửa tay. Mốc chỉ để thấy xu hướng, không phải mức phải đạt;
  - KPI khác dùng mục tiêu chung, ghi đè được cho từng chuyên viên.
- **BR-115** **Công bằng:**
  - ngày đánh dấu "Nghỉ" trong kế hoạch không tính vào số ngày làm việc;
  - chuyên viên vào làm hoặc nghỉ việc giữa tháng: mốc K01, K02 tính theo tỷ lệ số ngày làm việc thực tế;
  - K12 chỉ có điểm sau khi đối chiếu tháng được duyệt; trước đó KPI này không tính vào tổng.
- **BR-116** **Thời điểm tính:**
  - `KpiJob` chạy hằng đêm, ra số **tạm tính**;
  - khi tháng chốt sổ, KPI tháng đó được **chốt** (`IsFinal`) và không thay đổi nữa.
- **BR-117** *(bỏ 2026-12-15, BR-220)* Không ghi nhận xét đánh giá chuyên viên trong phần mềm.
- **BR-118** **Quyền xem:**
  - điểm KPI: **mặc định chỉ Admin** (quyền `kpi.view`, BR-213). Trưởng phòng muốn cho Giám sát xem điểm thì bật quyền `kpi.view` cho vai trò hoặc từng người (thay cho cấu hình `SupervisorCanViewKpi` cũ);
  - Rep chỉ xem **doanh thu và sản lượng của chính mình** so với tháng trước và cùng kỳ (F15), không xem điểm hay xếp hạng.

## Lịch sử di chuyển & công tác của chuyên viên
- **BR-120** **Điểm vị trí** (`LocationPing`) được ghi khi:
  - lưu phiếu đơn tại chỗ, lưu phiếu nhận hàng, chốt ngày;
  - mở màn hình Hôm nay (tối đa 1 lần mỗi `LocationPingMinutes` phút, mặc định 15).

  Chỉ ghi trong `WorkHours` (mặc định 06:00–20:00) từ thứ 2 đến thứ 7, và **chỉ khi app đang mở**. Không theo dõi nền.
- **BR-121** **Hành trình một ngày** = các điểm vị trí và phiếu đơn trong ngày, nối theo thời gian. Kèm theo:
  - giờ hoạt động đầu tiên và cuối cùng;
  - số điểm đã đến;
  - **quãng đường ước tính** (tổng khoảng cách đường chim bay; giao diện luôn ghi "ước tính");
  - các **khoảng trống > 2 giờ** không có hoạt động, đánh dấu để xem xét;
  - xã/phường theo kế hoạch so với thực tế.
- **BR-122** **Thời gian tại điểm bán (ước tính)** = từ lúc mở phiếu đơn (`StartedAt`) đến lúc lưu (`VisitedAt`).
- **BR-123** **Phát lại hành trình:** thanh trượt thời gian; bản đồ chạy lần lượt qua từng điểm, hiện giờ và sự kiện tại điểm đó.
- **BR-124** **Theo địa điểm:** chọn một xã/phường hoặc một điểm bán → mọi lần chuyên viên có mặt ở đó trong kỳ: ngày giờ, kết quả, doanh thu, ảnh.
- **BR-125** **Lịch tháng:**
  - mỗi ngày là một ô, màu đậm nhạt theo số phiếu đơn;
  - ký hiệu riêng cho: nghỉ, nhận hàng, chưa chốt, có cờ bất thường;
  - bấm vào ô thì **cả trang theo ngày đó**: giờ hoạt động, quãng đường, phiếu đơn (có bán), đúng kế hoạch, số bao bán và nhập, doanh thu, còn trên tay cuối ngày theo sản phẩm, bản đồ và từng việc theo giờ. Có nút sang ngày trước, ngày sau.
- **BR-126** **Quyền xem:** Admin xem tất cả; Supervisor xem chuyên viên cả phòng khi có quyền (BR-51); Analyst không xem hành trình, trừ khi được cấp riêng có hạn (BR-213). Dữ liệu vị trí lưu `LocationRetentionMonths` tháng (mặc định 24), sau đó chỉ giữ số liệu tổng hợp.

## Vòng đời, hồ sơ điểm bán 360° & bản đồ trực tiếp
Chi tiết trạng thái, ngưỡng, lịch job: [lifecycle.md](lifecycle.md).
- **BR-130** **Giai đoạn điểm bán** `LifecycleStage`: `Prospect`, `New`, `Active`, `AtRisk`, `Dormant`, `Lost`, `Closed`, `Archived`. `OutletStatsJob` tính lại hằng đêm theo lifecycle.md §1.1; `Closed`/`Archived` chỉ đặt tay (Giám sát xác nhận). Mỗi lần đổi giai đoạn ghi `OutletStageHistory`.
- **BR-131** **Ngưỡng nguy cơ** = `min(max(1,5 × C, AtRiskMinDays), AtRiskMaxDays)`, `C` = chu kỳ mua (BR-133).
- **BR-132** Điểm `Dormant`/`Lost` mua lại → về `Active`, nhãn **↺ Quay lại** 30 ngày, ghi nhận cho chuyên viên.
- **BR-133** **Chu kỳ mua** = trung vị khoảng cách 6 lần mua gần nhất (≥ 3 lần mua), nếu không dùng `DefaultOrderCycleDays`. **Ngày dự kiến mua** = lần mua cuối + chu kỳ.
- **BR-134** **Gợi ý ghé** (F2, F7) xếp theo: Có nguy cơ → Đến hạn mua (hôm nay ≥ ngày dự kiến − 2) → đến hạn ghé theo hạng (`VisitFrequencyByTier`) → Mới kích hoạt → Tiềm năng. Không gợi ý `Lost`, `Closed`, `Archived`.
- **BR-135** *(bỏ 2026-12-15, BR-220)* Không kiểm tra sức tải, không cảnh báo quá tải. Kế hoạch tuần chỉ hiện tổng lượt ghé.
- **BR-136** Điểm `Dormant`: phiếu đơn tiếp theo bắt buộc chọn lý do (danh mục `NoSaleReason`).
- **BR-137** Điểm `Prospect` ghé ≥ `ProspectMaxVisits` lần không mua, hoặc quá 90 ngày → đề xuất **Lưu trữ** cho Giám sát.
- **BR-138** **Đóng cửa:** chuyên viên báo từ thẻ điểm bán (ảnh bắt buộc) → Giám sát xác nhận → `Closed`; loại khỏi mẫu số độ phủ (BR-85, K05).
- **BR-139** **Thói quen mua** (`OutletHabit`, job hằng đêm): cơ cấu sản phẩm 90 ngày, số lượng quen, giá trị đơn trung bình, thứ/giờ hay mua, tỷ lệ thành công, xu hướng 90 ngày, phản hồi sản phẩm mới. *(Đổi 2026-12-16: bỏ "điểm 1–5 theo phân vị trong phân hiệu", trùng ý RFM đã bỏ ở BR-141; xếp ưu tiên dùng độ ổn định mua hàng BR-160.)*
- **BR-140** **Hồ sơ điểm bán 360° (A27):** gộp mọi thông tin chuyên viên thu thập: liên hệ (SĐT bấm gọi, SĐT phụ, địa chỉ, vị trí, ảnh mặt tiền, giấy phép), giai đoạn và lịch sử chuyển giai đoạn, thói quen (BR-139), lịch sử phiếu đơn và phản hồi, lịch sử sửa thông tin. Giám sát sửa trực tiếp; mọi sửa ghi `AuditLog`.
- **BR-141** ~~Phân nhóm RFM~~ — **đã bỏ** (2026-12-14), khó hiểu với người dùng; thay bằng **sức khỏe điểm bán** (BR-160) và giai đoạn.
- **BR-142** **Bản đồ trực tiếp (A26):** chỉ hiện **vị trí lần cuối chuyên viên dùng app** (điểm vị trí, phiếu đơn, phiếu nhận gần nhất trong ngày), không phải theo dõi liên tục. Màu theo độ cũ: < 30 phút xanh, 30–120 phút vàng, > 120 phút xám "Im lặng". Bấm vào một người thì hiện **hành trình hôm nay** của người đó theo BR-121: các điểm đã đến đánh số, nối theo thứ tự thời gian, đoạn trên 2 giờ không dùng app vẽ nét đứt. Giao diện phải ghi rõ đây là thứ tự các điểm đã đến, **không phải đường đi thật**.
- **BR-143** Sự kiện trực tiếp: phiếu đơn (có bán / không bán), phiếu nhận, điểm bán mới, chốt ngày, thông báo đã xác nhận. Trình duyệt hỏi máy chủ mỗi `LiveRefreshSeconds` (15 giây) bằng htmx `hx-trigger="every 15s"`, chỉ lấy sự kiện mới hơn mã cuối (không cần thư viện mới). Mỗi sự kiện hiện **thẻ thông báo ngay trên bản đồ, tại điểm bán**: ảnh chụp tại chỗ, kết quả, số bao, khoảng cách tới điểm bán (đúng vị trí hay không). Sự kiện nằm ngoài khung đang xem thì báo ở mép trên, bấm để bay tới.
- **BR-144** Bản đồ trực tiếp có **chế độ trình chiếu** để treo TV văn phòng, làm theo BR-198 (sửa 2026-12-17: không tự luân phiên phân hiệu; người xem tự chọn phân hiệu). Quyền: Admin tất cả; Supervisor cả phòng, mở sẵn phân hiệu được giao (quyền `map.live`, BR-51, BR-213).
- **BR-145** **Sản phẩm** theo vòng đời `Draft` → `New` → `Regular` → `StopReceiving` → `Discontinued` (lifecycle.md §2).
- **BR-146** **Chuyên viên mới** (`NewRepDays`) không vào xếp hạng KPI. Nhận khu vực có sẵn thì dùng mốc của khu vực đó, nhân `NewRepRampPercent` theo tháng làm việc.
- **BR-147** **Nghỉ việc** chỉ khóa được tài khoản khi đủ: đã chốt ngày cuối, đối chiếu tháng đột xuất đã duyệt, tồn = 0, đã bàn giao hết điểm bán.
- **BR-148** **Yêu cầu bổ sung** quá `SupplementDueDays` → `Overdue`; quá thêm 3 ngày → báo Giám sát phân hiệu (job `ComplianceJob` 01:30 đánh dấu; thẻ "Yêu cầu bổ sung quá hạn" trong Việc cần làm của Giám sát).
- **BR-149** **Lưu trữ dữ liệu** theo lifecycle.md §5 (`RetentionJob` hằng tuần).

## Báo cáo theo mẫu giấy & dữ liệu cũ (xem `paper-reports.md`)
- **BR-150** **Xuất 2 mẫu giấy quen thuộc** cho 1 chuyên viên × 1 tháng, số tự điền từ phiếu đơn, xuất Excel (ClosedXML) và bản in:
  - **Báo cáo bán hàng tháng** — mỗi dòng 1 ngày: khu vực, điểm rải, sản lượng từng sản phẩm, cộng, thành tiền; mục "Tình hình thị trường"; ô ký người báo cáo, trưởng tuyến, nhà phân phối;
  - **Danh sách khách hàng tháng** — mỗi dòng 1 điểm bán: phường/xã, tỉnh, điện thoại, số lần chăm sóc, sản lượng từng sản phẩm.
  Cột sản phẩm sinh động (sản phẩm có bán trong tháng, theo `SortOrder`); tên đơn vị trên đầu trang lấy từ cấu hình `CompanyName`.
- **BR-151** **Bản có dấu:** sau khi ký, đóng dấu, chuyên viên hoặc bộ phận tổng hợp chụp và tải ảnh lên (`SignedReport`). Thiếu ảnh này → thêm vào hồ sơ thiếu (BR-70) nếu cấu hình `RequireSignedMonthlyReport` = true.
- **BR-152** **Import điểm bán từ danh sách cũ** (Excel theo cột mẫu 1). Chuẩn hóa số điện thoại: bỏ ký tự không phải số; đổi đầu số 11 số cũ sang đầu số mới (bảng chuyển đổi 2018); chấp nhận máy bàn bắt đầu `02`. Dòng lỗi không chặn cả file mà hiện danh sách lỗi; tên thiếu → cờ "Cần bổ sung tên"; trùng số điện thoại → gợi ý gộp (BR-57).
- **BR-152a** Số liệu sổ cũ khi import (`LegacyMonthlySale`) chỉ dùng làm nền cho thói quen, hạng, chu kỳ khi điểm bán chưa có đủ 3 đơn trên phần mềm; không tính doanh số, KPI, tồn. Bố cục, cách đọc file: excel-templates.md.
- **BR-153** **Khu vực bán hàng** (`SalesArea`): Giám sát nhóm các xã/phường thành khu vực có tên quen thuộc (thường là tên huyện cũ). Kế hoạch tuần, báo cáo ngày và bộ lọc dùng khu vực; một xã/phường thuộc tối đa 1 khu vực trong phân hiệu.
- **BR-154** **Điểm rải** = số điểm bán **có đơn** trong ngày; **lượt ghé** = mọi phiếu đơn (cả không bán). Báo cáo hiện cả hai.
- **BR-155** **Tình hình thị trường** của tháng tự tổng hợp từ ghi chú nhanh và lý do không bán (đếm theo loại), chuyên viên thêm tối đa 3 dòng nhận xét trước khi in.
- **BR-156** **Dồn cuối tháng:** sản lượng 5 ngày làm việc cuối tháng > `MonthEndSpikeRatio` × trung bình ngày của tháng → cờ cho Trưởng phòng (không trừ KPI tự động).

## Thuật toán vòng đời & thói quen (chi tiết: lifecycle.md §1.4)
- **BR-157** **Chu kỳ & độ đều:** `C` = trung vị 6 khoảng cách mua gần nhất (tính ngày làm việc, bỏ ngày nghỉ của chuyên viên); độ đều theo hệ số biến thiên (Đều ≤ 0,35, Thất thường ≤ 0,7, còn lại Ngẫu nhiên). Điểm "Ngẫu nhiên" không có ngày dự kiến mua.
- **BR-158** **Số lượng quen** = trung bình trượt EWMA (α = `HabitEwmaAlpha` 0,4), làm tròn theo quy cách đóng gói; "Như lần trước" điền số này.
- **BR-159** **Tín hiệu đổi thói quen** (`CycleStretch`, `QtyDrop`, `ProductDropped`, `ProductAdded`, `NoSaleStreak`, `CompetitorNote`) theo ngưỡng ở lifecycle.md §1.4; tín hiệu tự đóng khi điều kiện hết đúng.
- **BR-160** **Độ ổn định mua hàng 0–100** (trước gọi "sức khỏe"; code giữ `HealthScore`) (gần đây 40, đều đặn 25, xu hướng 20, tỷ lệ thành công 15, trừ 10/tín hiệu xấu, tối đa 30). Giai đoạn chỉ **xuống** khi điều kiện đúng 2 đêm liên tiếp; **lên** ngay khi có đơn.

## Ảnh check-in chụp trực tiếp
- **BR-161** Ảnh trên phiếu đơn **luôn chụp ngay tại chỗ** bằng camera trong trang (không có nút chọn từ thư viện ảnh). Chụp gì tùy nơi (sửa 2026-12-15, xem BR-193):
  - **nơi quen** (điểm đã lưu, có ảnh mặt tiền đã xác minh, GPS trong `FamiliarPlaceRadiusMeters`): phiếu có bán → **1 ảnh hàng vừa giao**, không chụp cửa hàng; phiếu không bán → **không cần ảnh**, chỉ cần GPS;
  - **nơi mới** hoặc GPS ngoài bán kính nơi quen: chụp **ảnh mặt tiền** như trước (phiếu đầu tiên của điểm mới lấy làm ảnh mặt tiền, BR-96);
  - ảnh chụp qua `getUserMedia` (camera sau) → canvas → JPEG ≤ 1600 px, chất lượng 0,7;
  - in dấu lên ảnh: giờ máy chủ (khi gửi), tọa độ GPS, tên điểm bán, tên chuyên viên;
  - máy chủ kiểm: thời điểm chụp cách lúc lưu ≤ `PhotoMaxAgeMinutes` (10), tọa độ chụp cách điểm bán ≤ `CheckInRadiusMeters`; ảnh trùng mã băm (dHash tính ở trình duyệt) với ảnh cũ ≤ 5 bit khác → cờ "Ảnh trùng";
  - trình duyệt không cho mở camera → dùng `<input capture="environment">` và gắn cờ "Chụp dự phòng" để bộ phận tổng hợp xem (BR-70).

## Nhận diện cửa hàng qua ảnh (giai đoạn 2, cần duyệt thư viện)
> Từ 2026-12-15, nơi quen chụp ảnh hàng thay cho ảnh cửa hàng (BR-161, BR-193). Các bước dưới vẫn dùng cho ảnh mặt tiền ở nơi mới và ảnh chụp ngoài bán kính.
- **BR-162** Mỗi ảnh check-in / ảnh mặt tiền được tính **dấu vân ảnh** (vector đặc trưng 512 số) bằng mô hình nhận dạng ảnh chạy trên máy chủ (đề xuất `Microsoft.ML.OnnxRuntime` + mô hình CLIP/MobileNet dạng ONNX — **phải hỏi trước khi thêm**). Lưu ở `OutletPhotoEmbedding`.
- **BR-163** Dùng dấu vân ảnh để:
  1. **Xác nhận đúng cửa hàng:** so ảnh vừa chụp với ảnh mặt tiền đã xác minh của điểm đó; độ giống < `PhotoMatchMin` (0,75) → cờ "Ảnh không giống cửa hàng" cho Giám sát;
  2. **Gợi ý điểm bán:** khi chuyên viên chụp ở vị trí có nhiều điểm trong 300 m, xếp ứng viên theo `0,6 × độ giống ảnh + 0,4 × độ gần` → "Có phải Cửa hàng Minh Thu?";
  3. **Phát hiện trùng điểm:** điểm mới có ảnh giống ≥ 0,9 một điểm đã có trong 500 m → đề xuất gộp (BR-57);
  4. **Lọc ảnh không phải cửa hàng** (ảnh tối, chụp trần, chụp đất) → yêu cầu chụp lại ngay trên máy.
  Kết quả chỉ là **gợi ý / cờ**, quyết định cuối cùng do Giám sát. Trước khi có thư viện: dùng dHash (BR-161) + GPS.

## Kho lưu trữ có khóa (Tổng hợp)
- **BR-164** Mỗi kỳ đã chốt sổ có thể **niêm phong** thành **gói lưu trữ** (`ArchivePackage`): Excel tổng hợp, báo cáo mẫu giấy có dấu, đối chiếu tháng, danh sách ảnh check-in, nhật ký sửa đổi của kỳ.
  - Gói được mã hóa **AES-256-GCM** (có sẵn trong .NET), khóa sinh từ **mật khẩu do Bộ phận tổng hợp đặt** (PBKDF2-SHA256, 600.000 vòng, salt ngẫu nhiên). Máy chủ **không lưu mật khẩu**.
  - Lưu **mã kiểm SHA-256** của nội dung → phát hiện bị sửa.
- **BR-165** **Quyền:** chỉ Tổng hợp tạo gói, đặt và đổi mật khẩu. Trưởng phòng mở được khi có mật khẩu. Giám sát và chuyên viên không thấy kho.
  - Mỗi lần mở, tải, đổi mật khẩu đều ghi nhật ký.
  - Nhập sai mật khẩu 5 lần → khóa gói 15 phút.
- **BR-166** **Khóa khôi phục:** khi tạo kho lần đầu, phần mềm sinh 1 **khóa khôi phục** (24 ký tự) in ra giấy để Trưởng phòng cất giữ. Quên mật khẩu và mất khóa khôi phục thì **không mở được gói** (cảnh báo rõ khi tạo).
- **BR-167** **Tải ra ngoài:** gói tải về dạng **ZIP mã hóa AES-256**, mở được bằng 7-Zip / WinRAR với mật khẩu (thư viện `SharpZipLib`, duyệt 2026-12-17).
  - Chỉ tải được gói **đang mở** (người tải vừa nhập đúng mật khẩu gói, còn trong 10 phút) và không bị tạm khóa; người tải đặt **mật khẩu riêng cho tệp ZIP** (ít nhất 10 ký tự, nhập hai lần).
  - Nội dung giải mã chỉ nằm trong bộ nhớ; tệp tạm trên đĩa chỉ chứa bản đã mã hóa và bị xóa ngay khi gửi xong. Mỗi lần tải ghi nhật ký.

## Am hiểu thị trường (chi tiết: market-intelligence.md)
- **BR-168** Dự báo luôn kèm khoảng tin cậy và sai số quá khứ (MAPE); MAPE > 30% → nhãn "kém tin cậy".
- **BR-169** Phần mềm **không đưa ra đề xuất chính sách** (đổi 2026-12-15, BR-220). Nội dung trên màn hình không được chứa khuyến mại hay quảng cáo.
- **BR-170** *(bỏ 2026-12-15, BR-220)* Không có luồng Chấp nhận / Bỏ qua đề xuất.

## Phiên tháng (làm việc theo phiên)
- **BR-171** Công việc tổ chức theo **phiên tháng** (`MonthSession`), một phiên cho cả phòng mỗi tháng. Trạng thái: `Preparing` (Chuẩn bị) → `Open` (Đang chạy) → `Closing` (Đối chiếu tháng) → `Closed` (Đã chốt). Mọi phiếu nhận hàng, phiếu đơn, điều chỉnh thuộc phiên theo **ngày nghiệp vụ**; không có cột chọn phiên bằng tay.
- **BR-172** **Chuẩn bị phiên** (Trưởng phòng, trước ngày 1): nhìn lại phiên trước → **hướng xử lý** (tối đa 5 mục, mỗi mục có người lo và cách đo; tự nhập) → xem **dự báo** theo phân hiệu (chỉ để tham khảo, không giao xuống) → **phát hành**. Phiên tự chuyển `Open` lúc 00:00 ngày 1.
- **BR-173** **Tồn đầu phiên** = tồn kiểm kê đã duyệt của phiên trước (BR-72, 73), tự chuyển khi phiên trước chốt sổ. Chưa chốt thì tạm dùng tồn sổ sách, đánh dấu "tạm".
- **BR-174** **Nhận hàng trong phiên**: chuyên viên lập phiếu nhận trên điện thoại (BR-22); phiếu hiện **ngay** trên màn Phiên tháng của Trưởng phòng, Giám sát, Bộ phận tổng hợp (tồn đầu + nhận − bán = trên tay, số ngày đủ bán theo bán bình quân).
- **BR-175** **Đầu tháng** (F0): lần mở app đầu tiên của tháng, chuyên viên thấy tồn chuyển sang và hướng xử lý của phòng. Thẻ này **không chặn** lập phiếu (đổi 2026-12-15, bỏ bước "nhận phiên"). Thông báo bắt buộc xác nhận vẫn theo BR-81.
- **BR-176** Mọi màn văn phòng có **thanh phiên** ở trên cùng: tên phiên, trạng thái, ngày làm việc thứ x/y, sản lượng so với cùng kỳ tại cùng thời điểm.
- **BR-177** **Đóng phiên** = quy trình Cuối tháng (kiểm kê → đối chiếu → báo cáo mẫu giấy → chốt sổ, BR-72..76). Chốt sổ xong: phiên `Closed`, tạo **Tổng kết phiên** (kết quả so cùng kỳ và tháng trước, từng hướng xử lý đạt/không), niêm phong vào Lưu trữ (BR-164).
- **BR-178** Phiên mới có thể ở `Preparing` khi phiên cũ đang `Closing`; phiếu từ ngày 1 thuộc phiên mới dù phiên cũ chưa chốt.

## Phân công khu vực (mỗi chuyên viên một khu vực)
- **BR-179** **Mặc định một – một:** mỗi chuyên viên phụ trách đúng **một khu vực bán hàng** (BR-153), mỗi khu vực có đúng **một người phụ trách chính** (`SalesAreaAssignment`, có ngày hiệu lực). Điểm bán trong khu vực tự gán `AssignedRepId` = người phụ trách khu vực.
- **BR-180** **Mở rộng khi tuyển thêm:** cấu hình `AllowMultiRepPerArea` (mặc định **tắt**). Bật thì khu vực có thêm người phụ trách phụ (người mới, kèm cặp, khu vực quá lớn); chia theo xã hoặc theo danh sách điểm bán. Mỗi điểm bán vẫn có **đúng một** người phụ trách; KPI, báo cáo khu vực cộng theo người phụ trách từng điểm.
- **BR-181** **Tài khoản theo khu vực:** chuyên viên chỉ thấy dữ liệu khu vực đang phụ trách (qua `ScopeService`). Đổi người (nghỉ việc, điều chuyển, tuyển mới) là một thao tác **Bàn giao khu vực**: chọn người nhận, ngày hiệu lực → điểm bán và kế hoạch tuần từ ngày đó chuyển theo; chứng từ cũ giữ tên người cũ; ghi nhật ký (`OutletHandover` hàng loạt, BR-147). Khu vực chưa có người phụ trách → cảnh báo trong Việc cần làm của Giám sát.

## Dữ liệu thật và dữ liệu demo
- **BR-182** **Dữ liệu demo không bao giờ vào hệ thống thật.** Bộ dữ liệu mẫu chỉ chạy ở môi trường phát triển và chạy thử, dùng cơ sở dữ liệu riêng; bản vận hành khởi tạo **trống** (chỉ có vai trò, tài khoản quản trị, cấu hình mặc định, danh mục địa bàn).
- **BR-183** **Chưa đủ dữ liệu thì nói rõ còn thiếu gì, không hiện số đoán.** Mốc: tuần (kế hoạch so thực tế) cần hết 1 tuần; KPI và đối chiếu tháng cần hết 1 tháng; chu kỳ mua cần ≥ 3 lần mua của điểm đó (BR-133); so cùng kỳ và mùa vụ cần ≥ 52 tuần (market-intelligence.md).
- **BR-184** **Nạp dữ liệu ban đầu** theo thứ tự: phân hiệu và khu vực → nhà phân phối → sản phẩm và giá → chuyên viên → điểm bán cũ → tồn đầu (của chuyên viên và tại nhà phân phối). Nhập Excel theo `excel-templates.md` §5: xem trước, sửa, rồi mới ghi.
- **BR-185** **Lập phiếu khi mất mạng:** phiếu và ảnh lưu trong máy (`Pending`), tự gửi khi có mạng, giữ đúng giờ và vị trí lúc lập. Mỗi phiếu có mã sinh từ máy để gửi lại không bị trùng. Còn phiếu chờ gửi thì chưa chốt ngày được. Máy chủ vẫn kiểm tồn khi nhận; không đủ tồn thì giữ phiếu và báo chuyên viên sửa.

## Nhà phân phối & chuỗi hàng (bổ sung 2026-12-15)
- **BR-186** **Chuỗi hàng 3 tầng:** Công ty sản xuất → **nhà phân phối** (đại lý cấp 1 ở tỉnh, là khách hàng của công ty, **không trực thuộc công ty**) → **chuyên viên** (tự bỏ tiền nhập, BR-20) → **điểm bán**. Phòng nắm 4 con số, theo ngày, sản phẩm và tỉnh:
  1. **Công ty xuất cho nhà phân phối**: Giám sát nhập (BR-188);
  2. **Nhà phân phối bán ra**: theo báo cáo của nhà phân phối, Giám sát nhập (BR-189);
  3. **Chuyên viên nhập** từ nhà phân phối: phiếu nhận hàng (BR-22);
  4. **Chuyên viên bán ra**: phiếu đơn trong ngày (BR-29).
- **BR-187** **Sổ nhà phân phối** (Giám sát): hồ sơ gồm tên, tỉnh, địa chỉ, người liên hệ, điện thoại, giấy phép kinh doanh (ảnh, ngày hết hạn) và vị trí trên bản đồ.
  - Trạng thái: `Registering` (Đang đăng ký) → `Active` (Đang hoạt động) → `Suspended` (Tạm ngừng) hoặc `Stopped` (Đã ngừng). Một tỉnh có thể có nhiều nhà phân phối.
  - Nhà phân phối mới muốn đăng ký: Giám sát tạo hồ sơ `Registering`, đủ giấy tờ thì chuyển `Active` và ghi nhật ký (BR-61). Trưởng phòng thấy ngay trên Chuỗi hàng.
  - Chỉ nhà phân phối `Active` mới hiện trong phiếu nhận hàng của chuyên viên.
  - Giấy phép còn dưới 30 ngày thì nhắc Giám sát.
- **BR-188** **Phiếu công ty xuất** (`DistributorShipment`): mỗi lần nhà phân phối lấy hàng từ công ty, thời điểm không cố định. Giám sát nhập ngày xuất, số phiếu xuất của công ty, sản phẩm × số bao và ảnh phiếu (không bắt buộc). Có thể nhập nhiều phiếu một lần từ Excel. Sửa và xóa theo BR-60, 61.
- **BR-189** **Báo cáo bán ra của nhà phân phối** (`DistributorSalesReport`): theo kỳ do nhà phân phối báo (thường là tháng, cho phép từ ngày nào đến ngày nào), theo sản phẩm. Phần bán cho chuyên viên của phòng **tự tính** từ phiếu nhận; phần còn lại là **kênh khác** (người ngoài phòng).
- **BR-190** **Tồn và đối chiếu tại nhà phân phối:**
  - tồn tại nhà phân phối = tồn đầu + công ty xuất − nhà phân phối bán ra (số sổ sách, theo báo cáo của nhà phân phối);
  - **tỷ trọng phòng** = chuyên viên nhập / nhà phân phối bán ra trong cùng kỳ;
  - chuyên viên nhập **nhiều hơn** số nhà phân phối báo bán ra → cờ "Số lệch" cho Giám sát kiểm tra;
  - tồn tại nhà phân phối > `DistributorOverStockDays` × bán bình quân/ngày → cờ "Hàng đọng ở nhà phân phối";
  - nhà phân phối quá `DistributorReportDueDays` ngày sau cuối kỳ chưa có báo cáo bán ra → nhắc Giám sát.
- **BR-191** **Nơi quen** (điện thoại): khi mở Hôm nay hoặc bấm "Lập phiếu", app lấy vị trí **một lần**, không chạy nền (BR-120).
  - Có điểm bán đã lưu trong `FamiliarPlaceRadiusMeters` thì hiện thẻ "Bạn đang ở gần <tên điểm>". Bấm một lần là mở phiếu đơn của điểm đó. Nhiều điểm thì chọn sẵn điểm gần nhất, kèm danh sách "Điểm khác gần đây".
  - Đang ở trong một khu vực bán hàng đã lưu (BR-153) thì hiện tên khu vực ở đầu màn.
  - Không có điểm nào gần thì có nút "Lưu chỗ này thành điểm bán mới" (BR-96).
  - Nhà phân phối cũng là nơi quen: đứng gần nhà phân phối `Active` thì gợi ý "Lập phiếu nhận hàng".
- **BR-192** **Báo cáo tùy chọn** (Trưởng phòng, Giám sát, Tổng hợp):
  - chọn **từ ngày nào đến ngày nào** (được qua nhiều tháng; có nút nhanh: tuần này, tháng này, quý, năm, cùng kỳ năm trước);
  - nhóm theo nhà phân phối, chuyên viên, sản phẩm, khu vực, tỉnh hoặc ngày/tuần/tháng;
  - chọn cột trong: công ty xuất, nhà phân phối bán ra, chuyên viên nhập, chuyên viên bán, tồn, doanh thu, lượt ghé, điểm rải;
  - xem trước rồi xuất Excel. Lưu được thành mẫu để dùng lại;
  - ngày bắt đầu sau ngày kết thúc thì báo lỗi, không cho xuất. Phạm vi dữ liệu theo quyền (BR-53).

## Xem ngày, ảnh hàng, phân tích, trình chiếu (bổ sung 2026-12-15)
- **BR-193** **Ảnh hàng ở nơi quen:**
  - ảnh có dấu giờ máy chủ, GPS, tên điểm, tên chuyên viên như BR-161;
  - trên máy, app đếm sơ số bao theo từng sản phẩm thấy trong ảnh và hiện "Thấy Sản phẩm A 30, Sản phẩm B 10". Lệch với phiếu → hỏi lại, **không chặn** lưu, gắn cờ "Ảnh hàng lệch phiếu" cho Giám sát. Giai đoạn 1 chưa có nhận diện thì chỉ lưu ảnh (BR-162 cần duyệt thư viện);
  - sửa số bao sau khi chụp → ảnh cũ bị bỏ, phải chụp lại;
  - GPS ngoài `FamiliarPlaceRadiusMeters` → quay về chụp ảnh mặt tiền (BR-161).
- **BR-194** **Nhập ở nhiều nhà phân phối:** chuyên viên nhập ở bao nhiêu nhà phân phối, bao nhiêu lần trong ngày cũng được. Mỗi lần là một phiếu nhận hàng riêng gắn đúng nhà phân phối:
  - đứng trong `FamiliarPlaceRadiusMeters` của nhà phân phối `Active` → app chọn sẵn nơi đó, vẫn đổi được;
  - điện thoại chỉ hiện **một con số tồn trên tay** (tổng và theo sản phẩm, BR-21) và các lần nhập gần đây; văn phòng thấy đủ từng phiếu theo nhà phân phối (BR-190).
- **BR-195** **Số liệu ngày** (mọi vai trò, theo phạm vi: Trưởng phòng và Tổng hợp cả phòng, Giám sát theo BR-53, chuyên viên chỉ số của mình trên điện thoại):
  - chọn một ngày (mặc định hôm nay) và lọc theo tỉnh;
  - số trong ngày: bán, phiếu đơn (có bán), điểm rải, nhập từ nhà phân phối (số bao, số lượt, số nơi), doanh thu. So với ngày làm việc trước **tính đến cùng giờ**;
  - mỗi chuyên viên là một dòng thời gian 07:00–18:00: bán, không bán, nhập ở nhà phân phối, điểm mới. Bấm để xem từng việc và mở hồ sơ;
  - kèm nhập theo nhà phân phối (ai nhập, mấy lượt) và bán theo giờ;
  - Tổng hợp không thấy vị trí, khoảng cách và hành trình (BR-126); văn phòng **xuất Excel** được từng dòng của ngày;
  - chỉ dùng các lần chuyên viên dùng app, không theo dõi nền (BR-120).
  - **Báo cáo theo ngày** (ba vai trò văn phòng, 2026-12-15): nhiều ngày đặt cạnh nhau, chọn tuần này, tuần trước hoặc từ đầu tháng, lọc theo tỉnh.
    - Bảng **từng ngày**: số bao theo sản phẩm, so với **cùng thứ tuần trước** (hôm nay chỉ so đến cùng giờ), phiếu đơn, tỷ lệ có bán, điểm rải, điểm mới, nhập, doanh thu, số người ghi phiếu;
    - Bảng **từng chuyên viên × từng ngày**, gom theo tỉnh; đổi được số liệu (số bao, nhập hàng, phiếu đơn, điểm rải, doanh thu). Bấm một ô mở đúng ngày, đúng người;
    - cộng các ngày của một tuần phải đúng bằng số tuần ở màn Diễn biến (BR-218); điểm rải của cả khoảng đếm mỗi điểm một lần, không cộng dồn;
    - ghi rõ phạm vi, khoảng ngày, giờ cập nhật và cách tính; Xuất Excel mỗi dòng là một người trong một ngày.
- **BR-196** **Độ ưa chuộng sản phẩm** (Trưởng phòng):
  - **mua thường xuyên** = số điểm mua sản phẩm ít nhất 2 lần trong 90 ngày / số điểm đang hoạt động trong nhóm, xem theo loại điểm hoặc theo tỉnh;
  - **mua lại** = tỷ lệ điểm đã mua lần đầu và mua lại trong 90 ngày; **chu kỳ** = trung vị số ngày giữa hai lần mua;
  - **đổi sản phẩm** = điểm thôi mua A (không mua 45 ngày) và bắt đầu mua B trong cùng 90 ngày;
  - **mua kèm** = tỷ lệ phiếu đơn có cả hai sản phẩm;
  - nhóm dưới 20 điểm thì hiện "chưa đủ số liệu", không tô màu.
- **BR-197** **Phát hiện có dẫn chứng:** mỗi phát hiện trên trang Phân tích có loại (Rủi ro, Cơ hội, Xu hướng, Chuỗi hàng), một biểu đồ nhỏ, **ít nhất 2 con số làm bằng chứng** lấy từ dữ liệu thật, một việc nên làm và nút sang màn chi tiết. Phần mềm sinh phát hiện theo luật (BR-110, BR-172, BR-190); Trưởng phòng ẩn được phát hiện không đúng, có ghi nhật ký.
- **BR-198** **Trình chiếu TV** (sửa 2026-12-15): toàn màn hình, **nền sáng** (riêng bản đồ, người xem đổi sang nền tối được), chữ đọc được từ 3 m; **bản đồ là phần chính**. Người xem tự bấm, không có gì tự xoay vòng:
  - bản đồ có biểu tượng: điểm bán hôm nay (màu theo bán / không bán / điểm mới), nhà phân phối (số bao chuyên viên nhập hôm nay), chuyên viên (số bao đã bán, nhấp nháy khi vừa dùng app), phân hiệu; bật/tắt từng lớp, chọn bản đồ hoặc vệ tinh, lọc tỉnh. Xem xa thì chỉ hiện phân hiệu và nhà phân phối; phóng gần mới hiện từng điểm và chuyên viên;
  - bấm một chuyên viên → vẽ hành trình trong ngày, đánh số theo thứ tự, kèm danh sách việc; bấm một việc → bay tới và mở chú thích;
  - bên trái 6 số (bán, phiếu đơn, điểm rải, nhập từ nhà phân phối, doanh thu, đang hoạt động), bấm số → mở bảng liên quan; bên phải 5 bảng: Vừa xảy ra, Chuyên viên, Theo tỉnh, Chuỗi hàng, Sản phẩm;
  - việc mới hiện thông báo nhỏ; tùy chọn "Bay theo việc mới". Làm mới theo `LiveRefreshSeconds`; có nút Tạm dừng. Phím: Space tạm dừng, 1–5 đổi bảng, F toàn cảnh, Esc thoát. Không hiện số tiền của từng người.

## Vận hành & an ninh (bổ sung 2026-12-15, chi tiết: operations-security.md)
- **BR-199** **Gửi phiếu không trùng:** mỗi phiếu đơn, phiếu nhận, điểm bán mới mang `ClientId` (UUID sinh trên máy, BR-185). Máy chủ có chỉ mục duy nhất `(RepId, ClientId)`; gửi lại bao nhiêu lần cũng chỉ ra một chứng từ, trả về chứng từ đã có.
  - Ảnh gửi trước, nhận `PhotoId`, rồi mới gửi phiếu.
  - Điện thoại gửi theo thứ tự lập, phiếu nhận trước phiếu đơn; thử lại giãn dần có nhiễu, tối đa 5 phút một lần.
  - Phiếu chờ quá `PendingAlertHours` chưa gửi được → báo Giám sát.
- **BR-200** **Không bán quá tồn khi phiếu đến cùng lúc:** phiếu của cùng một chuyên viên lưu lần lượt (khóa theo chuyên viên trong giao dịch). Tồn trên tay = số chốt ngày gần nhất + chứng từ sau đó; hằng đêm cộng lại từ đầu để đối chiếu, lệch thì báo và tính lại (BR-21 vẫn đúng).
- **BR-201** **Cờ bất thường về vị trí, ảnh, giờ** (chỉ gắn cờ cho Giám sát xem, không tự phạt, không chặn lưu):
  - `ImpossibleSpeed`: hai phiếu liền nhau cần tốc độ > `ImpossibleSpeedKmh`;
  - `SameCoords`: từ 3 phiếu ở các điểm bán khác nhau trùng tọa độ tới 6 chữ số;
  - `OddAccuracy`: độ chính xác GPS bằng 0 hoặc lặp đúng một số;
  - `DuplicatePhoto`: ảnh trùng mã băm với ảnh trong 30 ngày (BR-161);
  - `ClockSkew`: xem BR-202.
- **BR-202** **Không tin hẳn đồng hồ điện thoại:** phiếu lưu cả giờ máy và giờ máy chủ nhận.
  - Lúc có mạng, giờ máy lệch giờ máy chủ quá `ClientClockSkewMinutes` → cờ `ClockSkew`.
  - Giờ lập sớm hơn lần gửi thành công trước đó của cùng máy → cờ `ClockSkew`.
  - Giờ lập rơi vào ngày đã chốt → `NeedsFix` (BR-41).
  - Ngày nghiệp vụ tính từ giờ lập theo `Asia/Ho_Chi_Minh`, lưu thành cột riêng.
- **BR-203** **Thiết bị đang đăng nhập:** chuyên viên và Admin xem được danh sách thiết bị, đăng xuất từ xa từng máy (đổi security stamp).
  - Phiên đăng nhập lưu ở máy chủ, mỗi máy một dòng (loại máy, trình duyệt, lúc đăng nhập, lúc dùng gần nhất). Người dùng tự xem và đăng xuất máy của mình; Giám sát xem, đăng xuất máy của người trong phân hiệu; Admin của mọi người. Mỗi lần đăng xuất từ xa ghi nhật ký. "Đăng xuất mọi máy", khóa tài khoản, cấp mật khẩu tạm, đổi vai trò đóng hết các phiên.
  - Đăng xuất thì xóa phiếu và ảnh lưu trong máy, sau khi hỏi lại nếu còn phiếu chờ gửi.
  - Mở app sau `ReauthIdleDays` ngày không dùng → hỏi lại mật khẩu, dù đang nhớ đăng nhập 30 ngày.
  - Cấp lại mật khẩu: Giám sát cấp **mật khẩu tạm dùng một lần**, gửi vào số đã đăng ký, bắt đổi ngay; ghi nhật ký người cấp.
- **BR-204** **Tài khoản Kiosk cho TV:** chỉ xem Trực tiếp và Trình chiếu TV (BR-198) theo phạm vi được giao, không có menu khác, không sửa được gì. Mỗi TV một liên kết có mã riêng, Admin thu hồi được.
- **BR-205** **Xác thực hai lớp** bằng mã TOTP (ứng dụng xác thực) bắt buộc cho Admin và Bộ phận tổng hợp; Giám sát tùy chọn.
  - **Tạm bỏ khi chạy thử trên máy phát triển** (2026-12-19): `Auth:SkipLoginSteps` bỏ bước hai lớp và bước đổi mật khẩu lần đầu; chỉ có tác dụng ở môi trường Development, máy thật vẫn bắt buộc.
  - Chưa bật thì sau khi đăng nhập chỉ vào được trang bật hai lớp. Bật bằng cách quét mã QR (hoặc gõ khóa thiết lập khi không quét được) trong ứng dụng xác thực rồi nhập mã 6 số; nhận **10 mã dự phòng**, mỗi mã dùng một lần khi mất điện thoại. Bật, tạo lại mã dự phòng đều ghi nhật ký.
- **BR-207** **Chủ điểm bán đồng ý** (Luật 91/2025/QH15 Điều 9): khi thêm điểm bán mới, chuyên viên đọc cho chủ điểm nghe nội dung ngắn (công ty lưu tên, số điện thoại, ảnh mặt tiền để chăm sóc bán hàng; ai được xem; có quyền xin xóa) và đánh dấu "Chủ điểm đã đồng ý". Chưa đánh dấu thì **chưa lưu được**.
  - Lưu thời điểm, người ghi nhận và phiên bản nội dung đã đọc.
  - Điểm bán nhập từ danh sách cũ (BR-152): ghi nhận đồng ý ở lần ghé đầu tiên.
  - Ô ghi chú chỉ ghi thói quen mua hàng, không ghi nhận xét về con người.
  - Chủ điểm xin xóa: xóa tên, số điện thoại, ảnh; chứng từ bán hàng đã có vẫn giữ theo luật kế toán, hiện là "Điểm đã xóa thông tin".
- **BR-208** **Thông báo về vị trí cho chuyên viên** (Luật 91 Điều 25, 31): ký văn bản khi nhận việc; lần mở app đầu có màn giải thích: chỉ lấy vị trí khi đang dùng app (BR-120), ai được xem (BR-126), lưu bao lâu (`LocationRetentionMonths`).
  - Bấm "Tôi đã hiểu" mới vào được; lưu thời điểm.
  - Chuyên viên từ chối quyền vị trí trên trình duyệt vẫn dùng được; phiếu ghi "chưa có vị trí" (BR-33).
  - Sửa nội dung thì mọi người phải đọc và bấm lại.
- **BR-209** **Văn phòng cấp tài khoản và cài máy, chuyên viên không tự làm** (quyết định 2026-12-15):
  - Giám sát tạo tài khoản (BR-58): số điện thoại, họ tên, phân hiệu, khu vực, vai trò. **Không có chức năng tự đăng ký**, không có nút "quên mật khẩu tự lấy lại".
  - **Buổi bàn giao** tại văn phòng, Giám sát làm cùng chuyên viên theo danh sách trên màn hình, tick từng bước:
    1. cài app Tailscale, đưa máy vào mạng bằng **mã đưa máy vào mạng dùng một lần** do văn phòng tạo, đặt tên máy `rep-NN`; chuyên viên không cần tài khoản Tailscale riêng;
    2. mở trang, thêm ra màn hình chính, cho phép vị trí và camera;
    3. đăng nhập bằng mật khẩu tạm, **chuyên viên tự gõ mật khẩu mới** ngay tại buổi đó (BR-210), Giám sát không biết mật khẩu này;
    4. đọc màn giải thích vị trí và ký văn bản (BR-208);
    5. lập thử một phiếu ở chế độ tập (không tính số liệu), rồi xóa.
  - Phần mềm ghi lại ai bàn giao, lúc nào, máy nào. Chưa xong bàn giao thì tài khoản ở trạng thái "Chờ bàn giao", chưa lập phiếu thật được.
  - Đổi máy, mất máy: Giám sát gỡ máy cũ khỏi mạng và đăng xuất từ xa (BR-203), làm lại bước 1–2 trên máy mới.
  - Quên mật khẩu: Giám sát cấp mật khẩu tạm (BR-203), chuyên viên đổi ngay khi đăng nhập.
- **BR-210** **Đăng nhập bằng mật khẩu** (không dùng vân tay hay khuôn mặt, quyết định 2026-12-15):
  - tối thiểu 8 ký tự, cho phép cụm từ có dấu cách; chặn mật khẩu nằm trong danh sách mật khẩu phổ biến, trùng số điện thoại hoặc ngày sinh;
  - không bắt đổi định kỳ; chỉ bắt đổi khi nghi bị lộ hoặc sau khi được cấp lại;
  - có nút "hiện mật khẩu" khi gõ trên điện thoại;
  - lý do chuyên viên tự đặt: chữ ký chốt ngày và phiếu đơn phải là của chính người đó, văn phòng không đăng nhập thay được.
- **BR-211** **Nên nhập thêm** (màn Hàng trên tay của chuyên viên, 2026-12-15): mỗi sản phẩm `ceil((bán trung bình một ngày × số ngày đến lần nhập sau × 1,1 − đang có) / 10) × 10`, không âm. Bán trung bình lấy 30 ngày gần nhất của chính chuyên viên; "lần nhập sau" là ngày đánh dấu Nhận hàng kế tiếp trong kế hoạch tuần (BR-10). Nút Nhập hàng điền sẵn số này, chuyên viên sửa được vì tiền nhập hàng là của chuyên viên (BR-20).
- **BR-212** **Ước hàng còn ở điểm** (màn điểm bán, mục "Nên mang"): còn ≈ số lần lấy trước − (số lần lấy trước ÷ chu kỳ lấy hàng × số ngày chưa ghé). Còn > 0: ghi "Ước còn khoảng N bao". Quá hai lần chu kỳ: nhắc hỏi lý do (có thể lấy hàng nơi khác). Chu kỳ lấy từ thói quen của điểm (BR-130..139), chưa đủ dữ liệu thì dùng `DefaultOrderCycleDays`.
- **BR-206** **Giới hạn gửi ảnh:** mỗi chuyên viên tối đa `DailyPhotoLimit` ảnh một ngày; quá thì chặn và báo Admin.

## Phân quyền linh động (bổ sung 2026-12-15)
- **BR-213** **Quyền là từng việc, không gắn cứng vào vai trò.** Mỗi việc trên giao diện văn phòng là một **quyền** (bảng dưới). Vai trò chỉ là **bộ quyền mặc định**:
  - Trưởng phòng mở **Thiết lập → Phân quyền**, bật/tắt từng quyền cho từng vai trò (bảng vai trò × quyền, ô đánh dấu);
  - có thể **cấp thêm hoặc bớt** quyền cho **từng người** (ví dụ một Tổng hợp được duyệt điểm bán mới khi Giám sát nghỉ phép), kèm hạn dùng tùy chọn;
  - menu, nút và trang tự hiện/ẩn theo quyền thực tế; không có quyền thì nút không hiện, gọi thẳng địa chỉ thì bị chặn;
  - mọi thay đổi quyền ghi nhật ký (ai, đổi gì, lý do); người bị đổi quyền được áp dụng ngay ở lần bấm sau.
  - **Quyền xem vị trí** (`map.live`, `travel.view`) là dữ liệu cá nhân (BR-126, BR-207): không bật cho cả vai trò Tổng hợp; chỉ cấp riêng từng người, **bắt buộc có hạn** (tối đa 31 ngày) và lý do.
  - Bảng quyền không có việc trái BR-219, BR-220 (giao việc, nhận xét, đề xuất).
  - **Giới hạn cứng** (không tắt được): Trưởng phòng luôn giữ quyền "Phân quyền" và không tự khóa mình; chuyên viên bán hàng chỉ thấy dữ liệu của mình; phạm vi phân hiệu (`ScopeService`) vẫn áp dụng bên trên quyền; không ai sửa chứng từ của tháng đã chốt sổ.

  | Quyền | Nghĩa | Mặc định có |
  |---|---|---|
  | `catalog.view` / `catalog.edit` | Xem / sửa danh mục, sản phẩm, giá, nhà phân phối, địa bàn | xem: Admin, Supervisor, Analyst · sửa: Admin, Supervisor |
  | `users.manage` | Tạo, khóa, đặt lại mật khẩu tài khoản (không đụng tài khoản Trưởng phòng) | Admin, Supervisor |
  | `settings.edit` | Sửa cấu hình thường | Admin, Supervisor |
| `reports.templates` | Sửa mẫu báo cáo giấy: chữ đầu trang, ô ký, cột tùy chọn (tab Mẫu báo cáo của Thiết lập, excel-templates.md §4) | Admin, Analyst |
  | `outlets.verify` | Xác minh điểm mới, gộp trùng, duyệt đề xuất sửa | Admin, Supervisor |
  | `announcements.send` | Soạn, gửi thông báo | Admin, Supervisor |
  | `areas.assign` | Phân công khu vực | Admin, Supervisor |
  | `receipts.check` | Kiểm tra phiếu nhận hàng | Admin, Analyst |
  | `stock.adjust` | Lập điều chỉnh tồn | Admin, Analyst |
  | `compliance.manage` | Hồ sơ cần xử lý, yêu cầu bổ sung | Admin, Analyst |
  | `settlement.manage` | Kiểm kê, đối chiếu tháng | Admin, Analyst |
  | `data.correct` | Sửa phiếu sau khi chuyên viên chốt ngày (bắt buộc lý do) | Admin, Analyst |
  | `month.close` / `month.reopen` | Chốt sổ / mở lại sổ tháng | chốt: Admin, Analyst · mở lại: Admin |
  | `reports.view` | Báo cáo, luồng hàng, chuỗi hàng, xuất Excel | Admin, Supervisor, Analyst |
  | `trace.view` | Truy xuất hàng (BR-215) | Admin, Supervisor, Analyst |
  | `map.live` | Bản đồ trực tiếp | Admin, Supervisor |
  | `travel.view` | Hành trình, công tác từng ngày của chuyên viên | Admin, Supervisor |
  | `kpi.view` | Xem điểm KPI, xếp loại | Admin |
  | `kpi.manage` | Sửa trọng số, ngưỡng KPI | Admin |
  | `market.view` | Thị trường: so các kỳ, dự kiến, sản phẩm, nhóm điểm bán | Admin, Analyst |
  | `trend.view` | Diễn biến sản lượng theo tuần (BR-218) | Admin, Supervisor |
  | `archive.open` | Mở kho lưu trữ | Admin, Analyst |
  | `audit.view` | Xem nhật ký sửa đổi | Admin |
  | `session.manage` | Chuẩn bị phiên tháng, hướng xử lý, phát hành (BR-172); xem phiên dùng `reports.view` | Admin |
  | `roles.manage` | Phân quyền (màn này) | Admin (cố định) |
- **BR-214** Bộ quyền mặc định chính là phân công trong `roles.md` và bảng quyền ở `screens.md` mục C. Hai tài liệu đó mô tả **mặc định**, không phải giới hạn.

## Truy xuất hàng, phạm vi và danh sách đội ngũ (bổ sung 2026-12-15)
- **BR-215** **Truy xuất hàng** (Trưởng phòng, Tổng hợp cả phòng; Giám sát theo BR-53):
  - mỗi **dòng phiếu nhận hàng** là một **lần nhập**: ngày giờ, nhà phân phối, kho, chuyên viên, sản phẩm, số bao. Tồn đầu kỳ là lần nhập số 0;
  - bao bán ra được gắn với lần nhập theo thứ tự **nhập trước bán trước**, riêng từng chuyên viên × sản phẩm. Một phiếu bán có thể lấy từ nhiều lần nhập. Đây là **cách tính**, không phải theo dõi từng bao: bao hàng không có mã riêng trong hệ thống, nên giao diện luôn ghi rõ điều này;
  - tổng các phần đã gắn của một lần nhập không vượt số bao của lần nhập đó; phần chưa gắn chính là hàng còn trên tay (khớp BR-21);
  - phiếu điều chỉnh giảm (BR-26) trừ vào lần nhập cũ nhất còn hàng; điều chỉnh tăng là một lần nhập riêng, ghi "điều chỉnh". Phiếu sửa hoặc hủy thì tính lại từ lần nhập bị ảnh hưởng trở đi;
  - lúc bán mà không còn lần nhập nào có hàng (phiếu nhận ghi sau phiếu bán), phần thiếu gắn vào lần nhập kế tiếp; chưa có lần nhập nào bù thì ghi "chưa có lần nhập nào bù", không đoán (2026-12-16);
  - xem dạng **nhánh theo thời gian**: thân là nhà phân phối, mỗi nhánh là một chuyên viên. Bấm một lần nhập → đã bán bao nhiêu, ở đâu, còn bao nhiêu. Bấm một lần bán → từ lần nhập nào, kho nào, chuyến công ty xuất **gần nhất trước đó** (BR-188, chỉ để tham khảo);
  - phần tổng hợp trả lời "bán N bao gồm những sản phẩm nào, ai bán, ở mấy điểm"; lọc theo tỉnh, nhà phân phối, chuyên viên, sản phẩm, khoảng ngày, tìm theo điểm bán; **xuất Excel** từng dòng bán kèm lần nhập.
- **BR-216** **Phạm vi của chuyên viên là tỉnh được phân công**: chỉ thấy điểm bán, nhà phân phối, kho, khu vực trong tỉnh đó và **chỉ số liệu của chính mình**. Không thấy tên, số liệu, vị trí hay thứ hạng của chuyên viên khác. Chỉ giao khu vực cho chuyên viên trong cùng tỉnh.
- **BR-217** **Danh sách đội ngũ** (Trưởng phòng) không liệt kê hết mọi người ngay từ đầu:
  - mở ra là các ô tỉnh (số người, số cần để ý, so cùng kỳ) và **6 người nên xem trước**;
  - lọc theo tỉnh, theo tình trạng (cần để ý, hôm nay chưa bán, sắp hết hàng), theo loại A–D; tìm theo tên, điện thoại, khu vực, không cần gõ dấu;
  - mỗi người có 7 ngày làm việc gần nhất, bấm một ngày mở hồ sơ đúng ngày đó (BR-125);
  - bảng KPI gom theo tỉnh, bấm tỉnh mới mở từng người.
- **BR-218** **Diễn biến** (Trưởng phòng cả phòng; Giám sát theo BR-53): xem đường sản lượng như bảng theo dõi chứng khoán, đi sâu toàn phòng → tỉnh → chuyên viên, ở mỗi cấp lọc được theo sản phẩm.
  - **Số theo tuần đã hết** (T2–T7), khoảng 8, 12, 26, 52 tuần. "Thay đổi" = tuần cuối − tuần đầu khoảng; luôn kèm so cùng kỳ năm trước. Điểm bắt đầu bằng 0 thì ghi "mới bán", không tính phần trăm;
  - ba kiểu xem: sản lượng, từng sản phẩm, **tỷ trọng** (phần của mỗi sản phẩm trong tổng số bao). Mốc sự kiện (Tết, bắt đầu bán sản phẩm mới, đổi thuế/giá) hiện ngay trên biểu đồ;
  - **cái gì kéo lên, kéo xuống**: thay đổi từng sản phẩm hoặc từng nơi, cộng đúng bằng thay đổi chung, kèm tỷ trọng trước → nay;
  - **do số điểm hay do sức lấy**: phần do số điểm = (số điểm mua nay − trước) × số bao mỗi điểm lúc trước; phần còn lại là do mỗi điểm lấy nhiều hay ít hơn;
  - **cơ cấu tỷ trọng**: ô to nhỏ theo số bao, màu theo tăng giảm; bấm ô để đi sâu;
  - **phương án gợi ý** (tối đa 3, theo đúng nơi và sản phẩm đang xem), mỗi phương án có 2 con số làm chứng (BR-197), số bao ước thêm **kèm cách tính**; nêu theo khu vực và sản phẩm, không giao cho người nào (BR-219). Nguồn: chỗ giảm nhiều nhất (còn dưới 3 ngày hàng → nhập thêm; đủ hàng → ghé lại điểm đã bớt lấy; ước lấy lại một nửa), tỷ trọng sản phẩm mới thấp hơn cả phòng, số bao mỗi điểm thấp hơn cả tỉnh (ước thu hẹp 30%), hàng trên tay dưới 4 ngày. Theo BR-169, không gợi ý khuyến mại;
  - **thử trên biểu đồ**: vẽ đường dự kiến 4 tuần nếu giữ nhịp 6 tuần qua và nếu làm phương án. Dự kiến luôn có vùng lệch (BR-168) và chỉ để tham khảo, không thành chỉ tiêu (BR-114);
  - **theo dõi**: mỗi người tự ghim nơi, sản phẩm, chuyên viên mình quan tâm, lưu theo tài khoản; có sẵn danh sách giảm mạnh, tăng mạnh xếp theo số bao.
- **BR-219** **Không giao việc cho từng chuyên viên qua phần mềm** (2026-12-15). Phần mềm cho thấy số liệu và chỗ đáng chú ý, việc trao đổi với chuyên viên do người quản lý làm trực tiếp.
  - Không có nút giao việc, giục, yêu cầu giải thích, xếp đi cùng hay chuyển lượt ghé cho một người.
  - Vẫn giữ các bước của quy trình chứng từ: trình kế hoạch tuần (không duyệt, BR-13), xác minh điểm mới, yêu cầu bổ sung chứng từ, ký đối chiếu cuối tháng, thông báo chung có xác nhận đã đọc.
- **BR-220** **Phần mềm là nền tảng tham chiếu** (2026-12-15). Trao đổi, góp ý, điều người diễn ra qua điện thoại, họp hoặc ứng dụng khác. Vì vậy không có: nhận xét kế hoạch tuần, nhận xét đánh giá chuyên viên, cân lại khối lượng, cảnh báo sức tải, đề xuất chính sách, bản tin. Phần ghi chú thị trường trên báo cáo mẫu giấy (BR-155) vẫn giữ vì nằm trong mẫu của công ty.
- **BR-221** **Thị trường theo thời gian** (Trưởng phòng và Tổng hợp cả phòng; Giám sát xem phần Sản phẩm theo BR-53):
  - Một biểu đồ đi từ nhiều năm xuống năm, quý, tháng, tuần, ngày. Bấm một cột là mở kỳ đó. Các kỳ con cộng lại **đúng bằng** kỳ cha: tuần bị cắt ở đầu và cuối tháng, quý, năm. Tuần tính từ Thứ Hai; Chủ nhật không bán nên không có cột.
  - Lọc theo khu vực (cả phòng, phân hiệu, khu vực của chuyên viên) và mặt hàng. Bộ lọc áp dụng cho mọi phần trên trang.
  - **Cùng kỳ năm trước:** cùng ngày dương lịch; riêng tuần và ngày lùi đúng 364 ngày để trùng thứ. Ô tóm tắt, bảng xếp hạng so kỳ đang chạy **đến cùng ngày**; biểu đồ so cả kỳ vì cột đã gồm phần dự kiến.
  - **Dự kiến:** đến 8 tuần dùng BR-168; xa hơn lấy mức bán gần nhất nhân hệ số mùa vụ (tháng và Tết) của các năm trước. Tháng đang chạy giữ nhịp bán từ đầu tháng. Luôn vẽ khác số đã bán (gạch chéo, nét đứt) và kèm khoảng lệch: khoảng 6% cho tháng gần nhất, thêm 1% mỗi tháng, tối đa 20%. Khi có đủ số thật thì thay bằng sai số đo được.
  - **So giữa các khu vực:** tỷ trọng từng mặt hàng của khu vực so với mức chung; lệch dưới khoảng 4% coi là ngang nhau.
  - Mọi biểu đồ có bảng số và xuất Excel đúng phần đang xem.
- **BR-222** **Một nguồn số cho chuỗi hàng** (A36, A40, A5, Trình chiếu TV, Báo cáo tùy chọn):
  - *công ty xuất* cộng từ phiếu công ty xuất (BR-188); *chuyên viên nhập* cộng từ phiếu nhận hàng (BR-22), **không nhập tay số tổng**; *bán ra* cộng từ phiếu đơn, gồm cả hôm nay;
  - ở nhà phân phối: đầu tháng + công ty xuất − chuyên viên nhập − bán kênh khác = còn trong kho (số sổ sách, BR-190);
  - ở chuyên viên: đầu tháng + nhập − bán = còn trên tay (cộng trừ điều chỉnh đã duyệt nếu có);
  - chuyên viên nhập nhiều hơn số nhà phân phối báo bán ra → hiện "lệch … bao" ngay ở cột kênh khác, không giấu bằng số 0;
  - số của sản lượng kỳ (A1, A42, KPI) chỉ tính ngày đã qua; số ở chuỗi hàng tính đến lúc này, trang phải ghi rõ mốc.
  - **mốc cắt khác nhau:** Thị trường (A30, BR-221) tính đã bán **đến hết hôm qua** (đọc bảng tổng hợp đêm), còn thanh phiên tháng tính **cả hôm nay**, nên thanh phiên cao hơn đúng phần bán trong ngày; A30 ghi rõ "Đã bán tính đến hết hôm qua" và nhắc thanh phiên tính cả hôm nay.
- **BR-223** **Đánh giá mặt hàng** (A18, 2026-12-19). Chỉ mô tả số liệu, không kèm lời khuyên (BR-169, BR-220). Các ngưỡng là đề xuất ban đầu, người dùng chưa duyệt từng số; nằm ở đầu `ProductHealthService`.
  - *Có mặt* = điểm đang hoạt động đã mua trong 90 ngày ÷ tổng điểm đang hoạt động; *mua lại* = điểm mua từ 2 ngày khác nhau ÷ điểm đã mua, cùng 90 ngày.
  - Vạch chung 50%: cả hai đạt = **Trụ cột**; chỉ mua lại đạt = **Còn chỗ mở rộng**; chỉ có mặt đạt = **Nhiều nơi lấy, ít mua lại**; không đạt cả hai = **Bán yếu**. Ra mắt chưa đủ 45 ngày = **Đang thử**. Dưới 20 điểm đã mua (`PreferenceMinOutlets`, BR-196) = **Chưa đủ số liệu**.
  - Tỷ lệ mua lại kèm khoảng tin cậy 80% (Wilson); khoảng này chứa vạch 50% thì ghi là sát vạch.
  - *Nhịp bán* 12 tuần đã trọn: độ dốc Theil–Sen, chỉ ghi tăng hoặc giảm khi kiểm định Mann–Kendall đạt 90%, còn lại là giữ mức; dưới 6 tuần có bán thì không kết luận.
  - *Khả năng lấy* của điểm chưa có mặt hàng: học từ điểm cùng loại, cùng xã và lấy số mặt hàng tương tự. Phần mềm tự giấu 1/5 số điểm rồi đoán thử; xếp đúng từ 60 trên 100 cặp mới dùng để xếp danh sách, không thì xếp theo doanh thu 90 ngày như trước.

## Dữ liệu & nhật ký
- **BR-60** Không xóa cứng chứng từ: dùng `IsDeleted` cùng người xóa và thời điểm xóa.
- **BR-61** Mọi thêm/sửa/xóa chứng từ, danh mục, cấu hình đều ghi `AuditLog`: ai, lúc nào, giá trị cũ và mới, lý do (nếu có).
- **BR-62** Tiền: VND, kiểu `decimal(18,0)`. Số lượng: số nguyên theo đơn vị tính nhỏ nhất.

## Cấu hình (Supervisor và Admin sửa được; nhóm KPI chỉ Admin)
| Khóa | Mặc định |
|---|---|
| `CompanyName` | Công ty ABC |
| `HabitEwmaAlpha` | 0,4 |
| `PhotoMaxAgeMinutes` | 10 |
| `PhotoMatchMin` | 0,75 |
| `RequireSignedMonthlyReport` | false (chờ chốt) |
| `MonthEndSpikeRatio` | 1,5 |
| `CheckInRadiusMeters` | 200 |
| `BackfillMaxDays` | 2 |
| `PlanSubmitDeadline` | Chủ nhật 23:59 |
| `RequireVisitPhoto` | true |
| `NewProductDays` | 90 |
| `NearbyOutletRadiusMeters` | 1000 |
| `FamiliarPlaceRadiusMeters` | 150 |
| `WallFarZoom` | 9,25 |
| `PreferenceMinOutlets` | 20 |
| `CompetitionReasonNames` | Dùng hàng đối thủ,Chê giá |
| `DistributorOverStockDays` | 30 |
| `DistributorReportDueDays` | 10 |
| `QuantityChips` | 5,10,20,50 |
| `LowStockDays` / `OverStockDays` | 5 / 45 |
| `StockCountDeadlineDay` | 2 |
| `OutletTierThresholds` | đặt sau khi có số liệu thật (VND doanh thu 90 ngày cho Đồng/Bạc/Vàng/Kim cương) |
| `NewOutletDays` / `StaleOutletDays` / `DormantOutletDays` | 30 / 30 / 60 |
| `KpiGradeThresholds` | 90,75,60 |
| `WorkHours` | 06:00-20:00 |
| `LocationPingMinutes` | 15 |
| `LocationRetentionMonths` | 24 |
| `OnboardingDays` / `ProspectMaxVisits` | 90 / 3 |
| `AtRiskMinDays` / `AtRiskMaxDays` / `LostOutletDays` | 21 / 45 / 180 |
| `DefaultOrderCycleDays` | 14 |
| `VisitFrequencyByTier` | 7,7,14,14,30 (Kim cương, Vàng, Bạc, Đồng, Tiềm năng) |
| `WorkingWeekdays` | 1–6 (Thứ Hai – Thứ Bảy) |
| `SupplementDueDays` | 3 |
| `NewRepDays` / `NewRepRampPercent` | 60 / 50,75,100 |
| `ReceiptPhotoRetentionYears` | 5 |
| `LiveRefreshSeconds` | 15 |
| `PendingAlertHours` | 72 |
| `ImpossibleSpeedKmh` | 120 |
| `ClientClockSkewMinutes` | 10 |
| `ReauthIdleDays` | 7 |
| `AllowMultiRepPerArea` (BR-180) | false |
| `DailyPhotoLimit` | 300 |
| `LocationNoticeVersion` | 1 (tăng khi sửa nội dung màn giải thích vị trí, mọi chuyên viên phải đọc lại, BR-208) |
| `OutletConsentVersion` | 1 (phiên bản nội dung đọc cho chủ điểm, BR-207) |
