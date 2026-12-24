<p align="center">
  <img src="docs/images/banner.svg" width="100%" alt="Luồng dữ liệu: nhân viên dùng điện thoại lập phiếu đơn, nhận hàng, chốt ngày; máy chủ ASP.NET Core và PostgreSQL áp quy tắc nghiệp vụ; văn phòng xem bản đồ điều hành, thị trường, KPI và báo cáo">
</p>

<p align="center"><img src="docs/images/logo.svg" width="72" alt="Logo FieldSales DMS"></p>

<h1 align="center">FieldSales DMS</h1>

<p align="center">
  <b>Phần mềm quản lý doanh số và giám sát thị trường cho đội bán hàng đi tuyến.</b><br>
  Nhân viên ghi phiếu trên điện thoại ngay tại điểm bán; văn phòng thấy doanh số, tồn kho và điểm bán trên bản đồ theo thời gian thực.
</p>

<p align="center">
  <a href="https://github.com/Dking2007/FieldSalesDms/actions/workflows/ci.yml"><img alt="CI" src="https://github.com/Dking2007/FieldSalesDms/actions/workflows/ci.yml/badge.svg?branch=main"></a>
  <a href="LICENSE"><img alt="Giấy phép MIT" src="https://img.shields.io/badge/gi%E1%BA%A5y%20ph%C3%A9p-MIT-green"></a>
  <img alt=".NET 10" src="https://img.shields.io/badge/.NET-10-512BD4">
  <img alt="PostgreSQL 16" src="https://img.shields.io/badge/PostgreSQL-16-336791">
  <img alt="htmx" src="https://img.shields.io/badge/htmx-Razor%20Pages-3D72D7">
</p>

<p align="center">
  <a href="https://dking2007.github.io/FieldSalesDms/"><b>Trang giới thiệu</b></a> ·
  <a href="https://fieldsales-dms-demo.onrender.com"><b>Dùng thử trực tuyến</b></a> ·
  <a href="#ảnh-màn-hình"><b>Ảnh màn hình</b></a> ·
  <a href="#tài-liệu"><b>Tài liệu</b></a> ·
  <a href="#mình-muốn-xin-góp-ý"><b>Góp ý</b></a>
</p>

<p align="center">
  <img src="docs/images/hero.png" width="100%" alt="Màn Điều hành trên máy tính với bản đồ các phân hiệu, màn Thị trường phía sau, và hai màn điện thoại: trang chủ của nhân viên và danh sách điểm nên ghé hôm nay">
</p>

Dự án cá nhân, chia sẻ để học hỏi và xin góp ý. **Tên công ty, sản phẩm, người và mọi số liệu đều là dữ liệu giả.**
Phần mềm viết cho một phòng bán hàng khoảng 30 nhân viên đi thị trường ở nhiều tỉnh: mỗi người phụ trách một khu vực,
tự nhập hàng từ nhà phân phối rồi bán lại cho các tạp hóa, đại lý.

