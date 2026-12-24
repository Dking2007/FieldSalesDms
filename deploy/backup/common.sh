# Dùng chung cho các script sao lưu (source, không chạy riêng).
# shellcheck shell=bash disable=SC2034
# Mặc định; /etc/fieldsalesdms/backup.conf ghi đè (biến môi trường FIELDSALES_BACKUP_CONF đổi được đường dẫn, để thử).
DB=fieldsalesdms
DB_OWNER=fieldsales
DATA_DIR=/var/lib/fieldsalesdms
BACKUP_DIR=/srv/fieldsales-hdd/backup
PASSPHRASE_FILE=/etc/fieldsalesdms/backup.pass
APP_ENV=/etc/fieldsalesdms/fieldsalesdms.env
KEEP_DAILY=7
KEEP_WEEKLY=4
KEEP_MONTHLY=12
OFFSITE_TARGET=
OFFSITE_SSH_KEY=/etc/fieldsalesdms/offsite_ed25519
# Chạy lệnh PostgreSQL bằng tài khoản postgres (xác thực peer). Đặt PG_AS= (trống) để chạy bằng người hiện tại.
PG_AS=postgres

CONF=${FIELDSALES_BACKUP_CONF:-/etc/fieldsalesdms/backup.conf}
if [[ -r "$CONF" ]]; then
    # shellcheck source=/dev/null
    source "$CONF"
fi

HERE=$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)
SQL_DIR=$(cd "$HERE/../sql" && pwd)
STATUS_DIR="$DATA_DIR/backup"

log() { printf '%s %s\n' "$(date -u +%FT%TZ)" "$*"; }
die() { log "LỖI: $*" >&2; exit 1; }

as_pg() {
    if [[ -n "$PG_AS" && "$(id -un)" != "$PG_AS" ]]; then runuser -u "$PG_AS" -- "$@"; else "$@"; fi
}
