# Cài máy chủ và đường kết nối

> **Trạng thái (2026-12-17).** Tệp cấu hình, script phát hành, sao lưu, khôi phục đã có trong `deploy/`. Sao lưu và khôi phục đã chạy thử trong container PostgreSQL 16 (Debian): sao lưu hai lần liền, khôi phục sang máy khác, từ chối ghi đè khi thiếu `--replace`, phát hiện tệp hỏng. **Chưa cài thử từ đầu trên máy Ubuntu sạch**; nghiệm thu M8 (mục 13) làm khi có máy.
> **Chưa chốt** máy chủ đặt ở đâu và nối bằng cách nào (`decisions.md`, 2026-12-16). Tệp này viết cho máy đặt tại văn phòng chạy systemd; đường kết nối để ở mục C với các cách còn đang cân nhắc. Thuê máy chủ ảo tại Việt Nam thì xem mục D. Ở phương án nào thì bản sao lưu cũng đặt tại Việt Nam.

## Nguyên tắc
Phần mềm chạy ở localhost thì chỉ chính máy đó mở được. Đặt một lớp HTTPS đứng trước: điện thoại gọi lớp đó, lớp đó chuyển vào localhost. **Không mở thẳng cổng của phần mềm ra mạng.** HTTPS là bắt buộc, vì trình duyệt chỉ cho chụp ảnh và lấy vị trí trên trang HTTPS.

```text
Điện thoại ─► HTTPS (cổng 443) ─► 127.0.0.1:5000 (phần mềm) ─► 127.0.0.1:5432 (PostgreSQL)
```

Những chỗ cần thay bằng giá trị thật:

| Trong hướng dẫn | Là gì |
|---|---|
| `192.168.1.10`, `192.168.1.0/24` | Địa chỉ máy chủ và dải mạng văn phòng |
| `quantri` | Tài khoản quản trị trên máy chủ Ubuntu |
| `dms.congty.vn` | Tên miền của phần mềm |
| Chữ IN_HOA, ví dụ `MAT_KHAU_CSDL` | Mật khẩu, khóa, số điện thoại. **Không ghi giá trị thật vào tệp này hay vào repo** |

Đường dẫn chuẩn trên máy chủ:

| Đường dẫn | Chứa gì |
|---|---|
| `/opt/fieldsalesdms/releases/<phiên bản>` | Mỗi bản phát hành một thư mục, kèm `deploy/` (script) |
| `/opt/fieldsalesdms/current` | Liên kết tới bản đang chạy |
| `/etc/fieldsalesdms/` | `fieldsalesdms.env` (cấu hình, mật khẩu CSDL), `backup.pass`, `backup.conf` |
| `/var/lib/fieldsalesdms/` | `uploads` (ảnh), `archive` (gói lưu trữ), `keys` (khóa Data Protection), `audit-anchor`, `backup/last-success` |
| `/var/log/fieldsalesdms/` | Log của phần mềm (JSON từng dòng, giữ 30 ngày) |
| `/srv/fieldsales-hdd/` | Ổ HDD gương: `backup/` (bản sao lưu), `base/` (bản gốc hằng tuần), `wal/` |

## A. Thử trên máy Windows đang có
Bản phát triển chạy ở cổng 5100. Chỉ dùng dữ liệu giả.

1. Bật Docker, chạy phần mềm như thường, mở thử `http://localhost:5100`.
2. Cài Tailscale trên máy tính và một điện thoại, đăng nhập cùng tài khoản.
3. Trong trang quản trị Tailscale, mục DNS, bật MagicDNS và HTTPS Certificates.
4. Chạy lệnh dưới đây. Nó in ra địa chỉ `https://tên-máy.….ts.net`.

```powershell
tailscale serve --bg 5100
```

5. Trên điện thoại, tắt Wi-Fi để dùng 4G, bật Tailscale rồi mở địa chỉ đó.

Gói miễn phí chỉ dành cho mục đích cá nhân. Công ty dùng bản dùng thử, sau đó gói Standard 8 USD/người/tháng (xem `operations-security.md` mục 10.8).

