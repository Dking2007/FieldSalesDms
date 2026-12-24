#!/bin/sh
# Sao lưu CSDL và TỰ KHÔI PHỤC THỬ trước khi mã hóa (M8 Review Focus 4).
#   dump-verify.sh <tên CSDL> <thư mục làm việc> <thư mục chứa manifest.sql, verify-audit-chain.sql>
# Kết nối theo biến PG* (PGHOST, PGUSER...) hoặc mặc định của psql. backup.sh chạy script này bằng tài khoản postgres.
# Viết bằng sh thuần (không cần bash) để test chạy đúng script này trong container PostgreSQL alpine.
#
# 1. Mở một giao dịch REPEATABLE READ, xuất snapshot; ghi bản kê (manifest.sql) và chạy pg_dump trên CÙNG snapshot đó,
#    nên số dòng trong bản kê khớp tuyệt đối với bản dump dù có người đang ghi.
# 2. Khôi phục bản dump vào CSDL tạm, ghi bản kê lần nữa, so từng ký tự với bản kê gốc.
# 3. Kiểm chuỗi băm nhật ký trên CSDL tạm (verify-audit-chain.sql) không đứt.
# 4. Xóa CSDL tạm. Lệch ở bất kỳ bước nào: in lỗi, mã thoát khác 0.
# Kết quả: <thư mục>/db.dump, <thư mục>/manifest-db.json.
set -eu

if [ $# -ne 3 ]; then
    echo "Cách dùng: $0 <tên CSDL> <thư mục làm việc> <thư mục SQL>" >&2
    exit 64
fi
DB=$1
W=$2
SQL=$3
VERIFY_DB="${DB}_verify_$$"

cleanup() { dropdb --if-exists "$VERIFY_DB" >/dev/null 2>&1 || true; }
trap cleanup EXIT INT TERM

for f in manifest.sql verify-audit-chain.sql; do
    [ -r "$SQL/$f" ] || { echo "Thiếu $SQL/$f" >&2; exit 66; }
done
rm -f "$W/db.dump" "$W/dump.rc" "$W/manifest-db.json" "$W/manifest-verify.json"

psql -X -q -v ON_ERROR_STOP=1 -At -d "$DB" <<SQL_END
BEGIN ISOLATION LEVEL REPEATABLE READ, READ ONLY;
SELECT pg_export_snapshot() AS snap \gset
\setenv FIELDSALES_SNAPSHOT :snap
\o $W/manifest-db.json
\i $SQL/manifest.sql
\o
\! pg_dump --snapshot="\$FIELDSALES_SNAPSHOT" -Fc -Z 6 --no-owner -d "$DB" -f "$W/db.dump"; echo \$? > "$W/dump.rc"
COMMIT;
SQL_END

if [ "$(cat "$W/dump.rc" 2>/dev/null || echo 1)" != 0 ] || [ ! -s "$W/db.dump" ]; then
    echo "pg_dump không thành công" >&2
    exit 1
fi

createdb "$VERIFY_DB"
pg_restore --no-owner --no-privileges --exit-on-error -d "$VERIFY_DB" "$W/db.dump"
psql -X -q -v ON_ERROR_STOP=1 -At -d "$VERIFY_DB" -f "$SQL/manifest.sql" > "$W/manifest-verify.json"
if ! cmp -s "$W/manifest-db.json" "$W/manifest-verify.json"; then
    echo "Bản khôi phục thử KHÔNG khớp bản gốc (số dòng hoặc nhật ký):" >&2
    diff "$W/manifest-db.json" "$W/manifest-verify.json" >&2 || true
    exit 1
fi

chain=$(psql -X -q -v ON_ERROR_STOP=1 -At -d "$VERIFY_DB" -f "$SQL/verify-audit-chain.sql")
first_broken=${chain%%|*}
if [ -n "$first_broken" ]; then
    echo "Chuỗi băm nhật ký trong bản sao lưu bị đứt từ dòng $first_broken" >&2
    exit 1
fi
rm -f "$W/dump.rc" "$W/manifest-verify.json"
echo "Đã khôi phục thử bản dump: khớp số dòng mọi bảng, chuỗi băm nhật ký liền mạch ($chain)"
