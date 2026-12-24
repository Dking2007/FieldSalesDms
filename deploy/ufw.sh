#!/usr/bin/env bash
# Tường lửa máy chủ (docs/deploy.md mục 10). Chạy lại được. Chặn mọi kết nối vào, trừ:
#   - SSH từ dải LAN văn phòng (LAN_CIDR), chỉ đăng nhập bằng khóa (đặt trong sshd_config, xem deploy.md);
#   - HTTPS 443 trên giao diện của đường kết nối đã chọn (HTTPS_IFACE): tailscale0 (Tailscale/Headscale), wg0 (trạm chuyển tiếp).
#     Chưa chọn đường kết nối thì để trống: không mở 443.
#   sudo LAN_CIDR=192.168.1.0/24 HTTPS_IFACE=tailscale0 deploy/ufw.sh
set -euo pipefail
[[ $EUID -eq 0 ]] || { echo "Chạy bằng root (sudo)" >&2; exit 1; }
lan=${LAN_CIDR:?Đặt LAN_CIDR, ví dụ 192.168.1.0/24}
iface=${HTTPS_IFACE:-}

ufw default deny incoming
ufw default allow outgoing
ufw allow from "$lan" to any port 22 proto tcp comment 'SSH tu LAN van phong'
if [[ -n $iface ]]; then
    ufw allow in on "$iface" to any port 443 proto tcp comment 'HTTPS FieldSalesDms'
fi
# Ứng dụng (5000) và PostgreSQL (5432) chỉ nghe 127.0.0.1, không cần luật; chặn thêm cho chắc
ufw deny 5000/tcp
ufw deny 5432/tcp
ufw --force enable
ufw status verbose
