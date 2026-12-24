# Thuật ngữ — chữ hiện trên giao diện

**Quy tắc:** giao diện chỉ dùng **chữ tiếng Việt thông thường** trong cột "Hiện trên màn hình". Mã nội bộ (BR-xx, C1..C8, K01..K12, F/A + số, tên tiếng Anh) **chỉ dùng trong tài liệu và code**, không hiện cho người dùng.
Thêm từ mới vào giao diện → thêm vào bảng này trước.

## 1. Đối tượng
| Hiện trên màn hình | Nghĩa | Trong code |
|---|---|---|
| Chuyên viên | Nhân viên bán hàng ngoài thị trường | `Rep` |
| Giám sát | Chuyên viên kỹ thuật & giám sát phân hiệu | `Supervisor` |
| Tổng hợp | Bộ phận tổng hợp (kiểm chứng từ, chốt tháng) | `Analyst` |
| Trưởng phòng | Trưởng phòng Thị trường | `Admin` |
| Phân hiệu | Đơn vị quản lý theo tỉnh | `Branch` |
| Khu vực | Cụm xã/phường chuyên viên quen gọi (thường là tên huyện cũ) | `SalesArea` |
| Điểm bán | Đại lý, tạp hóa, cửa hàng mua hàng của chuyên viên | `Outlet` |
| Nhà phân phối | Nơi chuyên viên lấy hàng | `Distributor` |
| Kho | Kho của nhà phân phối, nơi chuyên viên đến lấy hàng | `DistributorWarehouse` |
| Lần nhập | Một lần chuyên viên lấy hàng, dùng để truy xuất bao bán ra từ đâu tới | `StockReceipt` |
| Phiếu đơn | Ghi lại **một lần ghé** điểm bán: có bán (kèm số lượng) hoặc không bán (kèm lý do) | `Visit` + `Order` |
| Phiếu nhận hàng | Ghi lại một lần lấy hàng ở nhà phân phối, kèm ảnh phiếu xuất | `StockReceipt` |
| Hàng trên tay | Số hàng chuyên viên đang mang (nhận − bán ± điều chỉnh) | tính từ sổ kho |
| Chốt ngày | Chuyên viên xác nhận xong số liệu một ngày, ký tay | `DayClose` |
| Đối chiếu tháng | Đối chiếu hàng nhận − bán − tồn cuối tháng của từng chuyên viên | `Settlement` |
| Chốt sổ | Khóa số liệu cả tháng, sau đó không ai sửa được | `MonthClose` |
| Chờ bàn giao | Tài khoản đã tạo, chưa bàn giao máy nên chưa lập phiếu thật được | `AccountStatus.PendingHandover` |
| Đang đăng ký / Đang hoạt động / Tạm ngừng / Đã ngừng | Trạng thái nhà phân phối; chỉ nơi đang hoạt động mới ghi số và chọn được khi nhận hàng | `DistributorStatus` |
| Nạp dữ liệu | Đưa dữ liệu ban đầu từ Excel vào phần mềm, 6 bước | `ImportBatch` |
| Thông tin thêm | Ô nhập phòng tự thêm vào hồ sơ | `CustomFieldDefinition` |
| Đúng / Đã tự sửa / Có thể trùng / Cần xem / Lỗi | Kết quả kiểm từng dòng của file Excel | `ImportRowStatus` |