## B. Cài máy chủ thật (Ubuntu Server 24.04)
Các lệnh chạy **trên máy chủ**, trừ lệnh ghi rõ chạy trên máy build. Mỗi bước có dòng "Kiểm" để biết đã đúng. Lệnh có đường dẫn `deploy/…` chạy ở thư mục nhà của `quantri`, sau khi chép thư mục `deploy/` của repo sang: `scp -r deploy quantri@192.168.1.10:~/` (chạy trên máy build).

### 1. Phần cứng và BIOS
Cấu hình đề xuất ở `operations-security.md` §10.1: 2 SSD chạy gương cho hệ điều hành và CSDL, 2 HDD chạy gương cho ảnh và bản sao lưu, UPS có cổng USB. Mini PC làm được cùng các bước, bỏ phần RAID.

Trong BIOS: bật "Restore on AC power loss" (bật lại khi có điện), tắt khởi động từ USB, đặt mật khẩu BIOS, bật TPM.

Kiểm: rút điện rồi cắm lại, máy tự bật.

### 2. Cài Ubuntu Server 24.04 LTS
Trong trình cài đặt (mục "Custom storage layout"):
- Tạo RAID 1 (`md0`) từ 2 SSD, RAID 1 (`md1`) từ 2 HDD.
- Trên `md0`: phân vùng `/boot` không mã hóa, phần còn lại **mã hóa LUKS** chứa `/`. Trên `md1`: mã hóa LUKS, gắn vào `/srv/fieldsales-hdd`.
- Tên người dùng quản trị: `quantri`. Bật OpenSSH server.

Sau khi cài xong:
```bash
# Mở khóa ổ tự động bằng TPM, để mất điện bật lại không đứng ở màn hình nhập mật khẩu
sudo systemd-cryptenroll --tpm2-device=auto --tpm2-pcrs=7 /dev/md0p2   # thay bằng phân vùng LUKS thật (lsblk)
sudo systemd-cryptenroll --tpm2-device=auto --tpm2-pcrs=7 /dev/md1
# Khóa khôi phục LUKS: in giấy, cất cùng khóa khôi phục kho lưu trữ (BR-166) và mật khẩu sao lưu
sudo systemd-cryptenroll --recovery-key /dev/md0p2
sudo systemd-cryptenroll --recovery-key /dev/md1
# Máy chạy giờ UTC; phần mềm tự tính ngày nghiệp vụ theo giờ Việt Nam
sudo timedatectl set-timezone UTC
sudo apt update && sudo apt full-upgrade -y
sudo apt install -y unattended-upgrades mdadm smartmontools nut rsync gnupg curl
sudo dpkg-reconfigure -plow unattended-upgrades
```
Ổ HDD mở bằng TPM qua `/etc/crypttab` (thêm `tpm2-device=auto` vào cột tùy chọn), rồi gắn vào `/srv/fieldsales-hdd` trong `/etc/fstab`.

Kiểm: `cat /proc/mdstat` thấy `[UU]` cho cả hai mảng; khởi động lại, máy vào thẳng màn hình đăng nhập; `lsblk -f` thấy `crypto_LUKS`.

### 3. Người dùng hệ thống, thư mục, quyền
```bash
sudo useradd --system --home-dir /var/lib/fieldsalesdms --shell /usr/sbin/nologin fieldsales
sudo install -d -o fieldsales -g fieldsales -m 750 /var/lib/fieldsalesdms /var/lib/fieldsalesdms/uploads /var/lib/fieldsalesdms/archive /var/lib/fieldsalesdms/audit-anchor
sudo install -d -o fieldsales -g fieldsales -m 700 /var/lib/fieldsalesdms/keys
sudo install -d -o fieldsales -g fieldsales -m 750 /var/log/fieldsalesdms
sudo install -d -o root -g fieldsales -m 750 /etc/fieldsalesdms
sudo install -d -m 755 /opt/fieldsalesdms /opt/fieldsalesdms/releases
sudo install -d -m 711 /srv/fieldsales-hdd/backup
sudo install -d -o postgres -g postgres -m 700 /srv/fieldsales-hdd/wal /srv/fieldsales-hdd/base
```
Kiểm: `ls -ld /var/lib/fieldsalesdms/keys` là `drwx------ fieldsales fieldsales`.