[Bài toán](#bài-toán) · [Người dùng](#người-dùng) · [Giải pháp](#giải-pháp) · [Tính năng](#tính-năng-chính) ·
[Ảnh màn hình](#ảnh-màn-hình) · [Kiến trúc](#kiến-trúc) · [Dùng thử](#dùng-thử-nhanh) · [Tự dựng bản demo](#tự-dựng-bản-demo-render--neon) ·
[Cài đặt](#cài-đặt-trên-máy) · [Kiểm thử](#kiểm-thử) · [Giới hạn](#giới-hạn) · [Tài liệu](#tài-liệu) · [Góp ý](#mình-muốn-xin-góp-ý) · [Giấy phép](#giấy-phép)

## Bài toán

1. **Sổ sách giấy, cuối tháng mới biết số.** Nhân viên ghi tay đơn hàng, cuối tháng nộp sổ; văn phòng mất nhiều ngày cộng
   lại và không biết giữa tháng ai đang bán chậm, tỉnh nào đang tụt.
2. **Không biết hàng đang nằm ở đâu.** Hàng đã lấy từ nhà phân phối, đã bán ra, còn trên tay từng người: không ai nắm chắc,
   chỉ biết khi kiểm kê.
3. **Điểm bán chỉ nằm trong trí nhớ.** Tạp hóa nào lâu không lấy hàng, điểm nào đóng cửa, điểm mới mở ở đâu: người nghỉ
   việc là mất theo.
4. **Báo cáo theo mẫu giấy tốn công.** Mỗi tháng làm lại bảng tính bằng tay để ký, đóng dấu.

## Người dùng

| Vai trò | Thiết bị | Cần gì | Phần mềm đáp ứng bằng |
|---|---|---|---|
| **Nhân viên bán hàng** | Điện thoại | Ghi đơn nhanh tại điểm bán, biết hôm nay nên ghé đâu | Phiếu đơn có GPS và ảnh chụp trực tiếp; danh sách *Nên ghé hôm nay* theo thói quen mua; chốt ngày; vẫn ghi được khi mạng yếu |
| **Kỹ thuật & Giám sát** | Máy tính | Giữ danh mục sạch, xác minh điểm mới | Danh mục sản phẩm, giá, nhà phân phối; bản đồ điểm bán theo khu vực; hàng chờ xác minh điểm mới |
| **Trưởng phòng** | Máy tính | Thấy ngay chỗ nào đang chậm để xử lý | Bản đồ điều hành đi sâu tỉnh → khu vực → người → điểm; so cùng kỳ; dự báo hết tháng; KPI và xếp loại |
| **Bộ phận tổng hợp** | Máy tính | Quyết toán tháng đúng, có chứng từ | Kiểm tra chứng từ, quyết toán, xuất Excel đúng mẫu giấy, chốt sổ, lưu trữ có khóa |

## Giải pháp

Mỗi tháng là một **phiên**: Chuẩn bị → Nhận phiên → Chạy phiên → Quyết toán, chốt sổ. Trong phiên, mọi phiếu nhân viên
gửi lên được tính ngay vào tồn kho (FIFO), doanh số và các bản đồ của văn phòng.

| Điểm nổi bật | Cơ chế cụ thể |
|---|---|
| Một nguồn sự thật cho nghiệp vụ | Gần 200 quy tắc `BR-xx` trong [business-rules.md](docs/business-rules.md); mỗi quy tắc có ít nhất một test mang mã đó |
| Ai thấy gì là do quyền | Mọi truy vấn nghiệp vụ đi qua `ScopeService`: nhân viên chỉ thấy khu vực mình, giám sát thấy phân hiệu mình |
| Không sửa lén được chứng từ | Chứng từ không xóa cứng, sửa có lý do; nhật ký nối chuỗi băm, có lệnh kiểm tra |
| Điện thoại nhẹ | Khu `/field` không tải thư viện nặng, nút cao ≥ 48 px, kiểm ở bề rộng 360 px; phiếu ghi khi mất mạng được gửi lại sau |
| Không phụ thuộc Internet | Thư viện giao diện có sẵn trong repo, chạy được trong mạng nội bộ |
| Không theo dõi nhân viên | Không lấy GPS liên tục, vị trí chỉ lấy khi lập phiếu; nhân viên phải đọc và bấm đồng ý màn giải thích vị trí |

## Tính năng chính

| Việc cần làm | Phần mềm có |
|---|---|
| Bán hàng tại điểm | Phiếu đơn theo điểm bán, gợi ý số lượng theo lần mua trước, ảnh chụp trực tiếp, kiểm khoảng cách GPS tới điểm |
| Nhận và giữ hàng | Phiếu nhận hàng từ nhà phân phối (chờ duyệt), tồn trên tay theo FIFO, cảnh báo sắp hết, kiểm kê cuối tháng |
| Điểm bán | Bản đồ, hồ sơ từng điểm, hạng và giai đoạn (mới, ổn định, nguy cơ, đóng cửa), đề xuất điểm nên ghé, xác minh điểm mới |
| Kế hoạch | Kế hoạch tuần theo xã, sao chép tuần trước, giám sát duyệt |
| Điều hành | Bản đồ điều hành, so cùng kỳ, dự báo hết kỳ, trình chiếu TV, theo dõi trực tiếp trong ngày |
| Thị trường | Xu hướng theo sản phẩm, phân nhóm điểm bán, khả năng thôi mua, độ phủ sản phẩm mới |
| Đội ngũ | KPI có trọng số, xếp loại, so sánh theo tỉnh |
| Cuối tháng | Quyết toán, báo cáo theo mẫu giấy (Excel, ClosedXML), chốt sổ, lưu trữ có khóa |
| An toàn | Đăng nhập bằng số điện thoại, xác thực hai lớp bắt buộc cho văn phòng, xem và đăng xuất từng máy, giới hạn tần suất, CSP có nonce |

## Ảnh màn hình

<table>
  <tr>
    <th width="50%">Trưởng phòng mở <i>Điều hành</i>: tỉnh nào đang chậm so với cùng kỳ</th>
    <th width="50%">Tổng quan: dự báo hết tháng, bảng theo phân hiệu, cảnh báo</th>
  </tr>
  <tr>
    <td><img src="docs/images/dieu-hanh.png" width="100%" alt="Màn Điều hành với các ô số, bản đồ các tỉnh tô màu theo phần trăm so cùng kỳ và danh sách phân hiệu chậm nhất"></td>
    <td><img src="docs/images/tong-quan.png" width="100%" alt="Màn Tổng quan với câu dự báo hết tháng, các ô sản lượng, doanh thu, điểm có đơn và bảng theo phân hiệu"></td>
  </tr>
  <tr>
    <th>Thị trường: xu hướng theo sản phẩm và kỳ</th>
    <th>Chuỗi hàng: từ nhà phân phối tới tay nhân viên rồi ra điểm bán</th>
  </tr>
  <tr>
    <td><img src="docs/images/thi-truong.png" width="100%" alt="Màn Thị trường với biểu đồ cột theo tháng và thẻ từng sản phẩm"></td>
    <td><img src="docs/images/chuoi-hang.png" width="100%" alt="Màn Chuỗi hàng với các khối số lượng theo từng chặng"></td>
  </tr>
  <tr>
    <th>Giám sát xem bản đồ điểm bán theo khu vực</th>
    <th>Trực tiếp trong ngày: ai đang ở đâu, đã bán bao nhiêu</th>
  </tr>
  <tr>
    <td><img src="docs/images/ban-do-diem-ban.png" width="100%" alt="Bản đồ điểm bán với cây khu vực, các ô số tình trạng và danh sách điểm trong khung"></td>
    <td><img src="docs/images/truc-tiep.png" width="100%" alt="Màn Trực tiếp với bản đồ và danh sách nhân viên trong ngày"></td>
  </tr>
  <tr>
    <th>Đội ngũ: KPI, so cùng kỳ, 7 ngày gần nhất</th>
    <th>Phiên tháng: hướng xử lý và tiến độ</th>
  </tr>
  <tr>
    <td><img src="docs/images/doi-ngu.png" width="100%" alt="Màn Đội ngũ với dòng từng nhân viên, thanh so cùng kỳ và cột 7 ngày"></td>
    <td><img src="docs/images/phien-thang.png" width="100%" alt="Màn Phiên tháng với các bước và việc cần làm"></td>
  </tr>
  <tr>
    <th>Tổng hợp kiểm kê và quyết toán cuối tháng</th>
    <th>Đăng nhập (bản demo có nút vào thử từng vai trò)</th>
  </tr>
  <tr>
    <td><img src="docs/images/cuoi-thang.png" width="100%" alt="Màn Cuối tháng với biểu đồ kiểm kê và bảng chênh lệch"></td>
    <td><img src="docs/images/dang-nhap.png" width="100%" alt="Trang đăng nhập với các nút vào thử Trưởng phòng, Giám sát, Tổng hợp, Nhân viên"></td>
  </tr>
</table>

<p align="center">
  <img src="docs/images/dt-trang-chu.png" width="180" alt="Trang chủ trên điện thoại">
  <img src="docs/images/dt-phieu-don.png" width="180" alt="Chọn điểm bán để lập phiếu đơn">
  <img src="docs/images/dt-diem-ban.png" width="180" alt="Danh sách điểm bán trên điện thoại">
  <img src="docs/images/dt-hang.png" width="180" alt="Hàng trên tay trên điện thoại">
  <br><sub>Bản điện thoại của nhân viên: trang chủ, phiếu đơn, điểm bán, hàng trên tay</sub>
</p>

<sub>Mọi ảnh chụp từ <a href="https://fieldsales-dms-demo.onrender.com">bản demo trực tuyến</a> (dữ liệu giả, đặt lại mỗi đêm nên số liệu có thể khác một chút).</sub>

## Kiến trúc

Một ứng dụng web duy nhất, render phía máy chủ, không SPA, không bước build JavaScript.

```
src/FieldSalesDms.Web/
  Pages/Field/        Khu điện thoại (nhân viên)          Pages/Admin/   Khu văn phòng
  Services/           Nghiệp vụ: tồn kho, phiếu, KPI, thị trường, phiên tháng, quyền (ScopeService)
  Data/               EF Core, migrations, dữ liệu khởi tạo
  Jobs/               Việc chạy nền ban đêm (tổng hợp số liệu, phân nhóm, kiểm nhật ký)
  Endpoints/          API nhỏ cho điện thoại (gửi phiếu khi có mạng lại)
tests/FieldSalesDms.Tests/   Test theo giai đoạn M1…M8, PostgreSQL thật qua Testcontainers
```

| Lớp | Công nghệ | Vì sao chọn |
|---|---|---|
| Giao diện | Razor Pages + htmx + Bootstrap 5 | Trang nhẹ cho điện thoại cũ, một ngôn ngữ cho cả đội |
| Bản đồ, biểu đồ | Leaflet, Chart.js | Nhẹ, chạy offline với ảnh nền tự chọn |
| Dữ liệu | EF Core + PostgreSQL 16 | Giao dịch chắc chắn cho tồn kho, `jsonb` cho trường tùy biến |
| Đăng nhập | ASP.NET Core Identity | Số điện thoại + mật khẩu, TOTP, phiên lưu trong CSDL |
| Excel | ClosedXML | Xuất đúng bố cục mẫu giấy |
| Kiểm thử | xUnit + Testcontainers | Test trên PostgreSQL thật, không giả lập CSDL |

Cố ý **không dùng**: Blazor, SPA, MediatR, AutoMapper, Repository pattern, npm build. Chi tiết: [architecture.md](docs/architecture.md).

## Dùng thử nhanh

Bản demo trực tuyến: **https://fieldsales-dms-demo.onrender.com**. Ở trang đăng nhập, bấm một vai trò để vào thử:

| Vai trò | Số điện thoại | Mật khẩu |
|---|---|---|
| Trưởng phòng | 0911000001 | demo12345 |
| Giám sát | 0911000002 | demo12345 |
| Tổng hợp | 0911000003 | demo12345 |
| Nhân viên (mở trên điện thoại cho đúng giao diện) | 0911000004 | demo12345 |

- Máy chủ miễn phí ngủ khi không có ai dùng: lần đầu mở có thể chờ 30–60 giây.
- Dữ liệu tự đặt lại mỗi đêm. Bản demo khóa đổi mật khẩu, bật hai lớp, sửa người dùng và quyền để không ai làm hỏng tài khoản chung.

## Tự dựng bản demo (Render + Neon)

Miễn phí, không cần thẻ. Repo đã có sẵn [`Dockerfile`](Dockerfile), [`render.yaml`](render.yaml) và lịch nạp lại dữ liệu
[`demo-reset.yml`](.github/workflows/demo-reset.yml).

1. **Neon** ([neon.tech](https://neon.tech)): tạo project PostgreSQL 16. Bấm *Connect*, chọn dạng **.NET**, chép chuỗi kết nối
   (`Host=...;Database=...;Username=...;Password=...;SSL Mode=VerifyFull`).
2. **Nạp dữ liệu**: trong repo GitHub, vào *Settings → Secrets and variables → Actions*, thêm secret `DEMO_DATABASE_URL` là chuỗi
   trên. Vào *Actions → Demo reset → Run workflow*; khoảng 2 phút là xong. Sau đó workflow tự chạy mỗi đêm.
3. **Render** ([render.com](https://render.com)): *New → Blueprint*, chọn repo. Render đọc `render.yaml` và hỏi
   `ConnectionStrings__Default`: dán cùng chuỗi kết nối. Chờ build xong là có địa chỉ `https://<tên>.onrender.com`.

Chạy thử đúng ảnh đó trên máy:
```bash
docker build -t fieldsales .
docker run --rm -e ConnectionStrings__Default="<chuỗi kết nối>" -e Demo__Enabled=true -e Demo__Public=true fieldsales seed-demo --reset
docker run -p 8080:8080 -e ConnectionStrings__Default="<chuỗi kết nối>" -e Demo__Enabled=true -e Demo__Public=true fieldsales
```

## Cài đặt trên máy

Cần .NET SDK 10 và Docker.
```bash
docker compose -f docker-compose.dev.yml up -d
cd src/FieldSalesDms.Web
dotnet user-secrets set "ConnectionStrings:Default" "Host=localhost;Database=fieldsalesdms;Username=fieldsales;Password=chi-dung-tren-may-dev"
dotnet user-secrets set "Seed:AdminPhone" "<số điện thoại quản trị>"
dotnet user-secrets set "Seed:AdminPassword" "<mật khẩu tạm>"
dotnet watch
```
Lần chạy đầu tự tạo bảng, 4 vai trò, cấu hình mặc định và tài khoản quản trị. Nạp dữ liệu demo (6 tỉnh, 12 nhân viên,
240 điểm bán, hơn một năm chứng từ; khoảng 1 phút):
```bash
dotnet user-secrets set "Demo:Enabled" "true"
dotnet run --project src/FieldSalesDms.Web -- seed-demo
```
Bản vận hành (môi trường Production) từ chối lệnh này. Triển khai thật: [deploy.md](docs/deploy.md).

## Kiểm thử

```bash
dotnet test
```
Hơn 1.380 test, chạy trên PostgreSQL thật (Testcontainers, cần Docker). Tên test mang mã quy tắc, ví dụ
`BR24_cannot_sell_more_than_on_hand`. CI chạy build `-warnaserror` và toàn bộ test ở mỗi lần đẩy lên `main`.

## Giới hạn

- Chưa chạy với người dùng thật; số liệu hiệu năng mới đo ở quy mô dữ liệu demo.
- Giao diện và tài liệu chỉ có tiếng Việt.
- Ranh giới hành chính trên bản đồ cần tệp GeoJSON riêng (không kèm trong repo).
- Bản demo trực tuyến dùng gói miễn phí: chậm lúc khởi động, không lưu ảnh tải lên qua các lần khởi động lại.

## Tài liệu

| File | Nội dung |
|---|---|
| [requirements.md](docs/requirements.md) | Phạm vi, giả định |
| [roles.md](docs/roles.md) | Phân công 4 vai trò |
| [business-rules.md](docs/business-rules.md) | Quy tắc nghiệp vụ BR-xx |
| [lifecycle.md](docs/lifecycle.md) | Vòng đời điểm bán, sản phẩm, chứng từ, người dùng |
| [data-model.md](docs/data-model.md) | Entity, thuật ngữ Việt ↔ Anh |
| [architecture.md](docs/architecture.md) | Stack, cấu trúc code, nguyên tắc |
| [navigation.md](docs/navigation.md) · [screens.md](docs/screens.md) | Menu từng vai trò, danh sách màn hình |
| [design-system.md](docs/design-system.md) · [glossary.md](docs/glossary.md) | Quy chuẩn giao diện, chữ được hiện |
| [excel-templates.md](docs/excel-templates.md) | Mẫu Excel xuất/nhập |
| [market-intelligence.md](docs/market-intelligence.md) | Xu hướng, dự báo, phân khúc |
| [security.md](docs/security.md) | Bảo mật |
| [roadmap.md](docs/roadmap.md) | Lộ trình M0–M9 |

## Mình muốn xin góp ý

- **Kiến trúc:** Razor Pages + htmx, nghiệp vụ trong `Services/`, lọc quyền qua một `ScopeService` có ổn khi phần mềm lớn dần?
- **Dữ liệu:** cách ghi chứng từ không xóa cứng, tồn kho FIFO, khóa tháng: chỗ nào dễ sai?
- **Giao diện:** màn điện thoại và văn phòng dễ dùng chưa, chỗ nào rối, chữ nào khó hiểu?
- **Test:** cách tổ chức theo giai đoạn và theo mã quy tắc có hợp lý?

Mở [issue](https://github.com/Dking2007/FieldSalesDms/issues) hoặc bình luận đều được. Cảm ơn mọi người!

## Quy ước

- Code, tên biến, commit viết **tiếng Anh**; giao diện, thông báo lỗi viết **tiếng Việt có dấu**.
- Thời gian lưu UTC, ngày nghiệp vụ theo `Asia/Ho_Chi_Minh`; tiền `decimal(18,0)` VND.
- Không commit secret: dùng `dotnet user-secrets` hoặc biến môi trường.

## Giấy phép

[MIT](LICENSE): dùng, sửa, phân phối lại tự do, kể cả cho mục đích thương mại, miễn giữ dòng bản quyền và giấy phép.