## 2. Chỉ số & nhãn
| Hiện trên màn hình | Nghĩa | Thay cho chữ cũ |
|---|---|---|
| Lượt ghé | Số phiếu đơn (cả bán và không bán) | — |
| Điểm rải | Số điểm bán **có mua** trong ngày (chữ trên mẫu giấy) | — |
| Độ phủ | % điểm bán đã có sản phẩm đó trong số điểm đang hoạt động | — |
| Chu kỳ mua | Điểm này thường bao nhiêu ngày lấy hàng một lần | — |
| Hẹn mua | Ngày dự kiến điểm bán lấy hàng lần tới | "Ngày dự kiến mua" |
| Độ ổn định mua hàng | Điểm 0–100: mua gần đây so với chu kỳ (40), đều đặn (25), lượng tăng/giảm (20), ghé là bán được (15), trừ tín hiệu xấu. Mức: Ổn định ≥ 70 · Cần chú ý 40–69 · Sắp mất < 40. Luôn có nút (?) giải thích | **thay "sức khỏe"** (người dùng không hiểu) và "RFM" |
| Phiên tháng | Một tháng làm việc của cả phòng: chuẩn bị → đang chạy → đối chiếu tháng → đã chốt | |
| Hướng xử lý | Việc trọng tâm Trưởng phòng đặt khi mở phiên (tối đa 5); người lo là một vai trò, có thể kèm phân hiệu, không giao cho từng chuyên viên (BR-219) | `SessionDirective` |
| Chuẩn bị · Đang chạy · Đối chiếu tháng · Đã chốt | Trạng thái phiên tháng | `SessionStatus` |
| Tồn đầu phiên | Hàng trên tay của chuyên viên lúc 00:00 ngày 1 (theo sổ kho đến hết tháng trước) | `SessionOpeningStock` |
| Tạm tính / tạm | Tồn đầu phiên khi tháng trước chưa chốt sổ, còn có thể đổi | `SessionOpeningStock.IsProvisional` |
| Theo kiểm kê dd/MM | Tồn đầu phiên đã khớp kiểm kê tháng trước được duyệt | |
| Tham khảo | Bước 3 trình chuẩn bị phiên: số cùng kỳ, bình quân 3 tháng theo phân hiệu, chỉ để tham khảo, không giao xuống (BR-114) | |
| Đầu tháng | Thẻ chuyên viên thấy một lần khi mở Hôm nay đầu tháng; không chặn gì (BR-175) | `SessionAck` |
| Chưa xem | Chuyên viên chưa mở thẻ Đầu tháng của phiên | |
| Vừa nhận hàng | Phiếu nhận mới nhất trong phiên, tự làm mới | |
| Hạng | Kim cương / Vàng / Bạc / Đồng theo doanh thu 90 ngày | `Tier` |
| Giai đoạn | Tiềm năng → Mới → Đang mua → Có nguy cơ → Ngủ đông → Mất → Đóng cửa | `LifecycleStage` |
| Tín hiệu | Thay đổi thói quen phần mềm phát hiện, ví dụ "Giảm số lượng", "Bỏ lấy Sản phẩm A" | `HabitSignal` |
| Quay lại | Điểm đã ngủ đông/mất nay mua lại (nhãn 30 ngày) | — |
| Kênh khác | Phần nhà phân phối bán ra không qua chuyên viên của phòng | |
| Số lệch | Chuyên viên nhập nhiều hơn số nhà phân phối báo bán ra | |
| Hàng đọng ở nhà phân phối | Hàng còn đủ bán lâu hơn số ngày cho phép | |
| Chưa báo bán ra | Quá hạn mà nhà phân phối chưa báo số tháng trước | |
| Chờ kiểm tra | Phiếu nhận chưa được Bộ phận tổng hợp xem ảnh chứng từ | `Pending` |
| Đạt | Phiếu nhận khớp ảnh chứng từ | `Checked` |
| Cần bổ sung | Phiếu nhận thiếu hoặc lệch chứng từ, kèm ghi chú cho chuyên viên | `NeedsSupplement` |
| Nên nhập thêm | Số bao gợi ý lấy thêm tới lần nhận hàng sau (BR-211) | — |
| Đủ khoảng N ngày | Hàng trên tay đủ bán bao nhiêu ngày theo bán bình quân | — |
| Hàng sắp hết | Hàng trên tay dưới mức `LowStockDays` ngày bán | `StockLevel.Low` |
| Hàng đang thừa | Hàng trên tay trên mức `OverStockDays` ngày bán | `StockLevel.High` |
| Trả nhà phân phối · Hàng hỏng · Lệch kiểm kê · Khác | Lý do điều chỉnh tồn | `AdjustmentReason` |
| Đi bán · Nhận hàng · Nghỉ | Loại ngày trong kế hoạch tuần (BR-11) | `PlanDayType` |
| Chưa lập · Chưa trình · Đã trình · Trình trễ | Trạng thái kế hoạch tuần (BR-13). Không có "Đã duyệt" | `PlanStatus`, `IsLate` |
| Đã sửa sau khi trình · đã đổi | Kế hoạch, hoặc một ngày, khác bản trình ban đầu (BR-14) | `RevisionNo` |
| Bản trình · Hiện tại | Hai cột so sánh: kế hoạch lúc trình và kế hoạch đang có | `SubmittedSnapshot` |
| Chép tuần trước | Nút chép kế hoạch tuần trước vào các ngày chưa tới (BR-12) | — |
| Gợi ý điểm lâu chưa ghé · Chưa ghé lần nào · N ngày chưa ghé | Điểm bán trong xã đã chọn, lâu chưa ghé nhất lên đầu (BR-12) | `LastVisitAt` |
| khu vực của tôi | Xã thuộc khu vực chuyên viên đang phụ trách, xếp lên đầu khi chọn xã | `SalesAreaAssignment` |
| Tổng lượt ghé | Số điểm bán đã chọn trong kế hoạch tuần (BR-135: chỉ hiện tổng) | — |
| Bạn đang ở gần · Điểm khác gần đây | Thẻ nơi quen ở màn Hôm nay (BR-191) | — |
| Xa điểm bán · Chưa có vị trí · Ngoài kế hoạch · Chụp dự phòng · Ảnh trùng · Ảnh cũ · Giờ máy lệch · Di chuyển bất thường · Trùng tọa độ · Độ chính xác lạ · Ảnh xa điểm bán | Cờ của phiếu đơn, để văn phòng xem lại, không chặn lưu (BR-32, 33, 16, 161, 201, 202) | `VisitFlags` |
| Nhập bù | Phiếu lập sau, không lấy vị trí (BR-34) | `EntryMode.Backfilled` |
| Cần sửa | Phiếu gửi từ hàng đợi bị thiếu tồn hoặc rơi vào ngày đã chốt; chưa tính vào bán (BR-185) | `VisitStatus.NeedsFix` |
| Chờ gửi · N phiếu chờ gửi | Phiếu đã lưu trong máy, chưa gửi được lên máy chủ | outbox |
| Đã lưu và gửi · Đã lưu trong máy | Kết quả sau khi bấm Lưu phiếu | — |
| Đúng chỗ, cách N m · Xa điểm, N m · Nhập bù, không lấy vị trí | Vị trí của phiếu bằng chữ (F9, A3) | `DistanceMeters` |
| Còn N · Hết sau phiếu này · Hết trên tay | Hàng trên tay còn lại khi nhập số bao trong phiếu đơn (BR-25) | — |
| Như lần trước · Nên mang | Điền số bao lần bán trước, gợi ý hàng mang theo (BR-36, 212) | — |
| Ước còn khoảng N bao · có thể đang lấy hàng nơi khác | Ước hàng còn ở điểm bán (BR-212) | `ShopStockEstimate` |
| Chủ điểm đã đồng ý | Chủ điểm đồng ý cho lưu thông tin, đọc nguyên văn câu báo (BR-207) | `OwnerConsent*` |
| Chờ xác minh · Điểm mới, chờ Giám sát xác minh | Điểm bán chuyên viên vừa thêm, dùng được ngay (BR-57) | `IsVerified = false` |
| Chốt ngày · Đã chốt lúc HH:mm · Xác nhận chốt ngày | Chuyên viên ký tay chốt số trong ngày; sau đó không tự sửa, hủy được (BR-40, 41) | `DayClose` |
| Sửa có lý do · Nhận vào sổ | Tổng hợp, Trưởng phòng sửa phiếu của ngày đã chốt, hoặc nhận phiếu "cần sửa" vì ngày đã chốt (BR-41) | `CorrectAfterCloseAsync`, `ResolveNeedsFixAsync` |