### 4. PostgreSQL 16
**Đã chốt 2026-12-17** (`decisions.md`): bản 16 có sẵn trong kho Ubuntu 24.04, khớp máy phát triển và bộ test, được hỗ trợ tới 11/2028. Lên bản chính mới về sau bằng `pg_upgrade`, đổi cùng lúc máy chủ, `docker-compose.dev.yml` và ảnh của Testcontainers (`runbook.md` mục 18).
```bash
sudo apt install -y postgresql postgresql-contrib
sudo -u postgres createuser -P fieldsales            # gõ MAT_KHAU_CSDL
sudo -u postgres createdb -O fieldsales fieldsalesdms
# Lấy cấu hình từ repo (sau bước 7 tệp có ở /opt/fieldsalesdms/current/deploy/postgresql/)
sudo install -m 644 deploy/postgresql/90-fieldsales.conf /etc/postgresql/16/main/conf.d/90-fieldsales.conf
sudo systemctl restart postgresql
```
`90-fieldsales.conf`: chỉ nghe `localhost`, lưu WAL ra `/srv/fieldsales-hdd/wal` (khôi phục tới một thời điểm, mất tối đa khoảng 5 phút), bộ nhớ cho máy 16 GB.

Kiểm: `sudo ss -ltnp | grep 5432` chỉ thấy `127.0.0.1:5432` và `[::1]:5432`; `sudo -u postgres psql -c "SELECT pg_switch_wal()"` rồi `ls /srv/fieldsales-hdd/wal` có tệp.

### 5. .NET 10 (ASP.NET Core Runtime)
Kho Ubuntu 24.04 mặc định chỉ có .NET 8.
```bash
sudo add-apt-repository -y ppa:dotnet/backports
sudo apt install -y aspnetcore-runtime-10.0
```
Kiểm: `dotnet --list-runtimes` có `Microsoft.AspNetCore.App 10.0.x`. Không cài được thì phát hành bản tự chứa (`dotnet publish -r linux-x64 --self-contained`, mỗi bản vá .NET phải phát hành lại) hoặc dùng Ubuntu LTS mới hơn.

### 6. Cấu hình, dịch vụ, lịch sao lưu
```bash
# Cấu hình phần mềm: điền mật khẩu CSDL, số điện thoại và mật khẩu tạm của Trưởng phòng đầu tiên
sudo install -o root -g fieldsales -m 640 deploy/env.example /etc/fieldsalesdms/fieldsalesdms.env
sudo nano /etc/fieldsalesdms/fieldsalesdms.env
# Mật khẩu mã hóa bản sao lưu: một dòng, dài, in giấy cất cùng khóa khôi phục LUKS
sudo sh -c 'umask 077; openssl rand -base64 32 > /etc/fieldsalesdms/backup.pass'
sudo cat /etc/fieldsalesdms/backup.pass     # chép ra giấy rồi xóa màn hình
# Cấu hình sao lưu (chỉ sửa dòng cần đổi)
sudo install -m 600 deploy/backup/backup.conf.example /etc/fieldsalesdms/backup.conf
# Dịch vụ và lịch
sudo install -m 644 deploy/systemd/*.service deploy/systemd/*.timer /etc/systemd/system/
sudo systemctl daemon-reload
sudo systemctl enable fieldsalesdms fieldsales-backup.timer fieldsales-basebackup.timer
```
Không đặt `ASPNETCORE_FORWARDEDHEADERS_ENABLED`: phần mềm tự đọc header của lớp HTTPS và chỉ tin khi lời gọi đến từ chính máy chủ.

Kiểm: `sudo ls -l /etc/fieldsalesdms` thấy `fieldsalesdms.env` là `-rw-r----- root fieldsales`, `backup.pass` và `backup.conf` là `-rw------- root root`.

