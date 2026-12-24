#!/usr/bin/env bash
# Bản gốc vật lý hằng tuần (fieldsales-basebackup.timer, Chủ nhật 04:00) cho khôi phục tới một thời điểm cùng WAL lưu ở
# $WAL_DIR (archive_command trong 90-fieldsales.conf). Giữ 4 bản; WAL cũ hơn bản gốc cũ nhất bị dọn bằng pg_archivecleanup.
# Chạy bằng root; lệnh PostgreSQL chạy bằng tài khoản postgres. Các bước khôi phục: runbook.md "Khôi phục tới một thời điểm".
set -euo pipefail
umask 077
# shellcheck source-path=SCRIPTDIR source=common.sh
source "$(dirname "$0")/common.sh"
BASE_DIR=${BASE_DIR:-/srv/fieldsales-hdd/base}
WAL_DIR=${WAL_DIR:-/srv/fieldsales-hdd/wal}
KEEP_BASE=${KEEP_BASE:-4}
PGBIN=${PGBIN:-$(find /usr/lib/postgresql -maxdepth 2 -name bin -type d 2>/dev/null | sort -V | tail -1)}

[[ $EUID -eq 0 ]] || die "Chạy bằng root (sudo)."
exec 9>/run/lock/fieldsales-basebackup.lock
flock -n 9 || die "Đang có một lần chạy khác."

mkdir -p "$BASE_DIR"
chown postgres:postgres "$BASE_DIR"
target="$BASE_DIR/$(date +%Y%m%d)"
[[ ! -e "$target" ]] || die "Đã có $target (mỗi ngày một bản)"
as_pg pg_basebackup -D "$target" -Ft -z -X none --checkpoint=fast --label="fieldsales-$(date +%Y%m%d)"
# Tệp .backup mới nhất trong kho WAL đánh dấu điểm bắt đầu của bản gốc này
as_pg psql -X -q -At -d postgres -c 'SELECT pg_switch_wal()' >/dev/null
sleep 5
start_wal=$(find "$WAL_DIR" -maxdepth 1 -name '*.backup' -printf '%f\n' | sort | tail -1)
[[ -n "$start_wal" ]] || die "Không thấy tệp .backup trong $WAL_DIR; kiểm archive_command"
echo "$start_wal" > "$target/wal-start.txt"
log "Bản gốc $target, WAL bắt đầu $start_wal"

# Giữ KEEP_BASE bản mới nhất; dọn WAL cũ hơn bản gốc cũ nhất còn giữ
find "$BASE_DIR" -mindepth 1 -maxdepth 1 -type d -printf '%f\n' | sort -r | tail -n +"$((KEEP_BASE + 1))" | while IFS= read -r old; do
    rm -rf "${BASE_DIR:?}/$old"
    log "Xóa bản gốc cũ $old"
done
oldest=$(find "$BASE_DIR" -mindepth 1 -maxdepth 1 -type d -printf '%f\n' | sort | head -1)
if [[ -r "$BASE_DIR/$oldest/wal-start.txt" ]]; then
    as_pg "$PGBIN/pg_archivecleanup" "$WAL_DIR" "$(cat "$BASE_DIR/$oldest/wal-start.txt")"
    log "Đã dọn WAL cũ hơn bản gốc $oldest"
fi
