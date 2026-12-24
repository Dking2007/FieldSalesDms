#!/usr/bin/env bash
# Quay về bản phát hành trước (runbook.md "Quay lại bản trước"). Chạy bằng root.
#   rollback.sh [phiên bản]   (mặc định: bản ghi trong /opt/fieldsalesdms/previous)
# Migration theo nguyên tắc "mở rộng trước, thu hẹp sau" (operations-security §6) nên bản trước chạy được với CSDL mới;
# chỉ khôi phục CSDL (restore.sh) khi ghi chú phát hành nói rõ.
set -euo pipefail
base=/opt/fieldsalesdms
[[ $EUID -eq 0 ]] || { echo "Chạy bằng root (sudo)" >&2; exit 1; }
target=${1:-$(cat "$base/previous" 2>/dev/null || true)}
[[ -n "$target" && -f "$base/releases/$target/FieldSalesDms.Web.dll" ]] || { echo "Không có bản trước để quay về ($target)" >&2; exit 1; }
cur=$(basename "$(readlink -f "$base/current")")
ln -sfn "releases/$target" "$base/current.new"
mv -Tf "$base/current.new" "$base/current"
echo "$cur" > "$base/previous"
systemctl restart fieldsalesdms
"$base/current/deploy/wait-healthy.sh" || { echo "Bản $target cũng không lên; xem journalctl -u fieldsalesdms" >&2; exit 1; }
echo "Đã quay về bản $target (bản vừa bỏ: $cur)."