### 7. Phát hành lần đầu
Trên **máy build** (có repo; không có .NET thì đặt `DOTNET="bash scripts/dotnet-docker.sh dotnet"`):
```bash
SERVER=quantri@192.168.1.10 deploy/release.sh 2026.12.20-1
```
Script đóng gói, chép sang `/opt/fieldsalesdms/releases/2026.12.20-1`, rồi trên máy chủ chạy `activate.sh`: trỏ `current` sang bản mới, khởi động lại, chờ `/healthz` tối đa 60 giây, không đạt thì quay về bản trước. Lần đầu chưa có bản trước nên không sao lưu.

Lúc khởi động, phần mềm tự tạo bảng, 4 vai trò, cấu hình mặc định và tài khoản Trưởng phòng đầu tiên. **Không nạp dữ liệu mẫu** (BR-182).

Kiểm:
```bash
curl -s http://127.0.0.1:5000/healthz          # Healthy
curl -s http://127.0.0.1:5000/health           # {"status":...,"checks":{...}}
sudo journalctl -u fieldsalesdms -n 30
```
Đăng nhập bằng số Trưởng phòng (qua đường kết nối ở mục C), đổi mật khẩu, bật xác thực hai lớp. Xong thì **xóa** hai dòng `Seed__AdminPhone`, `Seed__AdminPassword` trong `fieldsalesdms.env`.

### 8. Đường kết nối
Chọn một cách ở mục C. Ứng dụng không phụ thuộc lựa chọn này: nó chỉ nghe `127.0.0.1:5000`.

### 9. Tên miền cố định, làm việc khi mất Internet
- Chốt địa chỉ trang **trước ngày chạy thật** (technology-analysis §4.3). Điện thoại lưu đăng nhập và phiếu chờ theo địa chỉ trang; đổi địa chỉ thì phải gửi hết phiếu chờ trước.
- Trong văn phòng khi mất Internet (operations-security §3.13, §10.3): cách đơn giản nhất là máy văn phòng cũng cài phần mềm kết nối của mục C. Cách đi thẳng mạng LAN cần DNS nội bộ trỏ **cùng tên miền** về `192.168.1.10` và chứng chỉ của tên miền đó trên một cổng LAN; làm khi đã chốt tên miền và đường kết nối.

### 10. Tường lửa, SSH
```bash
# HTTPS_IFACE: giao diện của đường kết nối đã chọn (tailscale0 hoặc wg0); chưa chọn thì bỏ trống
sudo LAN_CIDR=192.168.1.0/24 HTTPS_IFACE=tailscale0 /opt/fieldsalesdms/current/deploy/ufw.sh
```
SSH chỉ bằng khóa: chép khóa công khai vào `~quantri/.ssh/authorized_keys`, rồi trong `/etc/ssh/sshd_config.d/90-fieldsales.conf` ghi `PasswordAuthentication no` và `PermitRootLogin no`, `sudo systemctl reload ssh`.

Kiểm: `sudo ufw status` chỉ có 22 từ LAN và 443 trên giao diện đã chọn; `sudo ss -ltnp` chỉ thấy 5000, 5432 ở `127.0.0.1`.

### 11. Điện, ổ đĩa, theo dõi
- **UPS** (NUT): cắm cáp USB, `sudo nut-scanner -U`, khai báo trong `/etc/nut/ups.conf`, đặt `MODE=standalone` trong `nut.conf`. Mất điện, pin còn thấp thì máy tự tắt; có điện lại thì tự bật (BIOS bước 1).
- **Ổ đĩa:** `sudo smartctl -a /dev/nvme0` xem tình trạng; `smartd` tự chạy. Đặt `MAILADDR` trong `/etc/mdadm/mdadm.conf` để `mdadm --monitor` gửi thư khi một ổ gương hỏng.
- **`/health`** cho máy giám sát: trả từng mục `database`, `disk` (dưới 20% trống thì cảnh báo, dưới 10% là lỗi), `backup` (quá 26 giờ chưa sao lưu được), `jobs` (job đêm trễ), `audit_chain`, `archive`. Lỗi thì trả mã 503. Chỉ chính máy chủ đọc được; thêm máy giám sát bằng `Health__AllowedNetworks__0=<IP máy giám sát>/32` trong `fieldsalesdms.env`. `/healthz` chỉ báo sống/chết.

