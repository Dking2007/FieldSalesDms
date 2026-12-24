#!/usr/bin/env bash
# Bản thứ 3 ngoài văn phòng, máy lưu trữ đặt tại Việt Nam (security.md; Câu hỏi mở 7 của M8 — nơi đặt chưa chọn).
# rsync qua SSH bằng khóa chỉ dùng cho việc này; KHÔNG --delete: máy văn phòng không xóa được gì ở máy đích
# (chống mã độc tống tiền). Máy đích tự xóa bản cũ. backup.sh gọi script này sau khi sao lưu xong.
set -euo pipefail
# shellcheck source-path=SCRIPTDIR source=common.sh
source "$(dirname "$0")/common.sh"

if [[ -z "$OFFSITE_TARGET" ]]; then
    log "Chưa cấu hình OFFSITE_TARGET trong $CONF, bỏ qua."
    exit 0
fi
[[ -r "$OFFSITE_SSH_KEY" ]] || die "Không đọc được khóa SSH $OFFSITE_SSH_KEY"
rsync -a --include='fieldsales-*.tar.gpg' --include='fieldsales-*.tar.gpg.sha256' --exclude='*' \
    -e "ssh -i $OFFSITE_SSH_KEY -o BatchMode=yes -o StrictHostKeyChecking=yes" \
    "$BACKUP_DIR/daily/" "$OFFSITE_TARGET/"
date -u +%FT%TZ > "$STATUS_DIR/last-offsite"
chmod 644 "$STATUS_DIR/last-offsite"
log "Đã đẩy bản sao lưu ra $OFFSITE_TARGET"
