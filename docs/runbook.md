# Sổ tay vận hành

Dành cho người trông máy chủ. Mỗi việc là vài bước ngắn, có lệnh chép dán được. Cách cài máy từ đầu ở `deploy.md`; đường dẫn và tên dịch vụ theo tệp đó. Lệnh chạy trên máy chủ bằng tài khoản quản trị (`sudo`).

Việc trên màn hình của phần mềm (cấp mật khẩu tạm, đăng xuất máy, bàn giao máy) làm trong trình duyệt, không cần vào máy chủ.

## 1. Khởi động lại phần mềm
```bash
sudo systemctl restart fieldsalesdms
curl -s http://127.0.0.1:5000/healthz        # thấy Healthy là được
```
Chuyên viên đang lập phiếu không mất gì: phiếu nằm trong điện thoại và tự gửi lại. Phiên đăng nhập vẫn giữ (khóa đăng nhập lưu trên đĩa). Nên báo trước nếu khởi động lại trong giờ làm.

## 2. Xem log
```bash
sudo journalctl -u fieldsalesdms -n 100 --no-pager         # 100 dòng cuối
sudo journalctl -u fieldsalesdms --since "1 hour ago"
sudo ls -l /var/log/fieldsalesdms/                         # tệp log theo ngày, giữ 30 ngày
sudo tail -n 50 /var/log/fieldsalesdms/fieldsalesdms-$(date -u +%Y%m%d).log
```
Log không chứa số điện thoại đầy đủ (chỉ còn 2 số đầu, 2 số cuối) và không bao giờ chứa mật khẩu. Người dùng báo "Có lỗi xảy ra" kèm một mã: tìm mã đó trong log.
```bash
sudo grep -h "MÃ_TRÊN_MÀN_HÌNH" /var/log/fieldsalesdms/*.log
```
Đăng nhập sai nhiều lần ghi dòng "Đăng nhập không thành công".

## 3. Kiểm tra sức khỏe máy
```bash
curl -s http://127.0.0.1:5000/health ; echo
```
| Mục | Không tốt nghĩa là | Làm gì |
|---|---|---|
| `database` | Không kết nối được CSDL | `sudo systemctl status postgresql`, xem mục 9 |
| `disk` | Ổ ảnh hoặc ổ sao lưu còn dưới 20% (cảnh báo), dưới 10% (lỗi) | Mục 9 |
| `backup` | Quá 26 giờ chưa sao lưu thành công | Mục 4 |
| `jobs` | Việc chạy ban đêm (KPI, hồ sơ, tổng hợp bán…) chưa chạy xong | Xem log; khởi động lại phần mềm, việc trễ tự chạy bù |
| `audit_chain` | Nhật ký sửa đổi có dòng bị sửa ngoài phần mềm | Mục 13 |
| `archive` | Có gói lưu trữ bị thay đổi | Báo Trưởng phòng; khôi phục tệp gói từ bản sao lưu (mục 5, chỉ lấy thư mục `archive`) |

## 4. Sao lưu: kiểm tra, chạy tay
Sao lưu tự chạy 03:30 mỗi đêm. Mỗi lần, script tự khôi phục thử vào một CSDL tạm và so số dòng; sai lệch thì không tạo bản sao lưu và báo lỗi.
```bash
systemctl list-timers 'fieldsales-*'                          # lần chạy kế tiếp
sudo journalctl -u fieldsales-backup -n 30 --no-pager         # kết quả lần trước
cat /var/lib/fieldsalesdms/backup/last-success                # giờ thành công gần nhất (UTC)
sudo ls -lh /srv/fieldsales-hdd/backup/daily/
sudo systemctl start fieldsales-backup                        # chạy ngay
```
Lỗi hay gặp: thiếu `/etc/fieldsalesdms/backup.pass`; ổ HDD đầy; "Bản khôi phục thử không khớp" (có thể CSDL đang hỏng: dừng lại, báo người phát triển, giữ nguyên bản sao lưu cũ).

**Ổ USB (bản thứ 2), mỗi tuần:** cắm một trong hai ổ, chạy lệnh dưới, gõ mật khẩu ổ, rút ổ ra cất ở nơi khác văn phòng, tuần sau dùng ổ kia.
```bash
lsblk                                                     # tìm ổ vừa cắm, ví dụ /dev/sdb1
sudo /opt/fieldsalesdms/current/deploy/backup/usb-copy.sh /dev/sdb1
```

