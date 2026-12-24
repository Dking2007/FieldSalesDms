#!/usr/bin/env bash
# Khôi phục từ một bản sao lưu của backup.sh (runbook.md "Khôi phục từ bản sao lưu đêm").
#   restore.sh <tệp .tar.gpg> [--target-db tên] [--files-to thư mục] [--replace] [--skip-files]
# Mặc định: CSDL fieldsalesdms, tệp vào /var/lib/fieldsalesdms. CSDL đích đã có thì phải thêm --replace (xóa rồi tạo lại);
# khi đó dịch vụ fieldsalesdms phải đang dừng. Thử khôi phục sang CSDL khác: --target-db fieldsalesdms_thu --skip-files.
# Các bước: kiểm sha256 → giải mã → đọc bản kê → pg_restore → so số dòng mọi bảng và chuỗi băm nhật ký với bản kê → giải nén tệp.
set -euo pipefail
umask 077
# shellcheck source-path=SCRIPTDIR source=common.sh
source "$(dirname "$0")/common.sh"

usage() { echo "Cách dùng: $0 <tệp .tar.gpg> [--target-db tên] [--files-to thư mục] [--replace] [--skip-files]" >&2; exit 64; }
[[ $# -ge 1 ]] || usage
file=$(readlink -f "$1"); shift
target_db=$DB
files_to=$DATA_DIR
replace=no
skip_files=no
while [[ $# -gt 0 ]]; do
    case $1 in
        --target-db) target_db=${2:?}; shift 2 ;;
        --files-to) files_to=${2:?}; shift 2 ;;
        --replace) replace=yes; shift ;;
        --skip-files) skip_files=yes; shift ;;
        *) usage ;;
    esac
done
[[ $EUID -eq 0 ]] || die "Chạy bằng root (sudo)."
[[ -r "$file" ]] || die "Không thấy tệp $file"
[[ -r "$PASSPHRASE_FILE" ]] || die "Không đọc được tệp mật khẩu $PASSPHRASE_FILE (máy mới: tạo tệp từ mật khẩu in giấy, quyền 0600)"
started=$(date +%s)

# 1. Kiểm tệp còn nguyên
if [[ -r "$file.sha256" ]]; then
    (cd "$(dirname "$file")" && sha256sum -c --quiet "$(basename "$file").sha256") || die "Mã kiểm sha256 không khớp, tệp bị hỏng hoặc bị sửa"
    log "Mã kiểm sha256 khớp"
else
    log "CẢNH BÁO: không có tệp $file.sha256, bỏ qua bước kiểm mã"
fi

# 2. Giải mã, giải nén vào thư mục tạm
work=$(mktemp -d /tmp/fieldsales-restore.XXXXXX)
trap 'rm -rf "$work"' EXIT
chmod 711 "$work"
export GNUPGHOME="$work/gnupg"
mkdir -m 700 "$GNUPGHOME"
gpg --batch --quiet --pinentry-mode loopback --passphrase-file "$PASSPHRASE_FILE" -d "$file" | tar -C "$work" -xf -
[[ -s "$work/db.dump" && -s "$work/manifest.json" ]] || die "Bản sao lưu thiếu db.dump hoặc manifest.json"
log "Bản sao lưu: $(head -c 300 "$work/manifest.json")…"
# Phần "db" của bản kê là đúng chuỗi manifest.sql in ra lúc sao lưu
sed -e 's/^.*,"db"://' -e 's/}$//' "$work/manifest.json" > "$work/expected.json"
chmod 644 "$work/db.dump" "$work/expected.json"

# 3. CSDL đích
exists=$(as_pg psql -X -At -d postgres -c "SELECT 1 FROM pg_database WHERE datname = '$target_db'")
if [[ $exists == 1 ]]; then
    [[ $replace == yes ]] || die "CSDL $target_db đã có. Thêm --replace để xóa và khôi phục đè (dừng dịch vụ trước: systemctl stop fieldsalesdms)"
    if [[ $target_db == "$DB" ]] && systemctl is-active --quiet fieldsalesdms 2>/dev/null; then
        die "Dịch vụ fieldsalesdms đang chạy. Dừng trước: systemctl stop fieldsalesdms"
    fi
    as_pg dropdb "$target_db"
fi
as_pg createdb -O "$DB_OWNER" "$target_db"
as_pg pg_restore --no-owner --no-privileges --role="$DB_OWNER" --exit-on-error -d "$target_db" "$work/db.dump"
log "Đã khôi phục CSDL $target_db"

# 4. So với bản kê
as_pg psql -X -q -v ON_ERROR_STOP=1 -At -d "$target_db" -f "$SQL_DIR/manifest.sql" > "$work/actual.json"
if ! cmp -s "$work/expected.json" "$work/actual.json"; then
    diff "$work/expected.json" "$work/actual.json" >&2 || true
    die "Số dòng sau khôi phục không khớp bản kê"
fi
chain=$(as_pg psql -X -q -v ON_ERROR_STOP=1 -At -d "$target_db" -f "$SQL_DIR/verify-audit-chain.sql")
[[ -z ${chain%%|*} ]] || die "Chuỗi băm nhật ký đứt từ dòng ${chain%%|*}"
log "Khớp bản kê: số dòng mọi bảng, nhật ký sửa đổi liền mạch ($chain)"

# 5. Tệp: ảnh, gói lưu trữ, khóa Data Protection (cookie cũ vẫn dùng được), mốc nhật ký
if [[ $skip_files == no ]]; then
    mkdir -p "$files_to"
    tar -C "$files_to" -xzf "$work/files.tar.gz"
    if id fieldsales >/dev/null 2>&1; then chown -R fieldsales:fieldsales "$files_to"; fi
    chmod 700 "$files_to/keys" 2>/dev/null || true
    log "Đã giải nén tệp vào $files_to"
    if [[ -r "$work/fieldsalesdms.env" ]]; then
        install -m 600 "$work/fieldsalesdms.env" /etc/fieldsalesdms/fieldsalesdms.env.from-backup 2>/dev/null \
            && log "Tệp cấu hình trong bản sao lưu: /etc/fieldsalesdms/fieldsalesdms.env.from-backup (so với tệp đang dùng rồi xóa)"
    fi
fi
log "Xong sau $(( $(date +%s) - started )) giây. Khởi động lại: systemctl start fieldsalesdms, rồi kiểm curl http://127.0.0.1:5000/healthz"