### 12. Sao lưu
Ba bản (operations-security §10.5): HDD trong máy (hằng đêm 03:30, giữ 7 ngày, 4 tuần, 12 tháng; bản gốc Chủ nhật + WAL), ổ USB mã hóa thay phiên (chạy tay), một bản ngoài văn phòng **đặt tại Việt Nam** (nơi đặt chưa chọn, Câu hỏi mở 7).

Mỗi lần sao lưu, script tự khôi phục thử bản dump vào CSDL tạm, so số dòng mọi bảng và chuỗi băm nhật ký; lệch thì báo lỗi và không tạo bản sao lưu. Bản sao lưu gồm CSDL, ảnh, gói lưu trữ, khóa Data Protection (để cookie cũ vẫn dùng được sau khi khôi phục), mốc nhật ký và tệp cấu hình, mã hóa AES256 bằng `backup.pass`.

```bash
sudo systemctl start fieldsales-backup && sudo journalctl -u fieldsales-backup -n 20
ls -l /srv/fieldsales-hdd/backup/daily/
cat /var/lib/fieldsalesdms/backup/last-success
# Thử khôi phục sang CSDL khác (không đụng CSDL đang chạy)
sudo /opt/fieldsalesdms/current/deploy/backup/restore.sh /srv/fieldsales-hdd/backup/daily/fieldsales-….tar.gpg --target-db fieldsalesdms_thu --skip-files
sudo -u postgres dropdb fieldsalesdms_thu
# Ổ USB (đã mã hóa LUKS bằng: sudo cryptsetup luksFormat /dev/sdX1, rồi tạo ext4 bên trong)
sudo /opt/fieldsalesdms/current/deploy/backup/usb-copy.sh /dev/sdX1
```
Bản ngoài văn phòng: đặt `OFFSITE_TARGET` và khóa SSH riêng (`ssh-keygen -t ed25519 -f /etc/fieldsalesdms/offsite_ed25519 -N ''`) trong `backup.conf`; máy đích chỉ cho khóa này `rsync` vào một thư mục và tự xóa bản cũ. Máy văn phòng không xóa được gì ở máy đích.

### 13. Nghiệm thu "cài mới từ đầu" (roadmap M8)
Làm đúng các bước trên trên máy sạch (hoặc máy ảo Ubuntu 24.04), ghi lại mọi chỗ phải sửa tài liệu này. Biên bản ghi vào `runbook.md` mục "Biên bản diễn tập khôi phục".
- [ ] Đăng nhập được bằng mỗi vai trò; Trưởng phòng và Tổng hợp phải bật hai lớp.
- [ ] Trên điện thoại qua đường kết nối đã chọn: có khóa HTTPS, lập phiếu thử, chụp ảnh, trình duyệt xin quyền máy ảnh và vị trí.
- [ ] Ảnh vừa chụp hiện trên màn văn phòng.
- [ ] `/health` trả `Healthy` (trừ `backup` trước lần sao lưu đầu).
- [ ] `fieldsales-backup` chạy xong, có tệp `.tar.gpg` và `last-success`.
- [ ] `restore.sh` sang máy dự phòng thành công: phần mềm chạy, đăng nhập được, ảnh hiện đúng, cookie cũ vẫn dùng được. Thời gian từ lúc bắt đầu tới lúc dùng được **dưới 4 giờ**.
- [ ] Khởi động lại máy chủ: vài phút sau vào lại được mà không phải gõ lệnh.
- [ ] `sudo ss -ltnp` chỉ thấy cổng 5000 và 5432 ở `127.0.0.1`.

## C. Đường kết nối: chọn một cách (chưa chốt)
Cả ba cách đều giữ máy chủ đóng kín với Internet hoặc chỉ mở qua một máy trung gian. Cần quyết định trước ngày chạy thật (`decisions.md` 2026-12-16; so sánh ở `operations-security.md` §8).

