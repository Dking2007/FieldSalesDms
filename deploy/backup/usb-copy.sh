#!/usr/bin/env bash
# Bản thứ 2 trên ổ USB mã hóa LUKS, cắm luân phiên 1 trong 2 ổ (không cắm thường trực). Chạy tay:
#   sudo usb-copy.sh /dev/sdX1
# Mở khóa ổ (hỏi mật khẩu ổ), chép các bản sao lưu còn thiếu (không xóa gì trên ổ trừ bản quá 400 ngày), đóng ổ,
# ghi nhật ký ổ nào, ngày nào vào /var/log/fieldsalesdms/usb-copy.log. Rút ổ ra cất nơi khác sau khi chạy xong.
set -euo pipefail
# shellcheck source-path=SCRIPTDIR source=common.sh
source "$(dirname "$0")/common.sh"

[[ $# -eq 1 ]] || { echo "Cách dùng: $0 /dev/sdX1" >&2; exit 64; }
dev=$1
[[ $EUID -eq 0 ]] || die "Chạy bằng root (sudo)."
[[ -b "$dev" ]] || die "Không thấy ổ $dev (xem lsblk)"
name=fieldsales-usb
mnt=/mnt/$name
uuid=$(blkid -s UUID -o value "$dev" || echo "?")

cleanup() {
    mountpoint -q "$mnt" && umount "$mnt"
    [[ -e /dev/mapper/$name ]] && cryptsetup close "$name"
    return 0
}
trap cleanup EXIT

cryptsetup open "$dev" "$name"
mkdir -p "$mnt"
mount "/dev/mapper/$name" "$mnt"
mkdir -p "$mnt/fieldsales"
for kind in daily weekly monthly; do
    [[ -d "$BACKUP_DIR/$kind" ]] && rsync -a --ignore-existing "$BACKUP_DIR/$kind/" "$mnt/fieldsales/$kind/"
done
find "$mnt/fieldsales" -name 'fieldsales-*.tar.gpg*' -mtime +400 -delete
sync
count=$(find "$mnt/fieldsales" -name 'fieldsales-*.tar.gpg' | wc -l)
mkdir -p /var/log/fieldsalesdms
log "Ổ $uuid: chép xong, trên ổ có $count bản" | tee -a /var/log/fieldsalesdms/usb-copy.log
