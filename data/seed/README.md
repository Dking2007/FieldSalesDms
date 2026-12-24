# Danh mục địa bàn (tỉnh, xã/phường)

Ba tệp trong thư mục này được chép theo phần mềm khi phát hành (thư mục `seed/` cạnh `FieldSalesDms.Web.dll`) và được nạp bằng `GeoImportService`:
khi CSDL chưa có tỉnh nào, lúc khởi động; hoặc khi người có quyền sửa danh mục (mặc định Trưởng phòng, Giám sát) bấm **Nạp lại danh mục địa bàn** ở Cấu hình → Địa bàn (`/admin/catalog/communes`).
Dò theo mã nên nạp lại nhiều lần không nhân đôi; dòng sai được báo lại kèm số dòng, các dòng khác vẫn nạp.

**Không tự bịa dữ liệu.** Danh sách tỉnh, xã thật do Phòng Thị trường lấy từ danh mục và mã số đơn vị hành chính chính thức (bản áp dụng từ 01/07/2025, sau sắp xếp) cho các tỉnh phòng phụ trách. Cách làm: `docs/runbook.md` mục 17.
Khi chưa có danh sách thật, bộ dữ liệu mẫu (`seed-demo`, chỉ chạy ở máy phát triển) tự tạo vài xã mã `DEMO01…` có chữ "(demo)" ở Lạng Sơn. Các xã đó không bao giờ dùng cho bản vận hành.

## Định dạng
- UTF-8, dấu phẩy, dòng đầu là tiêu đề (bị bỏ qua khi nạp). Tên có dấu phẩy thì đặt trong ngoặc kép.
- Mã giữ nguyên số 0 ở đầu (mở bằng Excel thì đặt cột mã là kiểu Văn bản trước khi dán, rồi lưu "CSV UTF-8").

### `provinces.csv` (đã có đủ 34 tỉnh, thành phố)
```
code,name
```

### `communes.csv`: mỗi xã, phường, đặc khu một dòng
| Cột | Nghĩa |
|---|---|
| `code` | Mã xã theo danh mục chính thức (5 chữ số) |
| `name` | Tên đầy đủ, có chữ Xã / Phường / Đặc khu |
| `province_code` | Mã tỉnh, phải có trong `provinces.csv` |

Mẫu (hai dòng dưới chỉ là **ví dụ cách viết**, mã và tên không có thật, **không chép vào tệp**):
```
code,name,province_code
VD001,Xã Ví Dụ Một (ví dụ),20
VD002,"Phường Ví Dụ Hai (ví dụ, tên có dấu phẩy)",20
```

### `commune_aliases.csv`: tên cũ trước sắp xếp, để khớp sổ sách cũ (không bắt buộc)
| Cột | Nghĩa |
|---|---|
| `commune_code` | Mã xã mới, phải có trong `communes.csv` |
| `old_name` | Tên xã cũ đã nhập vào xã mới |
| `old_district` | Huyện cũ (để phân biệt hai xã cũ trùng tên), có thể để trống |

Mẫu (chỉ là **ví dụ**, không chép vào tệp):
```
commune_code,old_name,old_district
VD001,Xã Cũ Một (ví dụ),Huyện Cũ (ví dụ)
VD001,Xã Cũ Hai (ví dụ),
```