### Thêm ở M5 (2026-12-16)
| Hiện trên màn hình | Nghĩa | Trong code |
|---|---|---|
| Thông báo · Thông báo mới · Bắt buộc đọc · Đã hiểu | Thông báo văn phòng gửi; loại bắt buộc chặn khu điện thoại tới khi bấm "Đã hiểu" (BR-81) | `Announcement`, `RequireAck` |
| Tin công ty · Sản phẩm mới · Đổi giá · Khẩn | Loại thông báo | `AnnouncementType` |
| Phần mềm tự soạn · Sửa rồi đăng | Bản nháp tự sinh khi thêm sản phẩm mới hoặc đổi giá; người soạn sửa rồi mới đăng (BR-83) | `IsAutoDraft` |
| Bản nháp · Chờ đến giờ hiện · Đang hiện · Hết hạn · Lưu trữ · Gỡ thông báo · Hiện đến hết ngày | Tình trạng thông báo, ngày hết hiện | `NoticeState` |
| Đã xem · Đã xác nhận · Chưa đọc | Theo dõi từng người nhận; người chưa đọc kèm số điện thoại để gọi (không có nút nhắc, BR-219) | `AnnouncementRead` |
| MỚI · còn N ngày | Sản phẩm trong số ngày "mới" kể từ ngày ra mắt | `ProductRules.IsNew` |
| Điểm bán chưa có … · Chưa phân công | Điểm chưa mua sản phẩm mới; điểm không có chuyên viên phụ trách (A18) | `NotYetBoughtAsync`, `CoverageService.Unassigned` |
| Tiềm năng · Mới · Đang mua · Có nguy cơ · Ngủ đông · Mất · Đóng cửa · Lưu trữ | Giai đoạn điểm bán | `LifecycleStage` |
| Chưa có hạng · Đồng · Bạc · Vàng · Kim cương | Hạng theo doanh thu 90 ngày | `OutletTier` |
| Đều · Thất thường · Ngẫu nhiên | Độ đều của chu kỳ mua | `Regularity` |
| Mới · Lâu chưa ghé · Ngủ đông · Giấy phép · Chưa xác minh · Chưa có sản phẩm mới · Quay lại | Nhãn trạng thái trên bản đồ, hồ sơ | `OutletLabels` |
| Báo đóng cửa · Gửi báo đóng cửa · Đã báo đóng cửa · Xác nhận đóng cửa · Không đóng | Chuyên viên báo kèm ảnh, Giám sát xác nhận (BR-137, 138) | `ChangeRequestKind.Close` |
| Điểm này lâu không lấy hàng, vì sao? | Câu hỏi bắt buộc chọn lý do khi ghé điểm Ngủ đông (BR-136) | `RequiresReason` |
| Ghé hỏi lý do · Đến hạn lấy hàng · gợi ý: … · Hỏi vì sao ngừng lấy … · Giới thiệu … · Ghé chào hàng · Ghé theo lịch | Việc nên làm khi ghé (gợi ý ghé, BR-134) | `VisitSuggestion.ActionText` |
| Xác minh · Gộp hai điểm · Duyệt · Từ chối | Xử lý điểm mới, điểm trùng, đề xuất sửa (BR-57) | `OutletVerificationService` |
| Lưu trữ · Khôi phục · Mở lại | Thao tác của Giám sát trên hồ sơ điểm bán, bắt buộc lý do | `OutletLifecycleService` |
| Việc cần làm hôm nay | Trang chủ Giám sát | `TodoService` |
| Điểm mới (bảng tin) | Điểm mới thêm, lượt bán, lượt không bán, lần nhận hàng gần đây trên bản đồ, tự làm mới 60 giây (BR-106) | `FeedItem` |
| Thứ tự các điểm đã đến, không phải đường đi thật | Ghi chú của lộ trình ngày | `RouteStop` |
| Chuỗi hàng · Công ty xuất · Nhà phân phối bán ra · Chuyên viên nhập · Chuyên viên bán | Bốn tầng hàng đi (BR-186) | `SupplyChainService` |
| Tỷ trọng phòng | Phần chuyên viên của phòng nhập so với số nhà phân phối báo bán ra (BR-190) | `DepartmentShare` |
| Đủ bán N ngày | Tồn nhà phân phối chia bán bình quân ngày theo báo cáo | `DaysOfSupply` |
| lệch N bao | Kênh khác ra số âm: chuyên viên nhập nhiều hơn số báo bán ra | `OtherChannel < 0` |
| Giấy phép sắp hết hạn · Đang đăng ký | Cờ nhà phân phối trong Chuỗi hàng | `ChainFlag` |
| Cần để ý | Danh sách nhà phân phối có cờ | — |
| Báo cáo tùy chọn · Tuần này · Tháng này · Quý này · Năm nay · Cùng kỳ năm trước | Báo cáo theo khoảng ngày và nút nhanh (BR-192) | `CustomReportService`, `QuickRange` |
| Xem theo · Cột · Xem trước · Lưu làm mẫu · Mẫu của tôi · Chưa vào khu vực · Tồn · Doanh thu (đồng) | Phần của Báo cáo tùy chọn | `ReportGroupBy`, `ReportColumns`, `SavedReport` |
| Ngày bắt đầu đang sau ngày kết thúc. Sửa lại để xem và xuất. | Lỗi khoảng ngày, không xem, không xuất | `DateRanges.StartAfterEnd` |
| Truy xuất hàng · Đường đi của hàng | Bao bán ra đi từ lần nhập nào, kho nào (BR-215) | `TraceService` |
| Vào và ra ở nhà phân phối · Chuyên viên nhập rồi bán cho ai | Hai kiểu xem của Truy xuất hàng | — |
| Tồn đầu kỳ (lần nhập số 0) | Các lần nhập trước khoảng ngày còn hàng | `TraceLot.BeforePeriod` |
| Chuyến công ty xuất gần nhất trước đó | Phiếu công ty xuất cho nhà phân phối ngay trước lần nhập, chỉ để tham khảo | `NearestShipment` |
| chưa có lần nhập nào bù | Bao đã bán mà chưa có phiếu nhận tương ứng (phiếu nhận có thể ghi sau) | `FifoTake.LotKey = null` |
| Hàng bán ra được gắn với lần nhập theo cách nhập trước bán trước … không phải theo dõi từng bao | Câu nhắc trên Truy xuất hàng | `TraceService.Disclaimer` |

