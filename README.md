# FieldSales DMS — Quản lý doanh số & giám sát thị trường

Phần mềm web cho một phòng bán hàng có khoảng 30 nhân viên đi thị trường ở nhiều tỉnh. Nhân viên dùng điện thoại để ghi nhận hàng, bán hàng tại điểm bán (có GPS và ảnh chụp), chốt ngày; văn phòng dùng máy tính để theo dõi doanh số, tồn kho, điểm bán trên bản đồ và tổng kết theo **phiên tháng**.

> Dự án cá nhân, chia sẻ để xin góp ý. Tên công ty, sản phẩm, người và số liệu trong repo đều là dữ liệu giả.

## Mình muốn xin góp ý về
- Cách chia kiến trúc (Razor Pages + htmx, nghiệp vụ trong `Services/`, lọc quyền qua một `ScopeService`).
- Mô hình dữ liệu, cách ghi chứng từ không xóa cứng, tồn kho theo FIFO.
- Giao diện điện thoại (khu `/field`) và văn phòng (khu `/admin`): dễ dùng chưa, chỗ nào rối.
- Bộ test (xUnit + Testcontainers, PostgreSQL thật): cách tổ chức đã hợp lý chưa.

Mở issue hoặc bình luận đều được, cảm ơn mọi người!

## Phần mềm làm gì
| Vai trò | Thiết bị | Việc chính |
|---|---|---|
| **Nhân viên bán hàng** | Điện thoại | Phiếu nhận hàng từ nhà phân phối, phiếu đơn tại điểm bán (GPS + ảnh), chốt ngày, kế hoạch tuần, kiểm kê |
| **Kỹ thuật & Giám sát** | Máy tính | Danh mục, sản phẩm, giá, thông báo; bản đồ điểm bán theo khu vực; xác minh điểm mới |
| **Trưởng phòng** | Máy tính | Bản đồ điều hành đi sâu nhiều cấp, phiên tháng, KPI và xếp loại, thị trường và dự báo |
| **Bộ phận tổng hợp** | Máy tính | Kiểm tra chứng từ, quyết toán tháng, báo cáo Excel, chốt sổ, lưu trữ có khóa |

- Mỗi tháng là một phiên: Chuẩn bị → Nhận phiên → Chạy phiên → Quyết toán, chốt sổ.
- Không theo dõi GPS liên tục; vị trí chỉ lấy khi lập phiếu.
- Chạy được trong mạng nội bộ không có internet (thư viện giao diện có sẵn trong `wwwroot/lib`).

## Công nghệ
.NET 10 · ASP.NET Core Razor Pages · htmx · Bootstrap 5 · EF Core + PostgreSQL · ASP.NET Core Identity · Leaflet · Chart.js · ClosedXML · xUnit + Testcontainers.

Cố ý không dùng: Blazor, SPA, MediatR, AutoMapper, Repository pattern, npm build.

## Chạy thử trên máy
Cần .NET SDK 10 và Docker.
```bash
docker compose -f docker-compose.dev.yml up -d
cd src/FieldSalesDms.Web
dotnet user-secrets set "ConnectionStrings:Default" "Host=localhost;Database=fieldsalesdms;Username=fieldsales;Password=chi-dung-tren-may-dev"
dotnet user-secrets set "Seed:AdminPhone" "<số điện thoại quản trị>"
dotnet user-secrets set "Seed:AdminPassword" "<mật khẩu tạm>"
dotnet watch
```
Lần chạy đầu tự tạo bảng, 4 vai trò, cấu hình mặc định và tài khoản quản trị.

Nạp dữ liệu demo (6 tỉnh, 12 nhân viên, 240 điểm bán, hơn một năm chứng từ, tên và số đều bịa; mất khoảng 1 phút):
```bash
dotnet user-secrets set "Demo:Enabled" "true"
dotnet run --project src/FieldSalesDms.Web -- seed-demo
```

Chạy test (cần Docker): `dotnet test`.

## Cấu trúc thư mục
```
src/FieldSalesDms.Web/     Ứng dụng: Pages (Razor), Services (nghiệp vụ), Data (EF Core, migrations), wwwroot
tests/FieldSalesDms.Tests/ Test theo từng giai đoạn (M1…M8), tên test mang mã quy tắc BR-xx
docs/                      Yêu cầu, quy tắc nghiệp vụ, mô hình dữ liệu, màn hình, thiết kế, lộ trình
deploy/                    Cấu hình triển khai mẫu (systemd, PostgreSQL, sao lưu)
scripts/                   Script hỗ trợ
```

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

## Quy ước
- Code, tên biến, commit viết **tiếng Anh**; giao diện, thông báo lỗi viết **tiếng Việt có dấu**.
- Page mỏng, nghiệp vụ trong `Services/`; mỗi quy tắc BR có ít nhất một test.
- Thời gian lưu UTC, ngày nghiệp vụ theo `Asia/Ho_Chi_Minh`; tiền `decimal(18,0)` VND; không xóa cứng chứng từ.
- Không commit secret: dùng `dotnet user-secrets` hoặc biến môi trường.