## 5. Khôi phục từ bản sao lưu đêm
Dùng khi CSDL hỏng, xóa nhầm dữ liệu hàng loạt, máy bị mã độc. Mất dữ liệu kể từ lần sao lưu đó (tối đa một ngày); muốn mất ít hơn thì dùng mục 6.
1. Báo mọi người tạm ngừng; phiếu trên điện thoại vẫn giữ.
2. Dừng phần mềm và chọn bản sao lưu:
```bash
sudo systemctl stop fieldsalesdms
sudo ls -lh /srv/fieldsales-hdd/backup/daily/ /srv/fieldsales-hdd/backup/weekly/ /srv/fieldsales-hdd/backup/monthly/
```
3. Khôi phục đè lên CSDL đang dùng (script kiểm mã tệp, giải mã, khôi phục, so số dòng mọi bảng và nhật ký, rồi giải nén ảnh, gói lưu trữ, khóa đăng nhập):
```bash
sudo /opt/fieldsalesdms/current/deploy/backup/restore.sh /srv/fieldsales-hdd/backup/daily/fieldsales-YYYYMMDD-HHMM.tar.gpg --replace
sudo systemctl start fieldsalesdms
curl -s http://127.0.0.1:5000/health ; echo
```
4. Đăng nhập thử, mở vài ảnh. Báo mọi người làm tiếp; điện thoại tự gửi lại phiếu chờ.

Chỉ muốn lấy lại một phần (ví dụ xem dữ liệu cũ): khôi phục sang CSDL khác, không đụng bản đang chạy:
```bash
sudo /opt/fieldsalesdms/current/deploy/backup/restore.sh <tệp> --target-db fieldsalesdms_cu --skip-files
sudo -u postgres psql -d fieldsalesdms_cu        # xem xong: sudo -u postgres dropdb fieldsalesdms_cu
```

## 6. Khôi phục tới một thời điểm (bản gốc + WAL)
Dùng khi cần lấy lại dữ liệu tới đúng một thời điểm trong ngày (ví dụ ngay trước lúc xóa nhầm 14:05). Cần bản gốc Chủ nhật trong `/srv/fieldsales-hdd/base/` và các tệp WAL sau đó trong `/srv/fieldsales-hdd/wal/`.
1. Dừng phần mềm và PostgreSQL, cất thư mục dữ liệu cũ:
```bash
sudo systemctl stop fieldsalesdms postgresql
sudo mv /var/lib/postgresql/16/main /var/lib/postgresql/16/main.hong-$(date +%Y%m%d)
sudo install -d -o postgres -g postgres -m 700 /var/lib/postgresql/16/main
```
2. Giải nén bản gốc mới nhất **trước** thời điểm cần lấy lại:
```bash
ls /srv/fieldsales-hdd/base/
sudo -u postgres tar -xzf /srv/fieldsales-hdd/base/YYYYMMDD/base.tar.gz -C /var/lib/postgresql/16/main
```
3. Đặt thời điểm dừng (giờ UTC = giờ Việt Nam − 7) và bật chế độ khôi phục:
```bash
sudo tee /etc/postgresql/16/main/conf.d/95-recovery.conf <<'EOF'
restore_command = 'cp /srv/fieldsales-hdd/wal/%f %p'
recovery_target_time = '2027-01-15 07:04:00+00'
recovery_target_action = 'promote'
EOF
sudo -u postgres touch /var/lib/postgresql/16/main/recovery.signal
sudo systemctl start postgresql
sudo tail -f /var/log/postgresql/postgresql-16-main.log   # chờ dòng "database system is ready to accept connections"
```
4. Xóa tệp `95-recovery.conf`, khởi động lại PostgreSQL, chạy phần mềm, kiểm như mục 5 bước 4. Ảnh và tệp khác lấy từ bản sao lưu đêm gần nhất nếu cần (`restore.sh … --target-db tam --replace` rồi chỉ chép thư mục cần).
5. Chạy ngay một lần sao lưu (mục 4) vì từ lúc này là một nhánh dữ liệu mới.

