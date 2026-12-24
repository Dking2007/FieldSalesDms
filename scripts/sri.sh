#!/usr/bin/env bash
# Ghim mã băm SHA-384 của thư viện JS/CSS chép sẵn trong wwwroot/lib (libman.json), dạng thuộc tính integrity của SRI.
# Chạy lại sau mỗi lần cập nhật thư viện, commit kèm tệp kết quả; test Sri_lib_files_match_pinned_hashes đỏ khi tệp bị đổi mà chưa ghim lại.
# Thư viện phục vụ từ chính máy chủ (không dùng CDN), nên trang không cần thuộc tính integrity; khi nào dùng CDN thì
# lấy giá trị ở tệp này gắn vào thẻ <script>/<link> kèm crossorigin="anonymous".
#   scripts/sri.sh            # ghi src/FieldSalesDms.Web/lib-integrity.txt
set -euo pipefail
root=$(cd "$(dirname "$0")/.." && pwd)
lib="$root/src/FieldSalesDms.Web/wwwroot/lib"
out="$root/src/FieldSalesDms.Web/lib-integrity.txt"
cd "$lib"
find . -type f \( -name '*.js' -o -name '*.css' \) -printf '%P\n' | LC_ALL=C sort | while IFS= read -r f; do
    printf 'sha384-%s  %s\n' "$(openssl dgst -sha384 -binary "$f" | openssl base64 -A)" "$f"
done > "$out"
echo "Đã ghi $(wc -l < "$out") mã băm vào ${out#"$root"/}"
