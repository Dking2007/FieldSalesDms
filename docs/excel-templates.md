# Mẫu Excel xuất / nhập

Dựng bằng **ClosedXML**, bám đúng bố cục 2 mẫu giấy đang dùng (`paper-reports.md`).
File xem trước bố cục: `design/excel/*.xlsx`, sinh bằng `python design/excel/make_samples.py` (chỉ để duyệt thiết kế, không phải code chạy thật).

## 1. Nguyên tắc chung (mọi file xuất)
| Mục | Quy định |
|---|---|
| Phông | **Times New Roman** (giống văn bản hành chính; Excel/LibreOffice nào cũng có, in ra đủ dấu). Tiêu đề 14 đậm, đầu bảng 11–12 đậm, nội dung 12 |
| Khổ giấy | A4. Báo cáo bán hàng **dọc**, danh sách khách hàng **ngang** (nhiều cột sản phẩm) |
| Lề | Trái 30 mm, phải 15 mm, trên/dưới 20 mm (theo Nghị định 30/2020 về thể thức văn bản) |
| In | Vừa 1 trang bề ngang, kéo dài nhiều trang; **lặp dòng tiêu đề bảng** mỗi trang; chân trang "Trang x/y"; tắt lưới |
| Khung | Viền mảnh đen cho toàn bảng; dòng tiêu đề và dòng tổng nền xám nhạt `#F2F2F2` |
| Số | Định dạng `#,##0` (1.940); tiền đồng, không số lẻ |
| Công thức | Cột **Cộng**, **Thành tiền**, dòng **Tổng cộng** là **công thức Excel** (`SUM`), không phải số chết → sửa tay trên file vẫn tự cộng |
| Điện thoại | Lưu **dạng chữ** để giữ số 0 đầu; hiển thị nhóm `0900 000 001`, máy bàn `0203 3000 001` |
| Cố định | Đóng băng dòng tiêu đề bảng (và cột tên khách ở mẫu 1) |
| Tên file | `BaoCaoBanHang_{MaNV}_{yyyy-MM}.xlsx`, `DanhSachKhachHang_{MaNV}_{yyyy-MM}.xlsx` |

## 2. Mẫu "Báo cáo bán hàng tháng" (1 chuyên viên × 1 tháng)
```
 A           B                   C        D…(n SP)    Cộng   Thành tiền
 CÔNG TY FIELDSALES DMS        |  CỘNG HÒA XÃ HỘI CHỦ NGHĨA VIỆT NAM
 Phòng Thị trường (gạch chân)    |  Độc lập - Tự do - Hạnh phúc (gạch chân)
 Tên nhân viên: …                |  BÁO CÁO BÁN HÀNG: THỊ TRƯỜNG
 Khu vực: …                      |  (Từ ngày … đến ngày …)
 1. Công tác bán hàng hằng ngày
 ┌Ngày tháng┬Khu vực bán hàng┬Điểm rải┬──── SẢN LƯỢNG (BAO) ─────────────┐
 │          │                │        │SP 1│SP 2│…│ Cộng │Thành tiền (đồng)│
 │ 1 dòng / ngày làm việc có phiếu đơn                                    │
 │ Tổng cộng                    =SUM   =SUM …    =SUM    =SUM             │
 2. Tình hình thị trường:  (≤ 3 dòng, BR-155)
                                             Ngày … tháng … năm …
 Xác nhận của trưởng tuyến | Xác nhận nhà phân phối | Người báo cáo
 (Ký, ghi rõ họ tên)       | (Ký, ghi rõ họ tên, đóng dấu) | (Ký, ghi rõ họ tên)
                                                      {Tên chuyên viên}
```
**Lấy số:**
| Cột | Nguồn |
|---|---|
| Ngày | Mỗi `BusinessDate` có ít nhất 1 phiếu đơn; ngày nghỉ không in dòng (tùy chọn `ShowOffDays` in dòng trống ghi "Nghỉ") |
| Khu vực | Tên `SalesArea` của các điểm ghé trong ngày, nối "–", tối đa 2 tên, nhiều hơn ghi "+1" |
| Điểm rải | Số điểm bán **có đơn** (BR-154). Tùy chọn `ShowVisitCount` thêm cột "Lượt ghé" |
| SP … | Tổng số lượng theo sản phẩm, đơn vị bao (cây quy ra bao theo `PackSize`) |
| Thành tiền | Công thức = Σ số lượng × **đơn giá tại ngày bán** (giá lấy từ dòng đơn, không lấy bảng giá hiện tại) |

