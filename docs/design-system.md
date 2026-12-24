# Quy chuẩn thiết kế giao diện

Mục tiêu: **hiện đại, tương phản tốt, dễ đọc tiếng Việt**, dùng lâu không mỏi mắt.

**Tham khảo phong cách:**
- Bảng quản trị hiện đại (Linear, Stripe Dashboard, Shopify Polaris): nền sáng, viền mảnh, chữ rõ, số liệu căn phải.
- Phần mềm bán hàng thực địa và DMS (Salesforce Maps, Badger Maps, các DMS trong nước): luồng ghé điểm bán, bản đồ điểm bán.

Chỉ học bố cục và nguyên tắc, không sao chép thương hiệu hay giao diện của sản phẩm nào.

## 1. Phông chữ
| Dùng cho | Phông | Ghi chú |
|---|---|---|
| Toàn bộ | **Be Vietnam Pro** (400, 600, 700) | Thiết kế riêng cho tiếng Việt, dấu rõ, không chồng dấu. Tự lưu trong `wwwroot/lib/fonts` (LibMan lấy từ `@fontsource/be-vietnam-pro`), không phụ thuộc Google Fonts khi chạy thật |
| Dự phòng | `system-ui, "Segoe UI", Roboto, sans-serif` | |
| Số liệu trong bảng (`.table`, `.num`) | Chữ số 0–9 mượn Segoe UI hoặc Roboto có sẵn trong máy (họ phông `So deu` trong `site.css`); chữ và dấu vẫn là Be Vietnam Pro | Be Vietnam Pro không có bộ chữ số đều bề rộng nên `tabular-nums` một mình không có tác dụng. Máy không có hai phông này (iPhone) hiện như cũ |

**Cỡ chữ**
| Token | Desktop | Mobile | Dùng cho |
|---|---|---|---|
| `--fs-xs` | 12px | 13px | Nhãn phụ, chú thích (không dùng cho nội dung chính) |
| `--fs-sm` | 13px | 14px | Bảng, nội dung phụ |
| `--fs-md` | 14px | **16px** | Nội dung chính |
| `--fs-lg` | 16px | 18px | Tiêu đề thẻ |
| `--fs-xl` | 20px | 22px | Tiêu đề trang |
| `--fs-2xl` | 28px | 28px | Số liệu lớn (KPI, tổng tiền) |

- Độ cao dòng 1.5 cho nội dung, 1.25 cho tiêu đề.
- Không viết HOA cả câu; nhãn nhóm dùng chữ thường, đậm 600.

## 2. Màu sắc (đạt chuẩn tương phản WCAG AA)
| Token | Mã | Dùng cho | Độ tương phản trên nền trắng |
|---|---|---|---|
| `--text` | `#0F172A` | Chữ chính | 17,9 : 1 |
| `--text-2` | `#334155` | Chữ phụ | 10,4 : 1 |
| `--muted` | `#526075` | Chú thích | ≈ 6,4 : 1 |
| `--border` | `#E2E8F0` | Viền | — |
| `--bg` | `#F5F7FA` | Nền trang | — |
| `--surface` | `#FFFFFF` | Thẻ, bảng | — |
| `--primary` | `#1C3F94` (xanh đậm) | Nút chính, liên kết, mục đang chọn | 9,6 : 1 (chữ trắng trên nền này đạt AAA) |
| `--primary-50` | `#EAF0FB` | Nền nhạt của mục đang chọn | — |
| `--navy` | `#0E2148` | Nền thanh menu trái, chip đang chọn | chữ `#C9D3E6` trên nền này 10,5 : 1 |
| `--brand-red` | `#D71920` (đỏ thương hiệu) | Chỉ làm điểm nhấn: vạch mục đang chọn, chấm thông báo, logo. Không dùng cho nút | — |
| `--info` | `#1D4ED8` / nền `#EFF6FF` | Thông tin, liên kết | 6,7 : 1 |
| `--success` | `#047857` / nền `#E7F4EC` (`--success-50`) | Đạt, đã bán | 4,84 : 1 |
| `--warning` | `#B45309` / nền `#FDF0CF` (`--warning-50`) | Cảnh báo. Chữ nhỏ trên nền vàng dùng `--warning-700` `#92400E` | 4,43 : 1 (`--warning-700`: 6,26 : 1) |
| `--danger` | `#B91C1C` / nền `#FDECEC` (`--danger-50`) | Lỗi, không bán, thiếu | 5,66 : 1 |

**Quy tắc**
- Trạng thái **không chỉ dựa vào màu**: luôn kèm chữ hoặc biểu tượng (ví dụ "Không bán" chứ không chỉ một chấm đỏ).
- Ô tô màu theo mức (ma trận KPI, tồn kho): **nền nhạt + chữ đậm cùng tông**, không dùng chữ trắng trên nền màu trung bình.

  | Mức | Nền | Chữ |
  |---|---|---|
  | ≥ 100 | `#A7F3D0` | `#064E3B` |
  | 85–99 | `#D1FAE5` | `#065F46` |
  | 70–84 | `#FEF3C7` | `#78350F` |
  | 55–69 | `#FED7AA` | `#7C2D12` |
  | < 55 | `#FECACA` | `#7F1D1D` |

- **Hạng điểm bán:** 💎 Kim cương `#0E7490` · Vàng `#B7791F` · Bạc `#64748B` · Đồng `#9A4D24`. Biểu tượng trên bản đồ có viền trắng 2px để nổi trên nền bản đồ.

## 3. Khoảng cách, bo góc, đổ bóng
- Lưới 4px. Khoảng cách thường dùng: 4, 8, 12, 16, 24, 32.
- Bo góc chỉ có bốn mức:
  - `--r-sm` 6px: nhãn, ô nhỏ;
  - `--r-md` 10px: ô nhập, nút;
  - `--r-lg` 14px: thẻ, nút lớn trên mobile;
  - `--r-full`: chip, hình tròn.
- Đổ bóng chỉ có ba mức: `--shadow` (thẻ, rất nhẹ), `--shadow-2` (menu thả, thẻ khi rê chuột), `--shadow-3` (hộp thoại). Không viết bóng riêng cho từng màn.
- Viền 1px `--border` để phân tách vùng, `--border-2` `#CDD3DC` cho viền đậm hơn, `--line-2` `#EEF2F6` cho đường kẻ giữa các hàng; ít dùng nền xám đậm.

## 4. Biểu tượng
- Dùng **bộ icon nét Lucide** (SVG, nét 2px), lấy qua LibMan. **Không dùng emoji** trong giao diện thật, vì emoji hiển thị khác nhau giữa các điện thoại.
- Cỡ icon: 16px trong bảng, 20px trong menu, 24px trên thanh điều hướng mobile.
- Icon luôn đi kèm chữ, trừ các nút quen thuộc (đóng, tìm kiếm); nút chỉ có icon phải có `aria-label`.