### Thêm ở M6 Task 1–7 (2026-12-16)
| Hiện trên màn hình | Nghĩa | Trong code |
|---|---|---|
| Doanh thu · Sản lượng · Độ phủ sản phẩm mới · Phiếu đơn / ngày làm việc · Độ phủ điểm bán phụ trách · Tỷ lệ thành công · Điểm bán mới có đơn · Phiếu đúng vị trí · Chốt ngày đúng hạn · Kế hoạch · Hồ sơ · Độ chính xác kiểm kê | Tên 12 KPI, hiện thay cho mã | `KpiDefinition.Name` (K01..K12) |
| Kết quả · Hoạt động · Kỷ luật | Ba nhóm KPI | `KpiGroup` |
| Trọng số KPI · Trọng số | Màn sửa trọng số, mục tiêu chung, bật/tắt KPI; mức góp của từng KPI vào tổng điểm | A25, `KpiDefinition.Weight` |
| Mốc so sánh · Mốc tự tính | Số doanh thu, sản lượng phần mềm tự tính để so (không phải mức phải đạt) | `Baseline` |
| Cùng kỳ năm trước · Bình quân 3 tháng · Chưa đủ dữ liệu | Mốc lấy từ đâu | `BaselineSource`, `null` |
| Trung bình toàn phòng | Mục tiêu của độ phủ sản phẩm mới | `KpiTargetSource.DepartmentAverage` |
| Mục tiêu chung · Mục tiêu riêng | Mục tiêu áp cho mọi người / ghi đè cho một người một tháng | `DefaultTarget`, `KpiTarget` |
| Tạm tính · Đã chốt | Điểm KPI chưa chốt sổ / đã chốt (không đổi nữa) | `KpiMonthlyScore.IsFinal` |
| Hôm nay · Tuần · Tháng · Quý · Năm · Kỳ trước · Kỳ sau | Bộ chọn kỳ trên đầu trang văn phòng | `Period`, `_PeriodPicker` |
| Xếp loại & KPI · Danh sách | Hai tab của Đội ngũ: bảng điểm, xếp loại A–D cả phòng (A24) / danh sách chuyên viên (A41) | `/admin/doi-ngu/kpi`, `/admin/doi-ngu` |
| Tổng quan · Lịch & hành trình · Địa điểm · Hàng hóa · Hồ sơ | Các tab của hồ sơ chuyên viên (A23); không có tab nhận xét (BR-220) | `Pages/Admin/Team/Rep` |
| Quãng đường ước tính | Tổng đường chim bay giữa các điểm có tọa độ trong ngày, luôn kèm câu "Thứ tự các điểm đã đến, không phải đường đi thật" | `DayJourney.EstimatedMeters` |
| Khoảng trống … giờ … phút | Hai lần dùng phần mềm liền nhau cách nhau hơn 2 giờ | `JourneyGap` |
| Giờ hoạt động · Đúng kế hoạch | Lần dùng phần mềm đầu – cuối ngày / phần trăm xã đã đến nằm trong kế hoạch ngày | `DayJourney.FirstAtUtc`, `OnPlanPct` |
| Báo cáo tổng hợp · Báo cáo tùy chọn | Hai tab của mục Báo cáo: 6 mẫu sẵn (A9) / tự chọn cột (A37) | `ReportKind`, `/admin/bao-cao` |
| Doanh số theo chuyên viên · Theo phân hiệu · Theo sản phẩm · Theo kỳ · Tỷ lệ nhập tại chỗ · Thực hiện kế hoạch | Sáu mẫu của Báo cáo tổng hợp | `ReportKind` |
| Điểm có đơn | Số điểm bán khác nhau có ít nhất một phiếu có bán trong kỳ (khác Điểm rải là cộng từng ngày) | `SalesRow.OutletsWithOrder` |
| Tại chỗ đúng vị trí · Tại chỗ sai vị trí hoặc không có GPS | Chia phiếu nhập tại chỗ theo cờ vị trí | `OnSiteRow` |
| Ngày đi đúng xã · Trình đúng hạn | Ngày Đi bán có phiếu ở xã đã lên kế hoạch / kế hoạch tuần trình trước hạn | `PlanExecRow` |
| Tổng quan (Điều hành) · Ngày đã chốt · Tổng hàng trên tay | Trang A1: ô số so kỳ trước cùng thời điểm; phần trăm ngày làm việc đã chốt; tồn cả phạm vi | `DashboardService` |
| Tháng … dự kiến bằng …% cùng kỳ năm trước · Chưa đủ 1 năm dữ liệu để so cùng kỳ | Nhịp tháng (cần ≥ 52 tuần dữ liệu, BR-183) | `PaceInfo` |
| Cảnh báo: sắp hết, tồn nhiều, phân hiệu giảm, có kế hoạch đi bán chưa có phiếu đơn | Cột cảnh báo của Tổng quan | `AlertKind` |
| Toàn phòng › Phân hiệu … › Khu vực … › Hành trình … | Đường dẫn của Bản đồ điều hành đi sâu | `DrillLevel`, `Crumb` |
| Lên một cấp · Mở đầy đủ · Tô theo (% so cùng kỳ · Điểm có nguy cơ · Phủ sản phẩm mới) | Nút của Bản đồ điều hành | `ColorBy` |
| Tốt · Cần chú ý · Yếu · Chưa có số | Chú giải màu chấm trên Bản đồ điều hành | `MapNode.Band` good/watch/weak/none |

