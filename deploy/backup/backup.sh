#!/usr/bin/env bash
# Sao lưu hằng đêm (fieldsales-backup.timer, 03:30 giờ Việt Nam; lifecycle.md §5–6, operations-security §10.5).
# Chạy bằng root. Các bước:
#   1. dump-verify.sh (bằng tài khoản postgres): pg_dump và bản kê trên cùng snapshot, TỰ KHÔI PHỤC THỬ vào CSDL tạm,
#      so số dòng mọi bảng và chuỗi băm nhật ký; lệch thì dừng, không tạo bản sao lưu.
#   2. manifest.json: thời điểm, phiên bản ứng dụng, phiên bản PostgreSQL, bản kê.
#   3. Tệp: uploads, archive, keys (khóa Data Protection), audit-anchor; kèm tệp cấu hình ứng dụng.
#   4. Gộp một tệp .tar, mã hóa gpg AES256 bằng tệp mật khẩu → .tar.gpg + .sha256.
#   5. Giữ 7 bản ngày, 4 bản tuần (Chủ nhật), 12 bản tháng (ngày 1).
#   6. Ghi $DATA_DIR/backup/last-success (đọc bởi /health), rồi đẩy bản ra ngoài (offsite-sync.sh) nếu đã cấu hình.
# Chạy lại được: mỗi lần tạo tệp tên theo giờ, không sửa bản cũ.
set -euo pipefail
umask 077
# shellcheck source-path=SCRIPTDIR source=common.sh
source "$(dirname "$0")/common.sh"

[[ $EUID -eq 0 ]] || die "Chạy bằng root (sudo)."
[[ -r "$PASSPHRASE_FILE" ]] || die "Không đọc được tệp mật khẩu $PASSPHRASE_FILE"
for cmd in pg_dump pg_restore psql createdb dropdb gpg tar sha256sum flock; do
    command -v "$cmd" >/dev/null || die "Thiếu lệnh $cmd"
done

exec 9>/run/lock/fieldsales-backup.lock
flock -n 9 || die "Đang có một lần sao lưu khác chạy."

started=$(date +%s)
stamp=$(date +%Y%m%d-%H%M)
name="fieldsales-$stamp"
(umask 022 && mkdir -p "$BACKUP_DIR" "$STATUS_DIR")
mkdir -p "$BACKUP_DIR"/{daily,weekly,monthly}
# Tài khoản postgres chỉ đi qua (711), không xem được danh sách bản sao lưu; thư mục làm việc riêng của lần chạy này
chmod 711 "$BACKUP_DIR"
mkdir -p "$BACKUP_DIR/.work"
chmod 711 "$BACKUP_DIR/.work"
work=$(mktemp -d "$BACKUP_DIR/.work/XXXXXX")
trap 'rm -rf "$work"' EXIT

# 1. Dump + khôi phục thử
chown "${PG_AS:-root}" "$work"
as_pg test -w "$work" || die "Tài khoản ${PG_AS:-root} không vào được $work (các thư mục cha của $BACKUP_DIR cần quyền đi qua, ví dụ chmod 711)"
as_pg sh "$HERE/dump-verify.sh" "$DB" "$work" "$SQL_DIR"
chown root "$work"

# 2. Bản kê
app_version=$(basename "$(readlink -f /opt/fieldsalesdms/current 2>/dev/null || echo unknown)")
pg_version=$(as_pg psql -X -At -d "$DB" -c 'SHOW server_version')
printf '{"created_at_utc":"%s","host":"%s","app_version":"%s","postgres_version":"%s","db":%s}\n' \
    "$(date -u +%FT%TZ)" "$(hostname)" "$app_version" "$pg_version" "$(cat "$work/manifest-db.json")" > "$work/manifest.json"

# 3. Tệp của ứng dụng (thư mục nào chưa có thì bỏ qua)
dirs=()
for d in uploads archive keys audit-anchor; do [[ -d "$DATA_DIR/$d" ]] && dirs+=("$d"); done
tar -C "$DATA_DIR" -czf "$work/files.tar.gz" "${dirs[@]}"
parts=(db.dump manifest.json files.tar.gz)
if [[ -r "$APP_ENV" ]]; then cp "$APP_ENV" "$work/fieldsalesdms.env"; parts+=(fieldsalesdms.env); fi

# 4. Gộp và mã hóa
tar -C "$work" -cf "$work/$name.tar" "${parts[@]}"
export GNUPGHOME="$work/gnupg"
mkdir -m 700 "$GNUPGHOME"
gpg --batch --yes --quiet --pinentry-mode loopback --passphrase-file "$PASSPHRASE_FILE" \
    --symmetric --cipher-algo AES256 --compress-algo none -o "$work/$name.tar.gpg" "$work/$name.tar"
(cd "$work" && sha256sum "$name.tar.gpg" > "$name.tar.gpg.sha256")
mv "$work/$name.tar.gpg" "$work/$name.tar.gpg.sha256" "$BACKUP_DIR/daily/"

# 5. Bản tuần, tháng là liên kết cứng tới bản ngày (không tốn thêm chỗ); xóa bản cũ quá số giữ
link_copy() { ln -f "$BACKUP_DIR/daily/$name.tar.gpg" "$1/" 2>/dev/null || cp "$BACKUP_DIR/daily/$name.tar.gpg" "$1/"; cp "$BACKUP_DIR/daily/$name.tar.gpg.sha256" "$1/"; }
if [[ $(date +%u) -eq 7 ]]; then link_copy "$BACKUP_DIR/weekly"; fi
if [[ $(date +%d) == 01 ]]; then link_copy "$BACKUP_DIR/monthly"; fi
prune() {
    local dir=$1 keep=$2 old
    while IFS= read -r old; do
        rm -f "$old" "$old.sha256"
        log "Xóa bản cũ $old"
    done < <(find "$dir" -maxdepth 1 -name 'fieldsales-*.tar.gpg' -printf '%f\n' | sort -r | tail -n +"$((keep + 1))" | sed "s|^|$dir/|")
}
prune "$BACKUP_DIR/daily" "$KEEP_DAILY"
prune "$BACKUP_DIR/weekly" "$KEEP_WEEKLY"
prune "$BACKUP_DIR/monthly" "$KEEP_MONTHLY"

# 6. Đánh dấu thành công cho /health (ứng dụng chạy bằng fieldsales phải đọc được)
date -u +%FT%TZ > "$STATUS_DIR/last-success"
chmod 755 "$STATUS_DIR"
chmod 644 "$STATUS_DIR/last-success"
size=$(du -h "$BACKUP_DIR/daily/$name.tar.gpg" | cut -f1)
log "Sao lưu xong: $BACKUP_DIR/daily/$name.tar.gpg ($size, $(( $(date +%s) - started )) giây)"

if [[ -n "$OFFSITE_TARGET" ]]; then
    "$HERE/offsite-sync.sh"
else
    log "Chưa cấu hình bản ngoài văn phòng (OFFSITE_TARGET), bỏ qua."
fi