| | Cách 1: Tailscale | Cách 2: Headscale | Cách 3: Trạm chuyển tiếp |
|---|---|---|---|
| Điện thoại | Cài app Tailscale | Cài app Tailscale, trỏ sang máy điều phối riêng | Chỉ cần trình duyệt |
| Máy thêm | Không | Máy chủ ảo tại Việt Nam chạy Headscale | Máy chủ ảo tại Việt Nam chuyển tiếp |
| Ai thấy trang đăng nhập | Chỉ thiết bị đã duyệt | Chỉ thiết bị đã duyệt | Cả Internet |
| Danh sách thiết bị nằm ở | Máy chủ Tailscale ở nước ngoài | Trong nước | Không có |
| Chi phí | Theo người/tháng | Thuê máy ảo | Thuê máy ảo, tên miền |

### Cách 1: Tailscale
```bash
curl -fsSL https://tailscale.com/install.sh | sh
sudo tailscale up --advertise-tags=tag:server
sudo tailscale serve --bg --https=443 http://127.0.0.1:5000
tailscale serve status
```
Trên bảng quản trị: bật MagicDNS và HTTPS Certificates, dán `deploy/tailscale/acl.hujson` (thiết bị chỉ thấy máy chủ cổng 443, không thấy nhau, khóa hết hạn sau 180 ngày), tắt hết hạn khóa cho máy chủ. **Không dùng `tailscale funnel`**, vì lệnh đó mở ra cả Internet. Điện thoại chuyên viên vào mạng bằng mã dùng một lần do văn phòng tạo, gắn thẻ `tag:rep` (BR-209).

Kiểm: từ một điện thoại trong mạng mở `https://<tên-máy>.<tailnet>.ts.net`, thấy trang đăng nhập; tắt app Tailscale thì không mở được.

### Cách 2: Headscale trên máy chủ ảo tại Việt Nam
Máy điều phối phải nhận kết nối từ Internet, nên đặt trên một máy chủ ảo nhỏ tại Việt Nam (operations-security §10.4), chạy kèm máy chuyển tiếp DERP. Máy văn phòng vẫn đóng kín, không chứa dữ liệu nghiệp vụ trên máy ảo. Trên máy văn phòng làm như Cách 1, chỉ khác lệnh `tailscale up --login-server https://headscale.congty.vn --advertise-tags=tag:server`; `acl.hujson` dùng làm tệp policy của Headscale. Chứng chỉ HTTPS của tên miền công ty thay cho `*.ts.net`. Các bước dựng Headscale viết khi phương án này được chọn.

### Cách 3: Trạm chuyển tiếp
Điện thoại không cần cài app, nhưng ai cũng thấy trang đăng nhập. Cần một máy ảo Ubuntu ở Việt Nam và tên miền `dms.congty.vn` trỏ về IP máy ảo. Dữ liệu chỉ được giải mã tại văn phòng.

```text
Điện thoại ──HTTPS──► Máy ảo (chỉ chuyển tiếp) ◄──WireGuard── Máy chủ văn phòng (Caddy ─► phần mềm)
```

1. **Tạo khóa trên cả hai máy.** Dòng in ra là khóa công khai, khóa riêng nằm trong `rieng.key`. Chép xong thì xóa tệp này.
```bash
sudo apt install -y wireguard
umask 077
wg genkey | tee rieng.key | wg pubkey
```
2. **Trên máy ảo**, `/etc/wireguard/wg0.conf`:
```ini
[Interface]
Address = 10.8.0.1/24
ListenPort = 51820
PrivateKey = KHOA_RIENG_MAY_AO

[Peer]
PublicKey = KHOA_CONG_KHAI_VAN_PHONG
AllowedIPs = 10.8.0.2/32
```
3. **Trên máy văn phòng**, cùng tên tệp:
```ini
[Interface]
Address = 10.8.0.2/24
PrivateKey = KHOA_RIENG_VAN_PHONG

[Peer]
PublicKey = KHOA_CONG_KHAI_MAY_AO
Endpoint = IP_MAY_AO:51820
AllowedIPs = 10.8.0.1/32
PersistentKeepalive = 25
```
4. **Mở cổng trên tường lửa máy ảo:** 443/tcp và 51820/udp. Giữ cổng SSH đang dùng.
5. **Bật đường hầm trên cả hai máy**, rồi từ văn phòng thử `ping 10.8.0.1`:
```bash
sudo systemctl enable --now wg-quick@wg0
```
6. **Máy ảo chuyển tiếp:** `sudo apt install -y nginx libnginx-mod-stream`, thêm đoạn sau vào **cuối** `/etc/nginx/nginx.conf`, rồi `sudo systemctl restart nginx`.
```nginx
stream {
  server {
    listen 443;
    proxy_pass 10.8.0.2:443;
  }
}
```
7. **Máy văn phòng nhận HTTPS** (tường lửa: `HTTPS_IFACE=wg0` ở bước 10):
```bash
sudo apt install -y caddy
```
Thay nội dung `/etc/caddy/Caddyfile` bằng đoạn sau, rồi `sudo systemctl restart caddy`. Caddy tự xin chứng chỉ.
```text
dms.congty.vn {
  reverse_proxy 127.0.0.1:5000
}
```