## 5. Thành phần chính
| Thành phần | Quy chuẩn |
|---|---|
| Nút chính | Nền `--primary`, chữ trắng 600. Cao 40px (desktop), **52px** (mobile) |
| Nút phụ | Nền trắng, viền `--border`, chữ `--text` |
| Huy hiệu trạng thái | Nền nhạt + chữ đậm cùng tông, bo tròn, chữ 12–13px 600 |
| Bảng | Tiêu đề cột chữ `--muted` 600; số căn phải, `tabular-nums`; hàng cao 40px; dòng nổi bật khi rê chuột; tiêu đề cố định khi cuộn |
| Thẻ số liệu (KPI) | Nhãn nhỏ phía trên, số lớn 28px 700, dòng so sánh ▲▼ có màu + chữ |
| Thanh bên (desktop) | Theo mục 6i (2026-12-22): cùng màu nền xám nhạt, biểu tượng một màu, mục đang chọn là ô trắng viền mảnh |
| Thanh điều hướng (mobile) | 4 mục, icon 24px + chữ 12px, mục đang chọn màu `--primary` |
| Ô nhập | Cao 44px (mobile 48px), viền 1px, khi focus có viền `--primary` + vòng sáng 3px |
| Focus bàn phím | Luôn có `:focus-visible` rõ ràng, không được tắt outline |

## 6. Mobile cho chuyên viên (người ít rành công nghệ)
- Chữ nội dung ≥ 16px; vùng chạm ≥ 48 × 48px; khoảng cách giữa các nút ≥ 8px.
- Mỗi màn hình **một hành động chính**, nút chính cố định ở đáy màn hình.
- Tương phản cao khi đứng ngoài nắng: không dùng chữ xám nhạt cho thông tin quan trọng.
- Phản hồi tức thì sau mỗi thao tác: lưu xong hiện "Đã lưu ✓" 2 giây; mất mạng hiện dải màu vàng "Đang chờ gửi".

## 6a. Logo & nền thương hiệu
- Logo là một biểu tượng SVG chung (`wwwroot/img/logo-mark.svg`), nền trong suốt, nét sắc ở mọi cỡ. Khi triển khai có thể thay bằng logo của đơn vị dùng phần mềm.
- Chỗ dùng: sidebar 38 px (ô nền xám nhạt `#E9E9E9` vì ảnh hiện tại có nền xám), màn đăng nhập 84–120 px, favicon, icon PWA. Không kéo méo, không đổi màu.
- **Nền động** (màn đăng nhập điện thoại và máy tính): nền xanh đậm `#0A1A45 → #143A8C` (theo màu chính), 3 đốm màu mờ đỏ `#D7141A` / xanh / xanh lá trôi chậm (14 s), **đường đồng mức địa hình** trôi chậm (60 s, gợi bản đồ thị trường) và lưới chấm mờ; logo đặt trên thẻ trắng bo góc. Chỉ CSS, tắt khi giảm chuyển động.

## 6a2. Biểu tượng bản đồ (kiểu "cờ tỷ phú")
Không dùng chấm tròn. Mỗi loại đơn vị là một **quân cờ hình khối 2.5D** có bóng đổ (vẽ SVG, `maps.js → bsToken`):

| Đơn vị | Hình | Màu |
|---|---|---|
| Phân hiệu | Tòa nhà nhiều tầng | Theo % so cùng kỳ (xanh từ 97%, cam 85–96%, đỏ dưới 85%, như chú thích bản mẫu); tên, % và số bao nằm ở nhãn có đường dẫn (6h), vòng quanh to theo sản lượng |
| Khu vực bán hàng | Cụm 2 nhà | Như trên |
| Chuyên viên | Quân cờ | Xanh = đang hoạt động (có vòng sóng), cam = im lặng, xám = > 2 giờ |
| Tạp hóa / cửa hàng | Nhà mái dốc có mái hiên sọc | **Màu mái = sức khỏe điểm bán** |
| Đại lý cấp 2 | Nhà 2 tầng có biển | Như trên |
| Nhà phân phối | Kho mái vòm, cửa cuốn | Xanh đậm |

- Số thứ tự ghé / "Mới" / "!" hiện thành huy hiệu tròn trên nóc.
- **Rê chuột** → thẻ xem nhanh dạng ngang: ảnh mặt tiền (ảnh check-in gần nhất) bên trái, tên, loại, sức khỏe, lần ghé gần nhất, chu kỳ mua, lượng lấy; thẻ tự lật lên/xuống để không bị khung bản đồ cắt. **Bấm** → đi sâu hoặc mở hồ sơ.
- Rê chuột vào quân cờ: nhấc lên 4 px + phóng 1,14 lần; điểm đang xem nhún nhẹ.