### Thêm ở M6 Task 14–19 (2026-12-17)
| Hiện trên màn hình | Nghĩa | Trong code |
|---|---|---|
| Trực tiếp hôm nay · Bản đồ trực tiếp | Bản đồ vị trí chuyên viên và việc mới trong ngày (A26); mục menu Trưởng phòng, thẻ ở trang chủ Giám sát | `/admin/truc-tiep`, `LiveFeedService` |
| Trình chiếu | Chế độ màn lớn của bản đồ trực tiếp: ô số, bảng tin, không có số tiền từng người (BR-144) | `/admin/truc-tiep/trinh-chieu` |
| Im lặng · chấm xanh / vàng / xám | Vị trí gần nhất trong 30 phút / 30 phút–2 giờ / quá 2 giờ (quá 2 giờ ghi "Im lặng") | `Freshness` |
| Đang hoạt động (ô số ở Tổng quan) | Số chuyên viên có ít nhất một phiếu đơn hôm nay | `DashboardService` |
| Tới nội dung chính | Liên kết đầu trang cho người dùng bàn phím, chỉ hiện khi được chọn bằng phím Tab | `_AdminLayout` |
| Theo dõi · Thông tin (Danh sách điểm bán) | Hai cách xem một danh sách: giai đoạn và độ ổn định / điện thoại, xã, nhập xuất Excel | `_ListSwitch` |
| ▲ … % so kỳ trước · ▼ … % so cùng kỳ · Bằng … · Không đổi · Chưa đủ số để so sánh | So một con số với kỳ khác, dùng chung một kiểu ở mọi màn văn phòng | `MiniChart.Delta` |
| Chưa bắt đầu · Đang hoạt động · Im lặng · Đã chốt | Trạng thái chuyên viên trong ngày trên bản đồ trực tiếp | `RepLiveState` |
| Bán … bao · Không bán · Nhận … bao tại … · Điểm bán mới · Chốt ngày · Đã xác nhận thông báo | Các loại việc trên bảng tin trực tiếp | `LiveEventKind` |
| Tạm dừng · Tiếp tục · Bay theo việc mới | Nút của chế độ trình chiếu | `tv.js` |
| Kết quả của tôi | Trang chuyên viên tự xem doanh thu, sản lượng so tháng trước và cùng kỳ, không có điểm KPI (BR-118) | `/field/toi/ket-qua`, `ReportService.RepResultAsync` |
| Số đỏ cạnh mục menu | Số việc cần làm hôm nay của Giám sát (làm mới sau tối đa 60 giây) | `MenuBadgeService` |
| Diễn biến | Đường sản lượng theo tuần đã hết, đi sâu toàn phòng → phân hiệu → chuyên viên, lọc sản phẩm (BR-218); tab của Điều hành (Trưởng phòng) và của Báo cáo (Giám sát) | `/admin/dien-bien`, `TrendService` |
| Theo dõi · Đang theo dõi · Giảm mạnh · Tăng mạnh | Danh sách bên trái màn Diễn biến: mục tự ghim (lưu theo tài khoản; lần đầu tự ghim nơi mặc định và 3 nơi bán nhiều nhất), mục giảm, tăng nhiều bao nhất | `TrendService.PinsKey` |
| Sản lượng · Từng sản phẩm · Tỷ trọng | Ba kiểu xem biểu đồ Diễn biến; tỷ trọng là phần của mỗi sản phẩm trong tổng số bao | `trend.js` |
| Mới bán | Tuần đầu khoảng bằng 0 nên không tính phần trăm | `TrendService.Pct` = null |
| Cái gì kéo lên, kéo xuống | Thay đổi từng sản phẩm hoặc từng nơi con, cộng đúng bằng thay đổi chung, kèm tỷ trọng trước → nay | `TrendDriver` |
| Do số điểm hay do sức lấy · Mỗi điểm lấy | Tách thay đổi thành phần do số điểm có mua và phần do số bao mỗi điểm | `TrendWhy` |
| Cơ cấu tỷ trọng | Ô to nhỏ theo số bao, màu theo tăng giảm; bấm ô để đi sâu | `MosaicColumn` |
| Phương án gợi ý · Thử trên biểu đồ · Bỏ khỏi biểu đồ · Xem số liệu | Tối đa 3 việc theo khu vực và sản phẩm (không nêu tên người), 2 con số làm chứng, số bao ước thêm kèm cách tính; thử để vẽ đường "nếu làm phương án" | `TrendAdvisor` |
| Dự kiến 4 tuần tới · Vùng lệch · kém tin cậy | Đường nét đứt nếu giữ nhịp 6 tuần qua, vùng xám là khoảng lệch; sai số khớp quá 30% thì ghi kém tin cậy (BR-168). Chỉ để tham khảo | `TrendForecast` |
| Thị trường · Theo thời gian và khu vực · Sản phẩm · Diễn biến tuần · Nhóm điểm bán | Mục menu Thị trường và 4 tab (market-intelligence §4) | `/admin/thi-truong`, `NavMenu.MarketTabs` |
| Xem theo · Chia thành · Nhiều năm · Năm · Quý · Tháng · Tuần · Ngày · Trải dài · Chồng các năm · Tách mặt hàng · Bảng số | Điều khiển biểu đồ đi sâu: cấp đang xem, cột con, kiểu biểu đồ (BR-221) | `MarketLevel`, `MarketCalendar` |
| Đã bán · Dự kiến · Khoảng có thể lệch · Kỳ trước · Đang xem · Kỳ sau · Cách tính các số này | Số đã bán tới hết hôm qua, sau đó là dự kiến; vạch dọc là khoảng lệch 6% + 1% mỗi tháng, tối đa 20% (BR-221) | `MarketBucket`, `MarketTile` |
| Mặt hàng nào bán nhiều · Phân hiệu nào bán nhiều · Chuyên viên nào bán nhiều · Mặt hàng nào mạnh ở khu vực nào · Tỷ trọng · So cùng kỳ · Mức chung · Các tháng qua từng năm | Xếp hạng, ma trận khu vực × mặt hàng (xanh mạnh hơn, cam yếu hơn, lệch dưới 4 điểm coi như bằng), bảng tháng × năm | `MarketRank`, `MarketCell`, `MarketHeatCell` |
| Năm nhóm theo thói quen mua · Đại lý lớn, lấy đều · Tạp hóa nhỏ, lấy thưa · Điểm ưa sản phẩm mới · Điểm thất thường · Điểm mới đang tăng · Chu kỳ mua | Nhóm điểm bán tính lại ngày 1 hằng tháng (market-intelligence §2.3) | `Segment`, `SegmentModel.Groups` |
| Nơi còn dư địa · Còn thiếu, bao mỗi tháng · Mở điểm · Tăng tần suất ghé · Áp lực cạnh tranh · Điểm có khả năng thôi mua · Mặt hàng hay lấy cùng nhau | Cơ hội theo xã, cạnh tranh theo tỉnh, khả năng thôi mua kèm 3 lý do, cặp mặt hàng (market-intelligence §2.4–2.7). Không giao cho ai (BR-219) | `CommuneGap`, `CompetitionPressure`, `ChurnScore`, `AffinityPair` |
| Khách thử rồi bỏ · Sản phẩm tốt, cần phủ rộng hơn | Nhận xét sản phẩm mới theo tỷ lệ mua lại và độ phủ (market-intelligence §2.6) | `AdoptionService` |
| Số liệu ngày | Mục menu của Trưởng phòng, Giám sát, Tổng hợp; tab Trong ngày và Báo cáo theo ngày | `/admin/so-lieu-ngay` |
| Phân tích & dẫn chứng · Phát hiện chính (Rủi ro, Cơ hội, Xu hướng, Chuỗi hàng) | Tab mở đầu mục Báo cáo của Trưởng phòng (BR-197) | `/admin/bao-cao/phan-tich`, `AnalysisService` |
| Mua thường xuyên · Mua lại · Chu kỳ · Khách đổi sản phẩm · Thường mua kèm | Độ ưa chuộng sản phẩm trong 90 ngày (BR-196) | `AnalysisService.Preference` |
| Báo cáo theo ngày · Tuần này · Tuần trước · Từ đầu tháng | Nhiều ngày đặt cạnh nhau: bảng từng ngày và bảng chuyên viên × ngày (BR-195) | `/admin/so-lieu-ngay/bao-cao`, `DailyReportService` |
| So tuần trước · Có bán · Điểm mới · Nhập · Triệu đồng · Người | Cột bảng từng ngày: cùng thứ tuần trước (hôm nay so đến cùng giờ); phiếu có bán / phiếu đơn; điểm bán thêm trong ngày; số bao nhận từ nhà phân phối; doanh thu tính triệu đồng; số chuyên viên có ghi phiếu / tổng số | `DailyCell` |
| Số bao · Nhập hàng · Phiếu đơn · Điểm rải · Doanh thu | Số liệu chọn được ở bảng chuyên viên × ngày | `DailyMetric` |
| Hành trình chuyên viên | Mục menu hiện thêm cho người được cấp riêng quyền xem hành trình: mở Kế hoạch tuần để chọn người, rồi vào hồ sơ đúng ngày | `/admin/ke-hoach` |