## 7. Máy chủ hỏng hẳn: dựng máy dự phòng (mục tiêu dưới 4 giờ)
1. Bật máy dự phòng đã cài sẵn Ubuntu, .NET, PostgreSQL (`deploy.md` mục B bước 2–6). Chưa cài sẵn thì làm các bước đó trước.
2. Chép bản sao lưu mới nhất sang: từ ổ HDD (nếu còn đọc được), từ ổ USB, hoặc từ nơi lưu ngoài văn phòng.
3. Tạo lại `/etc/fieldsalesdms/backup.pass` từ mật khẩu in giấy (quyền 0600), rồi:
```bash
sudo -u postgres createuser -P fieldsales     # mật khẩu khớp với fieldsalesdms.env
sudo /opt/fieldsalesdms/current/deploy/backup/restore.sh /duong-dan/fieldsales-….tar.gpg
sudo cp /etc/fieldsalesdms/fieldsalesdms.env.from-backup /etc/fieldsalesdms/fieldsalesdms.env   # nếu chưa có cấu hình
sudo systemctl start fieldsalesdms
```
4. Nối máy dự phòng vào đường kết nối **với cùng tên và cùng địa chỉ trang** như máy cũ (Tailscale/Headscale: gỡ máy cũ khỏi mạng rồi đặt tên máy mới trùng tên cũ; trạm chuyển tiếp: trỏ đường hầm sang máy mới). Điện thoại không phải làm gì; phiên đăng nhập vẫn còn vì khóa đăng nhập nằm trong bản sao lưu.
5. Ghi biên bản (mục 16) gồm thời gian từ lúc hỏng tới lúc dùng lại được.

## 8. Phát hành bản mới, quay lại bản trước
Trên máy build: `SERVER=quantri@<máy chủ> deploy/release.sh <phiên bản>`. Script tự sao lưu trước, đổi bản, chờ phần mềm chạy, không chạy được thì tự quay lại.

Bản mới chạy nhưng có lỗi nghiệp vụ:
```bash
sudo /opt/fieldsalesdms/current/deploy/rollback.sh             # về bản trước
ls /opt/fieldsalesdms/releases/                                # các bản còn giữ (3 bản)
sudo /opt/fieldsalesdms/current/deploy/rollback.sh 2027.01.03-1   # về một bản cụ thể
```
Không cần khôi phục CSDL, trừ khi ghi chú phát hành nói rõ.

## 9. Ổ đầy, thêm ổ, thay ổ gương hỏng
**Xem dung lượng:**
```bash
df -h / /srv/fieldsales-hdd
sudo du -sh /var/lib/fieldsalesdms/uploads /srv/fieldsales-hdd/backup /srv/fieldsales-hdd/wal /srv/fieldsales-hdd/base
```
**Ổ sao lưu đầy:** giảm số bản giữ trong `/etc/fieldsalesdms/backup.conf` (`KEEP_DAILY`, `KEEP_WEEKLY`, `KEEP_MONTHLY`), chạy lại sao lưu (bản thừa tự xóa). WAL quá nhiều: chạy `sudo systemctl start fieldsales-basebackup` để có bản gốc mới, WAL cũ tự dọn.

**Thay ổ gương hỏng** (`cat /proc/mdstat` thấy `[U_]`, hoặc có thư từ `mdadm`):
```bash
sudo mdadm --detail /dev/md1                       # ổ nào "faulty"
sudo mdadm /dev/md1 --fail /dev/sdc --remove /dev/sdc
# tắt máy, thay ổ cùng dung lượng hoặc lớn hơn, bật máy
sudo mdadm /dev/md1 --add /dev/sdc
watch cat /proc/mdstat                             # chờ chép lại xong
```
Ổ SSD hệ thống (`md0`) làm tương tự, thêm bước chép phân vùng khởi động theo hướng dẫn của Ubuntu. Phần mềm vẫn chạy trong lúc thay.

**Thêm ổ cho ảnh:** gắn ổ mới (mã hóa LUKS như `deploy.md` bước 2), chép `/var/lib/fieldsalesdms/uploads` sang bằng `rsync -a`, dừng phần mềm, đổi `Storage__UploadsPath` trong `fieldsalesdms.env`, chạy lại.

## 10. Cấp mật khẩu tạm (quên mật khẩu)
Làm trên màn hình, không cần vào máy chủ.
1. Giám sát (hoặc Trưởng phòng) vào **Thiết lập → Người dùng**, mở tài khoản.
2. Bấm **Cấp mật khẩu tạm**. Mật khẩu hiện một lần; đọc cho người dùng hoặc đưa tận tay.
3. Người dùng đăng nhập bằng mật khẩu tạm, phần mềm bắt đổi ngay. Các máy đang đăng nhập của người đó bị đăng xuất.

Trưởng phòng hoặc Tổng hợp mất điện thoại có ứng dụng xác thực: dùng một trong 10 mã dự phòng đã in khi bật hai lớp, rồi bật lại hai lớp trên điện thoại mới. Mất cả mã dự phòng: phần mềm **chưa có nút** tắt hai lớp cho người khác; người trông máy chủ làm bằng lệnh dưới đây (thay số điện thoại), ghi lại vào sổ vì thao tác này không vào nhật ký sửa đổi. Lần đăng nhập sau, người đó phải bật lại hai lớp.
```bash
sudo -u postgres psql -d fieldsalesdms -c "UPDATE \"AspNetUsers\" SET \"TwoFactorEnabled\" = false, \"SecurityStamp\" = gen_random_uuid()::text WHERE \"UserName\" = '09XXXXXXXX'"
```

