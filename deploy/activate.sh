#!/usr/bin/env bash
# Bật một bản đã chép vào /opt/fieldsalesdms/releases/<phiên bản> (release.sh gọi; chạy tay được). Chạy bằng root.
#   activate.sh <phiên bản> [--no-backup]
# Sao lưu trước (migration chạy lúc ứng dụng khởi động) → current trỏ sang bản mới → khởi động lại → chờ /healthz 60 giây
# → không đạt: quay về bản trước. Giữ 3 bản gần nhất, không bao giờ xóa bản đang chạy và bản trước nó.
set -euo pipefail
base=/opt/fieldsalesdms
ver=${1:?Cách dùng: $0 <phiên bản> [--no-backup]}
backup=yes
[[ ${2:-} == --no-backup ]] && backup=no
[[ $EUID -eq 0 ]] || { echo "Chạy bằng root (sudo)" >&2; exit 1; }
[[ -f "$base/releases/$ver/FieldSalesDms.Web.dll" ]] || { echo "Không thấy $base/releases/$ver/FieldSalesDms.Web.dll" >&2; exit 1; }

chown -R root:root "$base/releases/$ver"
chmod -R go-w "$base/releases/$ver"
prev=$(readlink -f "$base/current" 2>/dev/null || true)
if [[ "$prev" == "$base/releases/$ver" ]]; then echo "Bản $ver đang chạy rồi"; exit 0; fi

if [[ $backup == yes && -n "$prev" ]]; then
    echo "Sao lưu trước khi đổi bản…"
    "$prev/deploy/backup/backup.sh"
fi

[[ -n "$prev" ]] && basename "$prev" > "$base/previous"
ln -sfn "releases/$ver" "$base/current.new"
mv -Tf "$base/current.new" "$base/current"
systemctl daemon-reload
systemctl restart fieldsalesdms

if "$base/current/deploy/wait-healthy.sh"; then
    echo "Bản $ver đã chạy."
else
    echo "Bản $ver không lên trong 60 giây, quay về bản trước." >&2
    journalctl -u fieldsalesdms -n 40 --no-pager >&2 || true
    [[ -n "$prev" ]] && "$base/current/deploy/rollback.sh"
    exit 1
fi

# Giữ 3 bản mới nhất (theo thời gian chép), trừ bản đang chạy và bản trước
keep_cur=$(basename "$(readlink -f "$base/current")")
keep_prev=$(cat "$base/previous" 2>/dev/null || true)
find "$base/releases" -mindepth 1 -maxdepth 1 -type d -printf '%T@ %f\n' | sort -rn | tail -n +4 | cut -d' ' -f2- |
while IFS= read -r old; do
    [[ $old == "$keep_cur" || $old == "$keep_prev" ]] && continue
    rm -rf "${base:?}/releases/$old"
    echo "Xóa bản cũ $old"
done