## 6b. Tương tác & chuyển động
| Thành phần | Hành vi |
|---|---|
| Menu con | Mục menu gộp nhiều màn → hàng tab ngay dưới thanh trên; quy trình nhiều bước (Cuối tháng) hiện dạng **các bước đánh số** |
| Đường dẫn | Mọi trang đi sâu có thanh đường dẫn bấm được (navigation.md) |
| Sidebar | Nút `‹` thu gọn còn cột icon 68 px; hover icon hiện **tooltip** tên mục; nhớ lựa chọn (localStorage); dưới 900 px ẩn hẳn, mở bằng nút menu |
| Thẻ (card) | Nút `⌄` ở tiêu đề để **thu/mở**; nhớ theo trang khi làm thật |
| Nút | Hover: sáng hơn + nổi 1 px + bóng; nhấn: thu nhỏ 3%; viền focus 2 px màu chính khi dùng bàn phím |
| Chip, dòng bảng | Hover nền xám nhạt; dòng được chọn nền xanh nhạt |
| Chuyển màn | Cùng nhóm: trượt ngang theo thứ tự tab; khác nhóm: hiện dần 0,26 s. Thẻ không tự trồi lên từng cái |
| Vạch chọn | Tab, nút chọn, menu trái: vạch trượt từ mục cũ sang mục mới |
| Danh sách sắp lại | Dòng cũ trượt tới chỗ mới, dòng mới hiện ra (phiếu đơn, KPI, sự kiện trực tiếp) |
| Mở hồ sơ | Ảnh đại diện bay từ bảng vào đầu hồ sơ (View Transitions; trình duyệt cũ đổi màn như thường) |
| Hành trình | Đường vẽ dần theo thứ tự điểm đã đến; quân cờ chạy tới điểm mới rồi thẻ ảnh mới hiện |
| Số liệu | Chạy từ **giá trị đang có** tới giá trị mới trong 0,65 s, tô xanh thoáng qua khi đổi |
| Thanh tiến độ | Dài dần từ trái trong 0,7 s |
| Bản đồ trực tiếp | Chấm mới nhấp nháy lan tỏa; sự kiện mới trượt vào đầu danh sách |
| Camera check-in | Khung ngắm "thở" nhẹ; nút chụp co lại khi bấm |
| Lưu | Nút hiện vòng quay khi đang gửi, rồi chuyển xanh "Đã lưu" 1,1 s, giữ nguyên bề rộng. Bản thật: CSS theo class `htmx-request` của htmx, không cần JS |
| Thay đổi chưa lưu | Màn có nhiều ô sửa cùng lúc (Cấu hình, Phân quyền) không có nút Lưu trên đầu; khi có thay đổi, **thanh tối trượt lên ở chân trang**: "N thay đổi chưa lưu", ô lý do (ghi nhật ký), Hủy, Lưu. Hủy trả mọi ô về giá trị cũ |
| Thiếu thông tin | Ô thiếu rung ngang nhẹ 0,3 s, viền cam, con trỏ đặt vào ô. Không dùng hộp thoại `prompt`/`alert` |
| Bỏ, khóa | Việc đảo ngược được (bỏ quyền cấp riêng, tạm khóa tài khoản) làm ngay, không hỏi lại; thông báo có nút **Hoàn tác** trong 6 s, rê chuột thì dừng đếm. Dòng bị bỏ thu gọn dần để dòng dưới trượt lên |
| Dòng vừa lưu (htmx) | Phần cũ mờ đi 120 ms (`swap:120ms`), dòng mới hiện dần và nền thoáng xanh 1,4 s (class `saved`) |
- **Nguyên tắc:** trong phần nội dung chỉ động khi có thứ đổi (vị trí, số liệu, trạng thái), không thêm độ trễ giả. Chuyển động trang trí chỉ nằm ở **nền** và chân menu trái (mục 6f). Mẫu: `design/parts/motion.js`, `motion.css`.
- Thời lượng 120–350 ms (biểu đồ, đường đi tối đa 900 ms), chỉ động `transform`/`opacity` (mượt trên máy yếu).
- **Nhịp dùng chung** (biến CSS ở `motion.css` và `site.css`): `--dur-1` 120 ms (bấm, rời đi), `--dur-2` 200 ms (hiện ra), `--dur-3` 320 ms (trượt, đổi chỗ), `--dur-4` 480 ms (tô sáng); `--ease` vào nhanh chậm dần, `--ease-exit` rời đi tăng tốc. Rời đi luôn nhanh hơn vào. Văn phòng dùng nhịp gọn; chỉ khoảnh khắc thành công (dấu tích) được nảy nhẹ. **Tắt hết** khi hệ điều hành bật giảm chuyển động (`prefers-reduced-motion`).
- Làm thật bằng CSS + vài dòng JS trong `site.js`; **không thêm thư viện animation**. htmx: dùng class `htmx-added`/`htmx-settling` để hiện dần phần mới tải.

## 6c. Khi dữ liệu nhiều (giữ màn hình gọn)
| Quy tắc | Cách làm |
|---|---|
| **Tóm tắt trước, chi tiết sau** | Mỗi trang mở ra chỉ thấy dải ô số + top 5–10; "Xem tất cả (n)" mới mở danh sách đầy đủ |
| **Nhóm và thu gọn** | Danh sách dài nhóm theo phân hiệu / khu vực / kỳ; nhóm mặc định **đóng**, tiêu đề nhóm ghi số dòng và tổng |
| **Cây thời gian** | Chỉ mở năm và quý hiện tại; tuần và ngày chỉ hiện khi bấm vào tháng |
| **Phân trang phía máy chủ** | 25 dòng/trang (htmx tải trang tiếp), không bao giờ tải cả bảng; bảng > 200 dòng có ô tìm nhanh |
| **Lọc bằng chip** | Bộ lọc hay dùng là chip bấm được ngay trên bảng; bộ lọc đang bật hiện thành hàng chip có nút ×; "Lưu bộ lọc" cho người dùng |
| **Ẩn dòng 0 / rỗng** | Mặc định ẩn dòng toàn số 0, có công tắc "Hiện tất cả" |
| **Mật độ** | Công tắc Thoáng / Gọn (dòng 44 px / 34 px) |
| **Chọn cột** | Bảng nhiều cột cho ẩn/hiện cột, nhớ theo người dùng |
| **Bản đồ** | Nhiều điểm thì **gom cụm** (số trong vòng), phóng to mới tách |
| **Đầu bảng dính** | Tiêu đề bảng và cột tên dính khi cuộn |

## 7. Khả năng truy cập & chất lượng
- Mọi cặp chữ/nền đạt tối thiểu **4,5 : 1** (chữ lớn ≥ 3 : 1).
- Hỗ trợ phóng chữ 200% không vỡ bố cục.
- Có `prefers-reduced-motion`: tắt hiệu ứng nhấp nháy và chuyển động.
- Chế độ tối: **chưa làm trong MVP**; mọi màu khai báo bằng biến CSS để thêm sau dễ dàng.

## 6c. Bổ sung 2026-12-14 (lần 3)
| Thành phần | Quy định |
|---|---|
| **Bộ chọn phạm vi** | (đổi 2026-12-19) Phân hiệu là bộ lọc chính của trang: **hàng chip** dùng chung `_BranchFilter.cshtml`, chip đầu ghi "Tất cả phân hiệu" (lọc theo tỉnh: "Tất cả tỉnh"), giữ các bộ lọc khác. Đứng trong hàng lọc có từ ba điều kiện, trong cột hẹp hoặc là ô của biểu mẫu: **ô chọn**. Tên cấp và dòng cộng ghi "Toàn phòng". |
| **Thả xuống thường** | Mọi nút `chọn ▾` mở danh sách lựa chọn, dấu ✓ ở mục đang chọn; Esc hoặc bấm ra ngoài để đóng. |
| **Bảng chỉ số nổi trên bản đồ** | Góc trên trái bản đồ điều hành: tên cấp đang xem, giá trị trung bình, thanh phân bố tốt / cần theo dõi / yếu, mục "Cần chú ý nhất" và "Tốt nhất" (bấm để đi sâu). Khung bản đồ chừa lề cho bảng này. |
| **Tô theo chỉ số** | Nút chuyển trên bản đồ: % so cùng kỳ · Tăng trưởng · Điểm có nguy cơ · Phủ Sản phẩm B. Màu quân cờ, số trên quân cờ, chú giải và xếp hạng bên phải đổi theo. |
| **Khung bản đồ** | Luôn chừa lề (trên ≥ 70 px, dưới ≥ 40 px; thêm chỗ cho thanh phát lại) để quân cờ và nhãn không bị cắt mép. |
| **Phản hồi nút** | Thao tác xong hiện thông báo nhỏ góc dưới phải 3 giây. Thao tác không lùi được (chốt sổ, khóa tài khoản, từ chối, trả lại) phải qua hộp xác nhận, nút đỏ. |
| **Tên lớp CSS** | Không dùng chung tên lớp cho hai thành phần khác nhau (lỗi đã gặp: `.sel` vừa là nút thả xuống vừa là dòng bảng đang chọn; `.seg`). |