### Thêm ở M7 Task 7–13 (2026-12-17)
| Hiện trên màn hình | Nghĩa | Trong code |
|---|---|---|
| Kiểm kê · Đối chiếu tháng · Báo cáo mẫu giấy · Chốt sổ | Bốn bước cuối tháng, thanh bước trên đầu các màn | `MonthEndNav` |
| Chưa kiểm kê · Đã kiểm kê · Có chênh lệch · Chờ gửi ký · Chờ chuyên viên ký · Đã ký, chờ duyệt · Đã duyệt | Tình trạng đối chiếu tháng của một chuyên viên | `SettlementRow.Label`, `SettlementStatus` |
| Tồn đầu kỳ · Nhận · Bán · Điều chỉnh · Tồn sổ sách · Tồn kiểm kê · Chênh lệch · Đã điều chỉnh | Cột bảng đối chiếu tháng (số bao) | `MonthlySettlementLine` |
| Tồn đầu kỳ tạm | Đối chiếu tháng trước chưa duyệt nên số đầu kỳ còn có thể đổi | `IsProvisionalOpening` |
| Lập phiếu điều chỉnh · Yêu cầu giải trình · Gửi chuyên viên ký · Duyệt | Nút theo bước trên màn đối chiếu tháng | `SettlementService` |
| Đối chiếu tháng MM/yyyy chờ bạn ký xác nhận | Nhắc trên trang Hôm nay của chuyên viên khi có bản chờ ký | `/field`, `/field/kiem-ke` |
| Đã có bản dấu · Chưa có bản dấu | Đã tải ảnh bản báo cáo bán hàng tháng có chữ ký, đóng dấu (BR-151) | `SignedReport` |
| Báo cáo bán hàng tháng · Danh sách khách hàng tháng | Hai mẫu giấy tự điền (BR-150) | `ExcelExportService.MonthlySales`, `CustomerList` |
| Điểm rải · Lượt ghé · Số lần chăm sóc khách hàng | Số điểm bán có đơn trong ngày; số lần ghé (kể cả không bán); số lần ghé một điểm trong tháng (BR-154) | `PaperSalesDay`, `PaperCustomerRow` |
| Nhận xét thêm (tối đa 3 dòng) | Dòng chuyên viên hoặc văn phòng tự viết ở mục Tình hình thị trường (BR-155) | `MonthlyMarketNote` |
| Điều kiện chốt sổ | Danh sách tick xanh / cảnh báo trước khi chốt (A16) | `CloseChecklist` |
| Đã duyệt nhưng số liệu đã thay đổi | Phiếu sửa sau khi duyệt đối chiếu; phải duyệt lại mới chốt được | `SettlementService.IsStillValidAsync` |
| Dồn cuối tháng · Gấp (lần) | Bình quân 5 ngày làm việc cuối tháng cao hơn `MonthEndSpikeRatio` lần bình quân ngày cả tháng (BR-156); chỉ để xem lại | `MonthEndSpike` |
| Báo cáo tổng hợp tháng · Toàn phòng | Báo cáo gom các phân hiệu (BR-74); dòng cộng tất cả | `MonthSummary` |
| Chốt sổ tháng MM · Mở sổ tháng MM · Lý do mở sổ | Nút A16; mở sổ chỉ Trưởng phòng, bắt buộc lý do (BR-76) | `MonthCloseService` |
| Các tháng đã chốt · Đã mở lại · Tải Excel | Lịch sử chốt sổ, tải file tổng hợp lưu lúc chốt | `MonthClose` |
| Lưu trữ · Đã chốt sổ — số liệu cố định theo ảnh chụp lúc chốt | Kho theo năm → quý → tháng → tuần → ngày (A29); tháng đã chốt đọc từ ảnh chụp | `/admin/luu-tru`, `PeriodArchiveService` |
| Hồ sơ đóng góp · Xã đã đi · Điểm bán mua lại · Chứng từ của kỳ | Bảng bên phải A29 khi bấm một chuyên viên | `RepContribution` |
| Tải gói zip | Gói chứng từ của kỳ kèm danh sách mã băm; kỳ đã niêm phong thì không còn nút này (chỉ Mở trong kho) | `PeriodBundleBuilder` |
| Tháng đã chốt | Chuyên viên xem tháng đã chốt sổ của mình (số lúc chốt, đối chiếu, bản có dấu) | `/field/thang` |