## 11. Mất máy, nghỉ việc
1. **Đăng xuất máy đó:** Thiết lập → Người dùng → mở tài khoản → phần **Máy đang đăng nhập** → **Đăng xuất** máy bị mất (hoặc **Đăng xuất mọi máy**). Có hiệu lực trong vòng một phút.
2. **Gỡ máy khỏi mạng** (nếu dùng Tailscale/Headscale): trên bảng quản trị, xóa thiết bị tên `rep-NN`.
3. Nghỉ việc: chuyển trạng thái tài khoản theo màn hình (bàn giao khu vực trước), rồi khóa. Dữ liệu và chứng từ của người đó vẫn giữ.
4. Có máy mới: làm lại buổi bàn giao (mục 12) bước 1–2.

## 12. Buổi bàn giao máy cho chuyên viên mới
Giám sát làm cùng chuyên viên tại văn phòng, tick từng bước trên màn hình tài khoản:
1. Cài phần mềm kết nối (nếu đường kết nối cần), đưa máy vào mạng bằng mã dùng một lần do văn phòng tạo, đặt tên máy `rep-NN`.
2. Mở trang, thêm ra màn hình chính, cho phép vị trí và máy ảnh.
3. Đăng nhập bằng mật khẩu tạm; **chuyên viên tự gõ mật khẩu mới**, Giám sát không nhìn.
4. Đọc màn giải thích về vị trí, bấm "Tôi đã hiểu", ký văn bản giấy.
5. Lập thử một phiếu ở chế độ tập (không tính số liệu), rồi xóa.

## 13. Nhật ký sửa đổi báo "đứt"
`/health` báo `audit_chain` không tốt, hoặc việc chạy ban đêm kiểm nhật ký báo lỗi: có dòng nhật ký bị sửa hoặc xóa thẳng trong CSDL, ngoài phần mềm. Phần mềm vẫn chạy bình thường.
1. **Không sửa gì thêm.** Ghi lại thời điểm, chụp kết quả lệnh dưới đây:
```bash
sudo -u postgres psql -d fieldsalesdms -At -f /opt/fieldsalesdms/current/deploy/sql/verify-audit-chain.sql
# kết quả: dòng đầu tiên bị đứt | Id cuối | mã băm cuối
sudo ls -l /var/lib/fieldsalesdms/audit-anchor/ | tail
```
2. So với các tệp mốc hằng đêm trong `audit-anchor` và trong bản sao lưu: tìm đêm cuối cùng còn liền mạch.
3. Báo Trưởng phòng. Ai có quyền vào thẳng CSDL (tài khoản `postgres`, `fieldsales`) trong khoảng thời gian đó? Xem `sudo journalctl _COMM=psql` và lịch sử đăng nhập máy chủ (`last`).
4. Muốn lấy lại nội dung gốc: khôi phục bản sao lưu đêm còn liền mạch sang CSDL khác (mục 5, `--target-db`) và so.

## 14. Phiếu "Cần sửa"
Phiếu gửi từ hàng đợi bị thiếu hàng trên tay, hoặc rơi vào ngày đã chốt, thì nằm ở trạng thái **Cần sửa**, chưa tính vào bán.
- Thiếu hàng: chuyên viên thấy phiếu ở màn **Hôm nay**, sửa số lượng hoặc nhập thêm phiếu nhận hàng rồi gửi lại.
- Ngày đã chốt: Tổng hợp hoặc Trưởng phòng mở **Tra cứu chứng từ**, tìm phiếu, chọn **Nhận vào sổ** (bắt buộc ghi lý do) hoặc trả lại chuyên viên.
- Không ai được xóa phiếu; phiếu sai thì hủy có lý do.

## 15. Vá hệ điều hành và .NET hằng tháng
Bản vá bảo mật Ubuntu tự cài mỗi đêm (`unattended-upgrades`). Mỗi tháng một lần, ngày nghỉ, báo trước cho chuyên viên:
```bash
sudo systemctl start fieldsales-backup                 # sao lưu trước
sudo apt update && sudo apt full-upgrade -y        # gồm bản vá .NET (aspnetcore-runtime-10.0) và PostgreSQL bản nhỏ
dotnet --list-runtimes
sudo reboot
# sau khi máy lên:
curl -s http://127.0.0.1:5000/health ; echo
```
Phát hành bản tự chứa (không cài .NET riêng) thì vá .NET bằng cách phát hành lại.