## 6d. Bổ sung 2026-12-14 (lần 4)
| Thành phần | Quy định |
|---|---|
| **Khung quản lý cố định** | Mọi màn văn phòng cùng một khung cao bằng cửa sổ (trừ đầu trang). Menu trái và thanh trên đứng yên, tab phụ dính ở trên, **chỉ nội dung cuộn bên trong**. Đổi màn tự cuộn về đầu. Khung không phình ra hay co lại theo độ dài nội dung. |
| **Ít chữ, nhiều số** | Chú thích dài (> 22 ký tự) trong tiêu đề thẻ hiện thành biểu tượng (i), rê chuột mới đọc. Dòng phụ chỉ giữ số và ngày. Ô số liệu: nhãn ngắn + số lớn + thanh tỷ lệ. |
| **Ô số làm bộ lọc** | Hàng ô tình trạng (Tất cả, Ổn định, Cần chú ý, Sắp mất, Quá hạn ghé, Chưa xác minh, Mới): số lớn tô màu, thanh tỷ lệ; bấm để lọc, viền màu khi đang chọn. Thay cho dãy chip chữ. |
| **Cây khu vực trên bản đồ** | Bảng nổi góc trái: tìm kiếm → Phân hiệu → Huyện → Xã (kèm chuyên viên phụ trách, số điểm, thanh tỷ lệ ổn định/cần chú ý/sắp mất). Bấm để lọc và phóng tới vùng đó; thu gọn được. Dùng thay cho chip từng chuyên viên — đủ chỗ cho 30 người. |
| **Thanh công cụ bản đồ** | Góc trên phải: Tất cả / Tạp hóa / Đại lý và các nút biểu tượng bật lớp (vùng phụ trách, chuyên viên, nhà phân phối, gom cụm, bỏ lọc), rê chuột hiện tên. |

## Màu và biểu tượng mặt hàng (2026-12-15)
| Mặt hàng | Màu | Biểu tượng |
|---|---|---|
| Sản phẩm A | `#1F4FBF` | Chiếc lá |
| Sản phẩm E | `#C68600` | Sóng nước |
| Sản phẩm F | `#C2281D` | Nhịp cầu |
| Sản phẩm B | `#0E8F7C` | Ba nét mảnh |

- Một mặt hàng **một màu, một biểu tượng** ở mọi màn; lọc bớt hay đổi thứ tự không làm đổi màu. Bốn màu đã kiểm: mọi cặp phân biệt được kể cả với người mù màu, đủ tương phản trên nền trắng.
- Biểu tượng là ô vuông bo góc, nền đặc, nét trắng; dùng cạnh tên ở cỡ 22–36 px. Vỏ bao là hình vẽ minh họa, thay bằng ảnh bao thật khi công ty cung cấp.
- Chữ và con số luôn dùng màu chữ, không dùng màu mặt hàng.
- Số đã bán là cột đặc; **dự kiến** là cột gạch chéo viền cùng màu; **cùng kỳ năm trước** là vạch ngang đen. So mạnh yếu dùng cặp xanh – xám – cam, luôn kèm số.
- Logo công ty giữ nguyên.

## Menu trái, nền trang và màu theo chặng (2026-12-15)
**Biểu tượng menu** (`parts/icons.svg`, mã `n-*`): hình đặc hai tông, trắng trên ô vuông 32 px bo 10 px, nền ô chuyển sắc. Mỗi ô một màu, trong một vai trò không trùng màu; cùng nhóm việc thì cùng màu ở mọi vai trò (Số liệu ngày luôn xanh ngọc lam, Thiết lập luôn xám xanh, con người luôn tím, hàng hóa và nhà phân phối luôn vàng hổ phách, báo cáo luôn hồng). Màu: blue `#6A9BFA→#2A5BD7`, cyan `#4CC7DC→#0F7F9C`, green `#4CCB97→#128360`, violet `#A595F8→#6A51D8`, amber `#F7BD55→#C4760F`, rose `#F58AA3→#C93A61`, orange `#FA9F73→#D2541F`, slate `#9FAFC9→#5A6C8C`. Nút trong trang vẫn dùng biểu tượng nét mảnh; không dùng ô màu ngoài menu. *(Thay bằng mục 6i từ 2026-12-22: biểu tượng một màu, không ô màu.)*

**Nền trang** (bản cũ), kiểu ở `scene.css`. *(Bỏ từ 2026-12-22, xem mục 6i.)*

| Hình | Vẽ gì | Nằm ở đâu |
|---|---|---|
| `route.svg` | Nhà máy, xe tải, kho nhà phân phối, chuyên viên đi xe máy, tạp hóa, nối bằng một con đường | Chân menu trái, tự thu từ trên xuống khi menu dài |

Bản cũ dùng nền sáng `#F2F7F3` với ba quầng màu ở ba góc. Nền không chuyển động, không in ra giấy; khu điện thoại `/field` không dùng.

**Số liệu mẫu chỉ có một nguồn** (`parts/data.js`). Màn nào cũng đọc từ `BS`, không gõ tay số tổng: sản lượng theo ngày `BS.mk.q`, tháng 11 `BS.nov`, phiếu nhận `BS.LOTS`, hồ sơ thiếu `BS.miss`. "So cùng kỳ" luôn là so với **cùng ngày năm trước**.

**Màu theo chặng hàng**: công ty xuất `#3A5BB0`, chuyên viên nhập `#0F8F7E`, bán cho điểm `#C2410C` (đã kiểm phân biệt được với người mù màu). Màu sản phẩm chỉ dùng trong thanh chia theo sản phẩm. Không tô màu theo từng chuyên viên.

**Mật độ số**: mỗi khối một số chính, nhiều nhất ba số cạnh nhau; cột số căn phải, chữ số đều bề rộng; số phụ và "từ bao nhiêu thành bao nhiêu" để trong ô nổi hoặc Excel.