### Thêm ở M7b Task 11–13 (2026-12-17)
| Hiện trên màn hình | Nghĩa | Trong code |
|---|---|---|
| Kho gói lưu trữ có khóa | Vùng cuối A29 và trang `/admin/luu-tru/kho`; chỉ Trưởng phòng, Tổng hợp thấy (BR-165) | `ArchiveService`, `Pages/Admin/LuuTru/Kho` |
| Niêm phong · Niêm phong kỳ này | Mã hóa gói của kỳ đã chốt sổ bằng mật khẩu do Tổng hợp đặt (BR-164) | `ArchiveService.SealAsync` |
| Khóa khôi phục · Tạo kho và in khóa khôi phục · Tôi đã in và cất khóa khôi phục | 24 ký tự in ra giấy cho Trưởng phòng cất giữ, chỉ hiện một lần (BR-166) | `ArchiveVaultService`, `RecoveryKey` |
| Mở gói · Đổi mật khẩu · Quên mật khẩu · Đóng gói | Thao tác trên từng gói; Quên mật khẩu chỉ Trưởng phòng, dùng khóa khôi phục | `ArchiveService` |
| Nguyên vẹn · Bị thay đổi · Đã mở sổ sau khi niêm phong | Trạng thái mã kiểm của gói (kiểm mỗi đêm) / gói của tháng đã mở sổ lại (BR-76) | `ArchivePackageState` |
| Khớp mã kiểm · Không khớp | Từng tệp trong gói so với manifest.json | `ArchiveFile.Ok` |
| Gói đang tạm khóa đến HH:mm | Sai mật khẩu 5 lần liên tiếp, khóa 15 phút (BR-165) | `ArchivePackage.LockedUntil` |
| Đã bán tính đến hết hôm qua | Mốc cắt của A30; thanh phiên tháng tính cả hôm nay (BR-221, 222) | `MarketService.SoldThroughAsync` |