Phải có thêm trước khi chạy thật bằng Cách 3: xác thực hai lớp cho cả Giám sát, chỉ cho đăng nhập từ điện thoại đã duyệt, vá hệ thống đều đặn trên cả hai máy. Giới hạn số lần đăng nhập theo số điện thoại đã có sẵn trong phần mềm.

## D. Nếu thuê máy chủ ảo tại Việt Nam thay máy văn phòng
Phần B vẫn dùng được, khác ở chỗ:
- Bỏ bước 1 và RAID, LUKS + TPM của bước 2; hỏi nhà cung cấp về mã hóa ổ đĩa và bản chụp ổ (snapshot). `/srv/fieldsales-hdd` là một ổ gắn thêm.
- Ổ USB thay phiên (bản thứ 2) đổi thành bản tải về máy văn phòng hằng tuần, hoặc kho lưu trữ thứ hai cũng ở Việt Nam.
- Đường kết nối: Cách 1 hoặc 2 vẫn giữ máy đóng kín; Cách 3 thì máy ảo tự nhận HTTPS (bỏ đường hầm WireGuard).

## E. Phát hành bản mới, quay lại bản cũ
```bash
# Trên máy build
SERVER=quantri@192.168.1.10 deploy/release.sh 2027.01.10-1
# Trên máy chủ, khi bản mới chạy được nhưng có lỗi nghiệp vụ
sudo /opt/fieldsalesdms/current/deploy/rollback.sh
```
`activate.sh` sao lưu trước khi đổi bản (migration chạy lúc khởi động) và giữ 3 bản gần nhất. Migration theo nguyên tắc "mở rộng trước, thu hẹp sau" (operations-security §6) nên bản trước chạy được với CSDL mới; chỉ khôi phục CSDL khi ghi chú phát hành nói rõ. Quyền mới thêm ở bản sau được tự bật **một lần** cho vai trò mặc định; quyền Trưởng phòng đã tắt thì không bị bật lại.

## Nguồn
- [Lệnh tailscale serve](https://tailscale.com/docs/reference/tailscale-cli/serve) · [HTTPS của Tailscale](https://tailscale.com/kb/1153/enabling-https) · [Giá Tailscale](https://tailscale.com/pricing) · [Headscale](https://headscale.net/)
- [Cài .NET trên Ubuntu](https://learn.microsoft.com/en-us/dotnet/core/install/linux-ubuntu-install) · [Kho .NET backports](https://launchpad.net/~dotnet/+archive/ubuntu/backports)
- [ASP.NET Core sau lớp chuyển tiếp](https://learn.microsoft.com/en-us/aspnet/core/host-and-deploy/proxy-load-balancer?view=aspnetcore-10.0) · [Data Protection trên Linux](https://learn.microsoft.com/en-us/aspnet/core/security/data-protection/configuration/overview)
- [systemd-cryptenroll](https://www.freedesktop.org/software/systemd/man/latest/systemd-cryptenroll.html) · [pg_dump](https://www.postgresql.org/docs/16/app-pgdump.html) · [Khôi phục tới một thời điểm](https://www.postgresql.org/docs/16/continuous-archiving.html)