## Lớp chuyển động trong bản chạy thật (2026-12-18)
Làm bằng `site.css` + một khối trong `site.js`, không thêm thư viện. Những chỗ bản mẫu chưa nói:
- **Khung cố định chỉ từ 901 px:** `body.office` cao bằng cửa sổ, chỉ `main.content` cuộn; hàng tab (`.subnav` con trực tiếp của nội dung) dính trên đầu. Dưới 900 px trang cuộn như thường, menu là ngăn kéo mở bằng nút menu, Esc hoặc bấm nền để đóng.
- **Menu thu gọn không có hiệu ứng đổi bề rộng** (chỉ động transform/opacity): bấm `‹` là cột 68 px hiện ngay. Lựa chọn lưu ở `localStorage` (`bs-side-mini`) và gắn trước khi vẽ trang để menu không nhảy.
- **Đầu bảng dính** chỉ khi bảng vừa khung (không cuộn ngang); bảng rộng hơn khung vẫn cuộn ngang như cũ, tiêu đề không dính.
- **Thông báo nhỏ dùng chung:** câu "đã lưu" của máy chủ (`TempData["Ok"]`) hiện thành thông báo góc dưới phải; phản hồi htmx gửi header `HX-Trigger: {"bs-toast": "…"}` (`PageModel.Toast`).
- **Hoàn tác chỉ gắn vào thao tác đã có thao tác ngược trên máy chủ:** Bỏ quyền cấp riêng → Cấp riêng lại đúng việc, hạn, lý do cũ; Tạm khóa tài khoản → Mở khóa (máy đã bị đăng xuất thì vẫn phải đăng nhập lại). Form khai báo `data-undo-url` + `data-undo-fields`.
- **Thanh "thay đổi chưa lưu"** (`form[data-dirty-bar]`) dùng ở Phân quyền và Trọng số KPI. Cấu hình vẫn sửa từng dòng (Sửa → Lưu, dòng vừa lưu thoáng xanh) vì mỗi mục lưu và ghi nhật ký riêng.
- **Việc cần làm (Giám sát)** là màn hai cột: trái các nhóm việc, phải hồ sơ nhanh của điểm bán đang chọn (dùng lại phần xem nhanh của Danh sách điểm bán); dưới 1100 px một cột.
- Ảnh phiếu hoặc mặt tiền không mở được thì hiện ô biểu tượng trung tính, không hiện ảnh vỡ.

## Khung trang văn phòng theo mẫu (2026-12-18)
- Hàng tab của trang (và bốn bước cuối tháng) nằm ngay dưới thanh trên cùng, trên tiêu đề trang; tab đang mở gạch dưới màu chính.
- Nút việc của cả trang (Xuất Excel, Đăng ký, Trình chiếu…) đặt bên phải tiêu đề, cùng hàng với chọn kỳ; nút phụ viền xám, nút chính nền xanh đậm.
- Người trong danh sách có ô chữ viết tắt tròn cạnh tên; xám khi chưa hoạt động hay chưa có dữ liệu, vàng khi cần để ý.
- Chữ văn phòng 14 px theo mục 1. Màn TV: nhãn "Trực tiếp", đồng hồ giữa, chọn phân hiệu bằng chip trên bản đồ.
## Khu điện thoại theo bản mẫu (2026-12-18)
Làm bằng `site.css` (khối `mockup parity: field` cuối tệp) và `_FieldLayout`, không thêm thư viện. Những chỗ bản mẫu chưa nói:
- **Đầu trang trắng**, ba kiểu: trang con có "‹ Tên trang trước" (`ViewData["Back"]`, `["BackText"]`), trang chính có dòng nhỏ phía trên (`["Kicker"]`), dòng phụ luôn nằm dưới tiêu đề. Tên người dùng không hiện ở đầu trang; trang Tôi hiện chữ viết tắt tên.
- **Nút chính cố định ở đáy** (`.f-foot`): trang con thay chỗ thanh dưới; năm trang chính (Hôm nay, Điểm bán, Phiếu đơn, Hàng, Tôi) giữ thanh dưới, nút nằm ngay trên.
- **Dải "chờ gửi"** nằm sát mép trên, trên đầu trang, vàng; có lỗi thì đỏ.
- **"Đã lưu" trên nút** giữ 2 giây ở điện thoại (văn phòng 1,1 giây).
- **Thông báo bắt buộc đọc** hiện thành tấm trượt từ dưới lên trên nền mờ.
- **Ô màu mặt hàng** dùng mã sản phẩm làm khóa màu cho mặt hàng ngoài bốn mặt hàng chính, để lọc hay đổi thứ tự không đổi màu.
## Văn phòng theo bản mẫu, vòng 2 (2026-12-18)
- **Thanh trên:** ô tìm nhanh bên trái (bấm hoặc Ctrl/⌘ K mở hộp tìm giữa màn, gõ không dấu, ↑ ↓ Enter, Esc đóng; kết quả chia nhóm Điểm bán, Chuyên viên, Nhà phân phối, Phiếu nhận, Màn hình), phiên tháng ở giữa, chuông bên phải. Chuông chỉ liệt kê nhóm việc đang chờ kèm số, bấm là tới trang đó; không có "đánh dấu đã đọc" vì không có thông báo riêng. Dưới 900 px ô tìm thu còn nút biểu tượng.
- **Tổng quan:** câu đầu là dự kiến cuối tháng so cùng kỳ (xanh ≥ 100%, cam 90–99%, đỏ dưới 90%), cạnh hai thanh Năm nay / Năm trước (phần đã qua đậm, phần còn lại sọc). Sản phẩm 12 tuần là hàng biểu đồ nhỏ cùng thang, một trục.
- **Sơ đồ luồng hàng:** tồn đầu kỳ (xám), nhận từ nhà phân phối (`#0F8F7E`) → từng phân hiệu (xanh đậm) → bán cho điểm bán (`#C2410C`), còn trên tay (xám xanh); điều chỉnh chỉ hiện khi có. Di chuột vào dải hiện số bao.
- **Đội ngũ:** cột 7 ngày là cột nhỏ không trục, ngày hôm nay đậm; bấm một cột mở hành trình đúng ngày đó.
- **Mẫu giấy:** bản xem trên màn là tờ giấy trắng chữ có chân, đầu trang và ô ký lấy từ Mẫu báo cáo; nút In chỉ in tờ giấy.

