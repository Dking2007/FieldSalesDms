# Bảo mật

> Cài máy chủ theo `deploy.md`; trạng thái từng mục dưới đây kèm bằng chứng ở `security-checklist.md`.

> Nơi đặt máy chủ và đường kết nối **chưa chốt** (2026-12-16). Các đoạn về Tailscale là phương án đang đề xuất, chọn cách khác thì phải sửa lại.

Phạm vi: web nội bộ chạy trên mini PC, chỉ truy cập được qua mạng riêng **Tailscale** (hoặc LAN văn phòng), không mở ra Internet công khai. Chi tiết dựng máy chủ viết sau.

Điểm yếu tìm thêm, ước lượng tải, sao lưu và phối hợp thành phần: xem `operations-security.md`.

## Ứng dụng (làm trong code)
- Không có chức năng tự đăng ký. Admin tạo tài khoản; người dùng bắt buộc đổi mật khẩu ở lần đăng nhập đầu.
- Mật khẩu tối thiểu 8 ký tự. Khóa tài khoản 15 phút sau 5 lần đăng nhập sai (Identity lockout).
- Cookie: `HttpOnly`, `Secure`, `SameSite=Lax`; Rep nhớ đăng nhập 30 ngày, Admin/Supervisor 12 giờ.
- Khóa tài khoản (`IsActive = false`) → cookie hiện tại mất hiệu lực ngay (kiểm tra security stamp).
- Phân quyền: `[Authorize(Roles=...)]` theo thư mục `/Field` và `/Admin`. Lọc dữ liệu theo phạm vi ở `ScopeService` (BR-53).
- Chống CSRF: Razor Pages có sẵn antiforgery; với htmx phải gửi kèm token.
- Upload ảnh:
  - chỉ nhận JPEG/PNG, tối đa 2 MB;
  - đổi tên file thành GUID;
  - lưu ngoài `wwwroot`;
  - phục vụ qua endpoint có kiểm quyền.
- Giới hạn tần suất request cho trang đăng nhập (rate limiter có sẵn của ASP.NET Core).
- Chuỗi kết nối và secret để trong biến môi trường hoặc `user-secrets`, **không commit**.
- Nhật ký thao tác (BR-61) và không xóa cứng chứng từ (BR-60).
- **Bổ sung 2026-12-15** (chi tiết `operations-security.md` mục 3):
  - giới hạn tần suất theo **người dùng thật**: `tailscale serve` chuyển tiếp từ localhost nên ứng dụng thấy mọi yêu cầu cùng một IP. Chia giới hạn theo số điện thoại đăng nhập + thiết bị Tailscale (header `Tailscale-User-Login`, chỉ tin khi kết nối từ localhost, Serve tự xóa header giả); không chia theo IP;
  - mọi chuỗi người dùng nhập phải mã hóa HTML trước khi ghép vào chú thích bản đồ, TV (hàm `esc()` chung); bật Content-Security-Policy có nonce, `frame-ancestors 'none'`, `nosniff`, `Referrer-Policy: same-origin`;
  - endpoint ảnh kiểm phạm vi **theo từng ảnh** qua `ScopeService`, khác phạm vi trả 404;
  - ảnh: kiểm byte đầu JPEG/PNG, cạnh dài ≤ 2560 px, giới hạn theo người (BR-206);
  - xuất Excel: ô chuỗi bắt đầu bằng `= + - @` thêm `'`; nhập Excel ≤ 10 MB, ≤ 50.000 dòng, chỉ đọc giá trị;
  - khóa Data Protection lưu thư mục cố định, mã hóa, có trong sao lưu;
  - trang lỗi chung ở môi trường thật; Serilog lọc mật khẩu, số điện thoại; thông báo đăng nhập sai không nói sai phần nào;
  - nhật ký sửa đổi nối bằng chuỗi băm SHA-256, kiểm lại hằng đêm;
  - thư viện JS ghim phiên bản, commit kèm, có mã SRI; CI quét gói có lỗ hổng hằng tuần.

## Hạ tầng (làm khi setup)
- **Tailscale** (chi tiết `operations-security.md` mục 8):
  - không mở cổng trên modem; Kestrel chỉ nghe `localhost`, ra ngoài bằng `tailscale serve` HTTPS. **Không dùng Funnel** (Funnel mở ra Internet công khai);
  - HTTPS là bắt buộc: trình duyệt chỉ cho lấy GPS và mở camera trên trang HTTPS; dùng chứng chỉ của Tailscale cho tên `*.ts.net`;
  - ACL: thiết bị chuyên viên chỉ tới được máy chủ cổng 443; không thấy nhau, không thấy máy văn phòng; `/admin` chỉ cho nhóm văn phòng;
  - mất máy, nghỉ việc: gỡ thiết bị khỏi mạng Tailscale ngay, cùng lúc đăng xuất từ xa (BR-203);
  - đặt tên thiết bị trung tính (`rep-07`), không ghi họ tên, vì tên thiết bị lưu ở máy chủ điều phối.
- Không có Cloudflare nên dữ liệu không bị giải mã ở máy chủ nước ngoài (Luật 91/2025/QH15 Điều 20).
- PostgreSQL chỉ nghe `localhost`.
- Backup mỗi đêm: `pg_dump` + thư mục `uploads/` + thư mục gói lưu trữ niêm phong (`Storage:ArchivePath`, mặc định `archive/`, ngoài `wwwroot`) → ổ cứng gắn ngoài + nơi lưu **đặt tại Việt Nam** (không dùng cloud nước ngoài cho bản có dữ liệu chủ điểm bán, Luật 91 Điều 20). Hằng tháng thử khôi phục.
- Sao lưu liên tục WAL (`archive_command`) + `pg_basebackup` hằng tuần; theo 3-2-1, mã hóa, có một bản không cắm thường trực.
- Mã hóa toàn ổ máy chủ (LUKS hoặc BitLocker); máy để trong tủ khóa.
- Trong văn phòng vào được qua mạng nội bộ khi Tailscale hoặc Internet gặp sự cố.
- `/health` + theo dõi từ ngoài mỗi phút; email tóm tắt mỗi sáng.
- UPS; BIOS đặt tự bật lại khi có điện; theo dõi uptime từ bên ngoài.

## Dữ liệu cá nhân
- Có dữ liệu vị trí (GPS lúc ghé thăm) của nhân viên và thông tin chủ cửa hàng → thông báo và xin đồng ý của nhân viên.
- Chỉ lấy vị trí khi nhân viên đang dùng app (lập phiếu, mở màn hình Hôm nay), trong giờ làm việc; không theo dõi nền (BR-120).
- Hành trình và KPI là dữ liệu nhạy cảm về con người: chỉ Admin, và Supervisor trong phạm vi được giao (BR-118, 126); dữ liệu vị trí tự xóa sau `LocationRetentionMonths`.