## 16. Diễn tập khôi phục mỗi quý
Mỗi quý một lần: lấy bản sao lưu mới nhất (lần lượt từ ổ HDD, ổ USB, nơi lưu ngoài văn phòng), khôi phục lên máy dự phòng theo mục 7, mở phần mềm, đăng nhập, xem vài ảnh, đo thời gian. Ghi biên bản dưới đây.

**Thử tải** (khi đổi máy chủ hoặc khi số chuyên viên tăng nhiều): trên máy build chạy
`FIELDSALES_PERF=1 FIELDSALES_LOAD_REPS=300 dotnet test --filter "FullyQualifiedName~VisitBurstLoadTests"` (đo phần mềm và CSDL, không qua mạng); mục tiêu không lỗi, 95% yêu cầu dưới 500 ms. Trên máy thật: nhờ vài chuyên viên gửi phiếu cùng lúc giờ cao điểm, xem `journalctl -u fieldsalesdms` thời gian xử lý.

### Biên bản diễn tập khôi phục
| Ngày | Người làm | Bản sao lưu (tệp, lấy từ đâu) | Máy khôi phục | Thời gian (từ lúc bắt đầu tới lúc dùng được) | Kết quả (đăng nhập, ảnh, số dòng khớp) | Ghi chú |
|---|---|---|---|---|---|---|
| 2026-12-17 | Thử trong container (người phát triển) | Bản tạo bằng `backup.sh` trên dữ liệu thử | Container PostgreSQL 16 khác | 2 giây (CSDL vài trăm dòng) | Khớp số dòng mọi bảng, nhật ký liền mạch; chưa chạy phần mềm trên bản khôi phục | Chưa phải máy thật; làm lại khi có máy chủ (nghiệm thu M8) |
| | | | | | | |

## 17. Nạp danh sách tỉnh, xã thật
Làm một lần trước khi nạp dữ liệu thật (Nạp dữ liệu, bước 1 "Phân hiệu và khu vực" cần xã đã có), và mỗi khi Nhà nước đổi địa giới. Không tự gõ hay đoán mã xã.
1. Phòng Thị trường tải danh mục và mã số đơn vị hành chính chính thức (bản áp dụng từ 01/07/2025), lọc **các tỉnh phòng phụ trách**.
2. Chép vào `data/seed/communes.csv` (và `commune_aliases.csv` nếu muốn khớp tên xã cũ) đúng mẫu ở `data/seed/README.md`; `provinces.csv` đã có đủ 34 tỉnh. Lưu "CSV UTF-8", giữ số 0 đầu mã.
3. Danh mục hành chính là dữ liệu công khai, đưa vào repo bằng một commit riêng rồi phát hành theo mục 8 (tệp đi kèm phần mềm ở `/opt/fieldsalesdms/current/seed/`).
   Cần nạp gấp chưa kịp phát hành: chép 3 tệp vào `/var/lib/fieldsalesdms/seed/`, thêm dòng `Seed__GeoFolder=/var/lib/fieldsalesdms/seed` vào `/etc/fieldsalesdms/fieldsalesdms.env`, `sudo systemctl restart fieldsalesdms`.
4. Trưởng phòng vào **Cấu hình → Địa bàn**, bấm **Nạp lại danh mục địa bàn**. Có dòng lỗi thì màn hình báo số dòng và tên tệp (thường là thiếu cột hoặc mã tỉnh sai); sửa tệp rồi bấm lại, nạp lại không nhân đôi.
5. Kiểm: tìm vài xã quen trên màn Địa bàn, đếm số xã của từng tỉnh khớp danh mục chính thức.

Các xã "(demo)" mã `DEMO01…` chỉ do bộ dữ liệu mẫu tạo ở máy phát triển; bản vận hành không chạy bộ mẫu.

## 18. Nâng PostgreSQL lên bản chính mới
Bản vận hành dùng **PostgreSQL 16** (bản có sẵn của Ubuntu 24.04, cùng bản với máy phát triển và bộ test, được hỗ trợ tới 11/2028). Trước 11/2028 lên bản chính mới bằng `pg_upgradecluster` (dùng `pg_upgrade` của PostgreSQL) theo hướng dẫn sẽ viết chi tiết ở mục này khi chọn bản đích. Nguyên tắc: đổi cùng lúc máy chủ, `docker-compose.dev.yml` và ảnh Testcontainers (`tests/FieldSalesDms.Tests/AppFixture.cs`); chạy đủ bộ test trên bản mới; sao lưu và diễn tập khôi phục (mục 16) trước và sau khi nâng.