**Đợt 2 (2026-12-18).** Phần thêm cho khu điện thoại nằm ở `wwwroot/css/field.css`, chỉ `_FieldLayout` tải. Những chỗ quyết định thêm:
- **Ảnh nhỏ điểm bán** trong các danh sách (50×40, bo 8): ảnh mặt tiền chụp trên điện thoại (`/photos/{id}/thumb`, tải khi cuộn tới); chưa có ảnh thì ô xám có biểu tượng cửa hàng. Trạng thái (Đã bán, Không bán, Chưa ghé) chỉ còn ở nhãn bên phải.
- **Dải tháng** ở Hôm nay ("Tháng 12 · Đã bán … bao, tháng 11 cùng ngày …") và thẻ hai dòng ở Tôi (có % so với tháng trước): cùng nguồn số với Kết quả của tôi; không có thanh tiến độ vì không có chỉ tiêu (BR-114).
- **Màn camera** phủ kín, nền đen: nút đóng, viên vị trí (lấy một lần lúc mở phiếu, không theo dõi liên tục), khung ngắm, dấu xem trước đúng chữ sẽ in lên ảnh, nút chụp tròn 72 px. Chưa có thanh nhận diện hàng (giai đoạn 2), không có nút đổi camera (BR-161 chỉ dùng camera sau).
- **Màn Đã lưu**: dòng "Tên điểm, tổng tiền", sơ đồ đường đi hôm nay vẽ bằng SVG từ tọa độ các điểm đã ghé (xanh bán, đỏ không bán, chấm to là điểm vừa ghé, vòng rỗng là điểm tiếp theo), **không có bản đồ nền**; số trong ngày; thẻ "Điểm tiếp theo" là điểm chưa ghé đầu tiên trong danh sách Hôm nay. Mất mạng thì chỉ hiện hai nút như cũ.
- **Hồ sơ điểm bán**: cột số bao 4 lần mua gần nhất (lần cuối màu đậm), quá chu kỳ quen thì vạch đứt cam "chưa lấy"; dòng "Giấy phép bán lẻ" (thiếu, hết hạn, còn ≤ 30 ngày thì chữ cam). Không có nút "Chỉ đường" (cần bản đồ ngoài) và "Đổi ảnh".
- **Kế hoạch tuần** có danh sách "Nên ghé tuần này" (5 điểm đầu, kèm tổng số) lấy từ cùng hàm gợi ý ghé của kế hoạch ngày, nhãn là giai đoạn điểm bán.
## Bố cục trang văn phòng trong code (2026-12-18)
- `_AdminLayout.cshtml` có ba vùng tùy chọn: `Tabs` (hàng tab trên tiêu đề), `Tools` (nút, chọn kỳ bên phải tiêu đề), phần thân. Trang mới dùng ba vùng này, không tự vẽ thanh công cụ riêng. Nút dạng liên kết đơn giản có thể khai bằng `ViewData[PageChrome.Actions]`.
- Ô tìm Ctrl K chỉ có một: hộp tìm giữa màn (`QuickSearchService`, `/admin/tim`). Ô tròn chữ viết tắt tên chỉ có một lớp `.ava` (partial `_Avatar` hoặc `TeamMember.InitialsOf`).
- Màu và vỏ bao sản phẩm lấy từ `ProductLook` (`Color`, `Mark`, `Pack`); sản phẩm chưa có trong bảng thì lấy màu theo thứ tự danh mục. Không dùng `ChartPalette.Of(i)` cho sản phẩm.
- Biểu đồ nhỏ trong ô số (đường 12 kỳ, cột, thanh đạt) lấy từ `MiniChart`, là SVG sinh ở máy chủ, không cần Chart.js.
## Hiệu ứng rê chuột và bấm đi sâu ở văn phòng (2026-12-19)
- **Ô gợi ý `data-tt`**: một bộ duy nhất trong `site.js`, chỉ chạy ở văn phòng. Viết `data-tt="Dòng đầu|dòng 2|dòng 3"` (dòng đầu đậm), kiểu chữ theo `.vtip`. Chỗ cũ còn `title`, `<title>` trong SVG hay `role="img" aria-label` thì tự chuyển sang ô này; trên bản đồ Leaflet không dùng (bản đồ có thẻ riêng). Trang mới viết `data-tt`, không viết `title`.
- **Bản đồ Điều hành**: tên phân hiệu, khu vực in ngay dưới chấm; rê chuột hiện thẻ `omap-tip` (tên, loại, mức, sản lượng, so cùng kỳ, thanh, "Bấm để đi sâu"); điểm bán thì thẻ lấy từ `/admin/diem-ban/the/{id}`. Bản đồ tự vẽ lại khi khung đổi cỡ (`bsMapFit`), ví dụ lúc thu gọn menu trái.
- **Ô số, cột, hàng bấm được** khi có trang đi sâu và người xem mở được trang đó. Không có quyền thì vẫn hiện số, chỉ bỏ liên kết, không để người dùng gặp trang "Không có quyền" (có test dò liên kết cho Giám sát và Tổng hợp).
- **Biểu đồ Chart.js** dùng chung `charts.js`: gợi ý theo cả cột dọc, vạch đứt dọc theo chuột, `hrefs` để bấm từng nhãn đi sâu.
- **Cột xếp được**: tiêu đề bảng có `data-sortable` (thêm `="asc"` nếu bấm lần đầu xếp tăng) thì bấm để xếp, đọc được số kiểu Việt.
- **Lưới một cột** viết `minmax(0,1fr)`, không viết `1fr`, để bảng rộng cuộn trong thẻ, không đẩy cả trang rộng ra ở 820 và 1100 px.
- **Trống dữ liệu** luôn nói điều gì sẽ hiện và khi nào (bản đồ Trực tiếp chưa có ai; Số liệu ngày hôm nay chưa có phiếu thì có liên kết sang ngày làm việc trước).
- **Từng người so cùng kỳ năm trước** (Báo cáo theo chuyên viên): thanh đạt so với cả kỳ năm trước, vạch đen là phần thời gian đã qua; chỉ để thấy xu hướng, không phải mức phải đạt (BR-114). **Truy xuất hàng**: cột nhỏ mỗi ngày, lên là xuất cho chuyên viên, xuống là chuyên viên nhận, thang căn bậc hai để ngày ít vẫn thấy.

## Điện thoại, đăng nhập, TV: hoàn thiện (2026-12-19)
- **Bàn phím ảo** (`field.js`): đang gõ thì ẩn thanh dưới, ô đang gõ luôn nằm trên nút cố định `.f-foot`. Biểu mẫu thường khóa nút gửi ngay lần bấm đầu.
- **Thẻ "đang ở gần"**: hôm nay đã lập phiếu ở điểm đó thì thẻ xanh lá "Đã lập phiếu ở đây lúc HH:mm", nút **Xem** (không mời lập phiếu lần nữa).
- **Phiếu đơn**: thẻ điểm bán gọn như mẫu (tên, "Sửa" góc phải, chủ · số điện thoại bấm gọi, dòng vị trí trong thẻ); lý do không bán có biểu tượng; không bán thì ẩn "Tổng tiền".
- **Camera**: mọi chỗ chụp trong `/field` (phiếu đơn, điểm mới, báo đóng cửa, bổ sung) dùng chung màn camera phủ kín.
- **Trống**: khối `.f-empty-box` (biểu tượng, một dòng đậm, một dòng giải thích).
- **Hover** chỉ áp dụng cho máy có chuột; trên điện thoại nút viền không "dính" màu sau khi chạm.
- **Đăng nhập** (`auth.css`): máy tính là thẻ hai cột (trái thương hiệu, phải biểu mẫu); ô nhập có biểu tượng. Tên trong ứng dụng xác thực là "FieldSales".
- **TV** (`tv.css`): bảng công cụ nổi trên bản đồ (Bản đồ/Vệ tinh, lớp bản đồ, Bay theo việc mới, Toàn cảnh), chú giải và phím tắt ở mép dưới bản đồ, nút phóng to góc phải dưới; nút đầu trang "Toàn màn hình"; phím F = toàn cảnh; bảng "Vừa xảy ra" có ảnh nhỏ và lọc Tất cả/Bán/Nhập hàng/Không bán.