## 3. Mẫu "Danh sách khách hàng tháng" (1 chuyên viên × 1 tháng)
Đầu bảng 3 tầng, giống mẫu giấy:
```
┌STT┬Tên khách hàng┬──────────── Nội dung ────────────┬Số lần chăm sóc┬─ Sản lượng bán hàng trong tháng (bao) ─┐
│   │              │──── Địa chỉ ────┬ Điện thoại      │ khách hàng    │ SP 1 │ SP 2 │ …                     │
│   │              │Phường/Xã│Tỉnh/TP│                 │               │      │      │                       │
```
- Dòng = điểm bán đang giao cho chuyên viên **hoặc** có phiếu đơn trong tháng, sắp theo `SalesArea` rồi tên.
- **Số lần chăm sóc** = số phiếu đơn trong tháng (kể cả không bán). Dòng cuối "Tổng cộng" bằng công thức.
- Tùy chọn thêm cột (tắt mặc định): Hạng, Giai đoạn vòng đời, Điểm sức khỏe, Ngày mua gần nhất.

## 4. Linh động theo dữ liệu thực tế
Mọi thứ hay đổi để trong **cấu hình**, không cứng trong code:
| Thứ thay đổi | Nằm ở | Ai sửa |
|---|---|---|
| Cột sản phẩm | Sản phẩm **có bán trong kỳ** + sản phẩm có `ShowInReportAlways`; thứ tự theo `SortOrder`; tiêu đề dùng `ShortName` | Giám sát (danh mục sản phẩm) |
| Chữ trên đầu trang, ô ký, khổ giấy, các cột tùy chọn | `ReportTemplate` (JSON, 1 bản mỗi loại báo cáo) | Admin, Bộ phận tổng hợp (A13) |
| Tên đơn vị | `CompanyName` | Admin |

Ví dụ `ReportTemplate` cho báo cáo bán hàng:
```json
{
  "kind": "MonthlySales", "orientation": "portrait",
  "leftHeader": ["{CompanyName}", "Phòng Thị trường"],
  "rightHeader": ["CỘNG HÒA XÃ HỘI CHỦ NGHĨA VIỆT NAM", "Độc lập - Tự do - Hạnh phúc"],
  "title": "BÁO CÁO BÁN HÀNG: THỊ TRƯỜNG",
  "productHeaderPrefix": "SP ",
  "showVisitCount": false, "showOffDays": false, "showAmount": true,
  "signatures": ["Xác nhận của trưởng tuyến", "Xác nhận nhà phân phối", "Người báo cáo"]
}
```
Code dựng file chỉ đọc mẫu này → đổi chữ, thêm/bỏ ô ký, ẩn cột tiền **không cần sửa code**. Có nút "Khôi phục mặc định".

## 5. Nhập Excel (import điểm bán & số liệu cũ)
File mẫu tải từ phần mềm: một dòng tiêu đề, mỗi trường một cột, kèm trang "Hướng dẫn". Phần mềm cũng đọc được file theo **bố cục mẫu 1** (`design/excel/Mau_Nhap_DiemBan.xlsx`, tiêu đề 3 tầng) để chuyên viên chép từ sổ cũ sang.

**Đọc file chịu lỗi (không bắt đúng từng ô):**
1. **Tìm dòng tiêu đề:** quét 20 dòng đầu, dòng nào có ô khớp "tên khách hàng" là tiêu đề; tiêu đề có thể gộp 1–3 tầng.
2. **Nhận cột theo tên, không theo vị trí:** so sánh sau khi bỏ dấu, viết thường, bỏ khoảng trắng; bảng tên gọi khác:
   | Trường | Chấp nhận |
   |---|---|
   | Tên | tên khách hàng, tên kh, khách hàng, tên điểm bán |
   | Phường/Xã | phường/xã, xã, phường, xã/phường |
   | Tỉnh | tỉnh/t.phố, tỉnh, tỉnh/tp |
   | Điện thoại | điện thoại, sđt, số điện thoại, đt |
   | Số lần chăm sóc | số lần chăm sóc…, số lần ghé |
   | Sản phẩm | khớp `Name`, `ShortName` hoặc `Aliases` của sản phẩm; nếu không khớp, lấy gần nhất (khoảng cách sửa ≤ 2 ký tự, hoặc cùng 3 ký tự đầu và 4 ký tự cuối) và **hỏi xác nhận một lần cho cả cột** — ví dụ "Wingoderslim" → Sản phẩm B? |