### Thêm 2026-12-19 (đánh giá mặt hàng, công cụ xem bảng)
| Hiện trên màn hình | Nghĩa | Trong code |
|---|---|---|
| Trụ cột · Còn chỗ mở rộng · Nhiều nơi lấy, ít mua lại · Bán yếu · Đang thử · Chưa đủ số liệu | Nhãn đánh giá mặt hàng (BR-223) | `ProductVerdict` |
| Có mặt | % điểm đang hoạt động đã mua trong 90 ngày | `ProductHealthRow.Reach` |
| Nhịp 12 tuần | Đang tăng, giữ mức hay đang giảm, đã loại dao động ngẫu nhiên | `TrendCall` |
| Khả năng lấy | Ước từ các điểm giống điểm này | `ProductHealthService.Rank` |
| Bảng gọn · Bảng thoáng | Hàng thấp để thấy nhiều dòng / hàng cao dễ đọc | `view-tools.js` |
| Phóng to · Thu lại | Một thẻ chiếm cả màn hình | `view-tools.js` |
| Cột | Chọn cột hiện trong bảng | `view-tools.js` |
| Nền dịu · Nền tối · Đường phố · Vệ tinh | Bốn kiểu nền bản đồ | `map-kit.js` |
| Xem lại 8 tuần · Xem lại hôm nay · Về hiện tại | Kéo để xem số liệu đã qua ngay trên bản đồ | `map-kit.js` |
| % so với tuần thường | So với mức trung bình 8 tuần đã hết của chính nơi đó; chỉ dùng khi xem lại | `ops-map.js` |

## 3. Hồ sơ thiếu (trước đây gọi C1..C8)
Giao diện hiện **tên lỗi**, không hiện mã.
| Hiện trên màn hình | Ai phải làm | Mã trong code `ComplianceIssue` |
|---|---|---|
| Thiếu ảnh check-in | Chuyên viên chụp bổ sung | `MissingPhoto` (C1) |
| Sai vị trí, chưa giải trình | Chuyên viên ghi lý do | `LocationUnexplained` (C2) |
| Phiếu nhận hàng chưa đạt | Chuyên viên bổ sung ảnh / Tổng hợp duyệt | `ReceiptPending` (C3) |
| Chưa chốt ngày | Chuyên viên chốt, ký | `DayNotClosed` (C4) |
| Chưa trình kế hoạch tuần | Chuyên viên | `PlanNotSubmitted` (C5) |
| Điểm bán thiếu thông tin | Chuyên viên / Giám sát (SĐT, tọa độ, xác minh, giấy phép) | `OutletIncomplete` (C6) |
| Chưa nộp kiểm kê | Chuyên viên | `StockCountMissing` (C7) |
| Đối chiếu tháng chưa ký / chưa duyệt | Chuyên viên ký, Tổng hợp duyệt | `SettlementOpen` (C8) |
| Chưa có báo cáo có dấu | Chuyên viên / Tổng hợp tải ảnh bản đã ký, đóng dấu (chỉ khi bật `RequireSignedMonthlyReport`, BR-151) | `SignedReportMissing` (C9, thêm ở M7) |

## 4. Đã bỏ khỏi giao diện (quá phức tạp, ít giá trị)
| Bỏ | Lý do | Thay bằng |
|---|---|---|
| Phân nhóm **RFM** (R/F/M 1–5) | Khái niệm marketing, người dùng không hiểu, trùng ý với sức khỏe | **Sức khỏe điểm bán** + giai đoạn |
| Mã KPI **K01..K12** trên màn hình | Khó nhớ | Tên chỉ số đầy đủ |
| Mã màn hình **F1, A23…** trong menu | Chỉ để đối chiếu tài liệu | Tên mục menu |
| Bảng tin "điểm mới" riêng | Trùng với dòng sự kiện trực tiếp | Gộp vào dòng sự kiện của Bản đồ điều hành. M5 làm bảng tin "Điểm mới" ngay trong Bản đồ điểm bán của Giám sát (BR-106, câu hỏi mở 3); dòng sự kiện của Trưởng phòng ở M6 dùng chung nguồn |
| Màn "Luồng hàng" riêng, "Tình trạng số liệu" riêng | Trùng nội dung với màn khác | Thành tab trong Hàng hóa / Hồ sơ cần xử lý |