## 6f. Chuyển trang êm, nền động và căn chỉnh (2026-12-19)
- **Chuyển trang êm** (`wwwroot/js/soft-nav.js`, chỉ văn phòng): bấm menu, tab, kỳ, bộ lọc, dòng bảng hay nút lưu thì chỉ thay phần nội dung; menu, thanh trên, nền đứng yên. Trang vẫn do máy chủ vẽ, lỗi mạng hoặc tắt JS thì mở như thường.
  - Cùng một màn (chỉ đổi kỳ, bộ lọc, số trong đường dẫn): giữ nguyên chỗ đang cuộn, chỉ thay thẻ có số khác. Sang màn khác: về đầu trang. Nút quay lại: về đúng chỗ cũ.
  - Script của trang chuyển hướng bằng `bsGo(url)`, không dùng `location.href`; nghe sự kiện trên `window`/`document` thì thêm `{ signal: window.bsPage?.signal }` để tự gỡ khi rời trang. Bản đồ, biểu đồ dựng lại khi nghe `bs:page`.
  - Form nằm ngoài `#content` muốn chạy êm thì thêm `data-soft`. Tải tệp vẫn tải như thường.
- **Nền động:** quầng sáng trôi chậm, đường đồng mức sau nội dung; chân menu trái có con đường với xe tải, xe máy chạy từ nhà máy tới cửa hàng (`_RouteScene.cshtml`). Chỉ động `transform`/`opacity`, không nhận chuột, dừng khi máy bật "giảm chuyển động". *(Bỏ từ 2026-12-22, xem mục 6i.)*
- **Ô ngày, ô tháng** hiện 19/12/2026, Tháng 12/2026 dù trình duyệt để tiếng Anh (`data-vi` do `site.js` điền); bấm đâu trong ô cũng mở lịch.
- **Bảng:** cột số và cột ngày canh phải thì tiêu đề cũng canh phải (`text-end`); con số không gãy dòng; dòng "Cộng" cùng lề với cột. Danh sách dài trong thẻ cuộn riêng, đầu bảng dính.
- **Tên lớp CSS:** lớp ngắn dùng cho thẻ bấm phải kèm tên thẻ (`a.pm`) để không dính sang bảng cùng tên.

## 6g. Công cụ xem bảng, rê chuột và mức thu phóng (2026-12-19)
- **Bảng gọn / Bảng thoáng** (nút ở thanh trên): hàng cao 45 px thay vì 61,5 px, nhớ theo trình duyệt. Gắn lớp `dense` trước khi vẽ nên không nháy.
- **Rê vào thẻ** hiện cụm nút nhỏ: *Cột* (bảng từ 6 cột, nhớ theo từng bảng) và *Phóng to* (phím F, Esc để thu). Phóng to giữ nguyên biểu đồ, bản đồ, chỗ đang cuộn.
- **Bảng nhiều số:** rê vào ô thì sáng cả hàng và cột; hàng sáng phủ nhẹ, không che màu ô. Tiêu đề sắp xếp được bằng bàn phím.
- **Chuyển động khi rê:** chỉ `transform`, `opacity`, dưới 0,2 giây; tắt khi máy bật "giảm chuyển động" hoặc không có chuột.
- **Tải trước:** dừng chuột 90 ms trên menu, tab, kỳ, mặt hàng thì tải sẵn trang đó, giữ 8 giây.
- **Mức thu phóng phải kiểm:** 50, 67, 80, 100, 125, 150, 200%. Không tràn ngang, số không gãy dòng.
- **Nhãn đánh giá** luôn có biểu tượng kèm chữ: cúp (Trụ cột), tia sáng (Còn chỗ mở rộng), vòng lặp (ít mua lại), mắt (Bán yếu), lửa (Đang thử), dấu hỏi (Chưa đủ số liệu).

## 6h. Bộ đồ bản đồ dùng chung (2026-12-21)
Học cách trình bày từ kho mã mở "God's Eye View" (bilawalsidhu/gods-eye-view), chỉ lấy ý, không chép mã. **Lấy:** nền lùi lại cho số liệu nổi lên, nhãn có đường dẫn tự né nhau, khung ngắm nơi đang xem, thanh điều khiển kiểu kính nằm trên bản đồ, kéo để xem lại theo thời gian. **Không lấy:** quả địa cầu 3D, kiểu màn hình giám sát, màu xanh neon, dữ liệu máy bay, vệ tinh. Màu của mình: xanh Mẫu và vàng lá thuốc.

Mọi bản đồ văn phòng dựng bằng `wwwroot/js/map-kit.js` (`bsMap`), trang nào có bản đồ thì nạp file này trước script của trang:
- **Nền** (`bsMap.create`): Nền dịu (mặc định), Nền tối, Đường phố, Vệ tinh. Dịu và tối là cùng một nền đường phố đổi màu bằng CSS, không thêm nhà cung cấp hay khóa. Nhớ theo trình duyệt. Trình chiếu TV có nút riêng.
- **Nhãn** (`bsMap.labels`): tên, số chính, số phụ trong một thẻ, nối với hình bằng đường gấp khúc; tự chọn phía trống, không đè nhau, không đè hình. Màu nhãn luôn trùng màu hình và dòng ở bảng bên.
- **Khung ngắm** (lớp `aim`): bốn góc vàng khép quanh nơi đang rê hoặc đang mở; các nơi khác mờ đi. Rê dòng ở bảng thì sáng trên bản đồ và ngược lại. Điểm bán đang nằm trong cụm thì khung hiện đúng vị trí của nó, bản đồ không tự di chuyển.
- **Thanh tua** (`bsMap.timeline`): người xem tự kéo hoặc bấm phát, không tự chạy; "Về hiện tại" để thoát. Điều hành: 8 tuần đã hết, % so với mức trung bình 8 tuần của chính nơi đó (ghi rõ "so với tuần thường", khác với % so cùng kỳ). Trực tiếp: hôm nay theo từng nửa giờ, chỉ ẩn bớt việc đến sau.
- Nhãn và thanh tua không được che nhau ở 768, 1024, 1229, 1536 px. Giảm chuyển động: khung ngắm, sóng lan và số chạy đều tắt.
- **Chưa làm:** đường hàng đi từ nhà máy tới nhà phân phối, vì chưa có tọa độ nhà máy và kho. Không tự đặt vị trí.