3. **Dừng đọc** ở dòng "Tổng cộng" hoặc 3 dòng trống liên tiếp.
4. **Chuẩn hóa** (BR-152): số điện thoại; phường/xã khớp danh mục `Commune` (cả tên cũ trước sáp nhập qua bảng `CommuneAlias`); tỉnh.
5. **Xem trước trước khi ghi:** bảng từng dòng với trạng thái **Mới** / **Trùng → gộp vào điểm X** / **Lỗi: lý do**; chỉ ghi khi người dùng bấm "Nhập n dòng hợp lệ". Có file lỗi tải về (dòng lỗi tô đỏ, cột "Lý do").
6. **Số liệu cũ** (số lần chăm sóc, sản lượng tháng) lưu vào `LegacyMonthlySale` — chỉ làm **nền ban đầu** cho thói quen, hạng, chu kỳ (lifecycle.md §1.4) khi điểm bán chưa có đủ 3 đơn trên phần mềm; **không** tính vào doanh số, KPI, tồn kho.

### 5.1 Cột của từng file nạp ban đầu (BR-184)
Trang **Thiết lập › Nạp dữ liệu**, đúng thứ tự dưới đây; bước sau mở khi bước trước đã có dữ liệu. Cột **in đậm** là bắt buộc. Mọi file đều đọc theo cách ở trên: nhận cột theo tên, xem trước, sửa, rồi mới ghi.

| Bước | File | Cột | Khi đã có trong phần mềm |
|---|---|---|---|
| 1 | Phân hiệu và khu vực | **Phân hiệu**, Tỉnh (bắt buộc với phân hiệu mới), Khu vực, Xã, phường phụ trách (cách nhau bằng `;`) | Thêm xã còn thiếu vào khu vực |
| 2 | Nhà phân phối | **Nhà phân phối**, **Phân hiệu**, Địa chỉ kho, Người liên hệ, Điện thoại, Số giấy phép, Hết hạn | Chỉ điền chỗ còn trống. Nơi mới ở "Đang đăng ký", duyệt sau |
| 3 | Sản phẩm và giá | **Mã sản phẩm**, **Tên sản phẩm**, Tên ngắn, Tên gọi khác, Đơn vị, Số bao một cây, **Giá một bao**, Ngày ra mắt | Chỉ đổi giá, có nhật ký |
| 4 | Chuyên viên | **Họ tên**, **Điện thoại**, **Phân hiệu**, Khu vực, Ngày vào làm | Báo lỗi, không ghi đè. Tài khoản mới chưa có mật khẩu, cấp lúc bàn giao máy |
| 5 | Điểm bán cũ | Như trên, mục 5 | Trùng số điện thoại: gộp hoặc thêm riêng |
| 6 | Tồn đầu tại nhà phân phối | **Nhà phân phối**, **Ngày kiểm**, mỗi sản phẩm một cột | Ghi đè số của đúng ngày đó |
| – | Phiếu công ty xuất (nạp lúc nào cũng được) | **Nhà phân phối**, **Ngày xuất**, **Số phiếu**, mỗi sản phẩm một cột | Báo lỗi, không ghi trùng phiếu |

Tồn đầu của chuyên viên làm cùng phần hàng hóa (M2).

## 6. Kiểm thử
- Xuất báo cáo tháng có 3 sản phẩm, 1 sản phẩm không bán → chỉ 2 cột (trừ khi `ShowInReportAlways`).
- Tổng cột Cộng = số lượng phiếu đơn trong tháng; thành tiền dùng giá tại ngày bán.
- Nhập file có tiêu đề lệch dòng, cột đảo thứ tự, "Wingoderslim", số `01220000943` → đọc đúng, đổi `0770000943`, hỏi xác nhận sản phẩm.
- Mở file xuất bằng Excel và LibreOffice: đủ dấu tiếng Việt, in vừa trang.