## 6i. Giao diện văn phòng kiểu dashboard cao cấp, trung tính (2026-12-22)
Người dùng bỏ kiểu cũ vì nhìn hoạt hình, rồi chê bản trung tính đầu tiên quá đơn sơ. Bản này theo lối các mẫu dashboard SaaS trên Figma. Kiểu nằm ở `wwwroot/css/ui.css`, nạp sau `site.css` và đè lên quy tắc cũ.
- **Menu trái (từ 2026-12-23, học theo mẫu Conceptzilla và Decko trên Dribbble):** nền xám xanh rất nhạt chuyển dịu (`#F8FAFD` → `#F1F4F9`, quầng xanh nhẹ góc trên), viền phải `#E4E8F0`. Mục đang chọn là thẻ trắng nổi nhẹ, chữ `--primary-700`, vạch trái 3 px màu chính. Rê chuột: nền trắng mờ. Người dùng ở chân menu là một thẻ trắng bo 14 px. Mỗi mục có ô biểu tượng 30 px tô theo nhóm việc (xem **Màu nhóm việc**). Số việc đang chờ là nhãn đỏ nhạt (`#FEE4E2`/`#B42318`); ở mục đang chọn thành nhãn màu chính.
- **Thu / mở menu:** máy tính: nút tròn 28 px nằm trên mép phải menu, cùng một chỗ dù menu mở hay thu gọn, vùng bấm rộng hơn hình 8 px mỗi phía, có chú thích "Thu gọn menu" / "Mở rộng menu". Màn hẹp (dưới 900 px): menu là ngăn kéo, có nút ✕ ở đầu ngăn; bấm nền tối hoặc Esc cũng đóng. Nút "Bảng gọn" trên thanh trên dùng hình bảng có dòng (không dùng hình ≡ để khỏi nhầm với nút menu) và ẩn ở màn hẹp.
- **Thẻ gợi ý trên bản đồ (`map-kit.js`):** mọi thẻ hiện khi rê chuột lên quân cờ đều xem trọn được. Sau khi mở, đo thẻ thật; thử phía đã chọn, phía đối diện, phải, trái; trượt theo trục còn lại để nằm trong khung và né các thanh nổi (nút phóng to, đổi nền, thanh tua, hàng lọc, bảng khu vực); không che chính quân cờ. Thẻ bị trượt thì ẩn mũi nhọn.
- **Màu nhóm việc (`NavMenu.Tile`, `NavMenu.Chip`, `NavMenu.ChipOf`):** mỗi nhóm việc một màu, dùng ở ba chỗ: ô biểu tượng trên menu, ô 46 px cạnh tiêu đề trang (lấy theo mục menu đang mở), ô 34 px trên thẻ số (lấy theo nhóm mà con số thuộc về). Màu chỉ để nhận ra loại việc, không mang nghĩa tốt xấu. Không dùng màu nhóm cho số liệu hay trạng thái. Bảng màu (hình / nền): xanh dương `#2563EB`/`#EAF1FF` = Điều hành, việc cần làm; xanh lơ `#0284C7`/`#E6F4FB` = Số liệu ngày; xanh ngọc `#0D9488`/`#E3F6F3` = Thị trường, sản phẩm; tím `#7C3AED`/`#F1ECFE` = Đội ngũ, chuyên viên; vàng cam `#D97706`/`#FEF3E2` = Hàng hóa, nhà phân phối, cuối tháng; hồng `#DB2777`/`#FDEBF3` = Báo cáo, doanh thu; cam `#EA580C`/`#FFEFE6` = Điểm bán; xám `#64748B`/`#EEF1F6` = Thiết lập, lưu trữ, nhật ký. Màn hẹp (dưới 900 px) bỏ ô cạnh tiêu đề; dưới 600 px bỏ ô trên thẻ số.
- **Nền:** `--bg` `#F6F8FC`, hai quầng sáng tĩnh rất nhẹ ở mép trên (xanh chàm, xanh ngọc). Không chuyển động, không hình minh họa.
- **Thẻ:** bo 16 px, viền `#E6E9F0`, bóng hai tầng mềm; thẻ bấm được thì đậm bóng khi rê chuột, không nhảy. Thẻ số: nhãn 12,5 px đậm 600 màu `--muted`, số 30 px chữ sát (-0,03em).
- **Bảng:** đầu cột nền `#F8FAFC`, chữ 12 px in hoa nhẹ; dòng rê chuột `#F6F8FD`.
- **Nút:** nút chính chuyển sắc `#3A62E6` → `#2F55D4`, có vệt sáng trên 1 px. Nút phụ (`btn-outline-primary`) là nút trắng viền xám chữ đậm, không còn viền xanh. Ô nhập bo 10 px, focus có vòng sáng 4 px `--primary-50`.
- **Chip lọc và nút chọn đoạn:** chip đang chọn nền `#EEF2FF`, viền `#C7D2FE`, chữ `#2443AE`. Nút chọn đoạn (`.seg`) kiểu iOS: rãnh xám, mục đang chọn là ô trắng có bóng.
- **Màu:** chữ `#101828` / `#344054` / `#5D6B82`; màu chính `--primary` `#2F55D4`. Màu trạng thái giữ như mục 2.
- **Đăng nhập:** khối thương hiệu cùng kiểu thẻ số chính (chuyển sắc xanh chính); trên máy tính, quanh thẻ là nền `--bg`. Bỏ lá bay, vệt màu, đường đồng mức.
- **Đã bỏ:** nền động, lá bay, cảnh đường giao hàng ở chân menu, nút nhảy khi rê chuột, làm mờ nền sau hàng tab.
- **Nâng cấp theo các mẫu dashboard bán hàng trên Dribbble (2026-12-23):**
  - Đầu trang: từ 1200 px, tiêu đề bên trái, nút và chọn kỳ bên phải trên cùng một hàng.
  - Dải số chính (`.figs`): thành các thẻ rời. Thẻ đầu (số chính của trang) tô chuyển sắc xanh chính `#4F7BF7` → `#2F55D4` → `#2443AE`, chữ trắng, ô biểu tượng trắng trong. Thẻ "Đang xem" ở Thị trường cùng kiểu.
  - % tăng giảm (`MiniChart.Delta`): phần dấu và số nằm trong viên nhãn (`.dp`): tăng nền xanh lá nhạt, giảm nền đỏ nhạt. Chữ "so ..." để thường bên cạnh. Vẫn có dấu ▲▼ và chữ ẩn cho máy đọc, không chỉ dựa vào màu.
  - Thẻ bảng: tiêu đề có đường kẻ dưới.
  - Biểu đồ "Tất cả mặt hàng" (Thị trường, phiên tháng) dùng màu chính `#2F55D4` thay xanh than cũ `#1C3F94`.
  - Biểu đồ: `wwwroot/js/chart-theme.js` (nạp ngay sau Chart.js) đặt kiểu chung: phông trang, chữ xám, lưới rất nhạt, không viền trục, cột bo đầu 6 px (cột chồng 2 px), chú thích dạng chấm, khung gợi ý màu mực. Tháng không có số dự kiến để trống chứ không ghi 0, để cột đã bán được bo đầu.
- **Mượt:** phông Be Vietnam Pro (400, 600, 700; latin và tiếng Việt) tải sẵn trong `_Head` để chữ không nhảy khi trang vừa mở. Đo ở 1440 px: mọi trang trong menu của ba vai trò văn phòng có độ xô lệch bố cục (CLS) dưới 0,05.
