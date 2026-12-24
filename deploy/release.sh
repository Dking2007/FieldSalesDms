#!/usr/bin/env bash
# Phát hành một bản mới (chạy trên máy build, có repo; docs/deploy.md mục 7, technology-analysis §6).
#   SERVER=quantri@192.168.1.10 deploy/release.sh 2026.12.17-1
# 1. dotnet publish ra out/<phiên bản>, kèm thư mục deploy/ (script sao lưu, SQL, systemd)
# 2. rsync sang máy chủ /opt/fieldsalesdms/releases/<phiên bản> (máy chủ cần sudo không hỏi mật khẩu cho rsync, hoặc gõ khi được hỏi)
# 3. Trên máy chủ: activate.sh = sao lưu trước khi đổi bản → trỏ current sang bản mới → khởi động lại → chờ /healthz
#    tối đa 60 giây → không đạt thì tự quay về bản trước (rollback.sh). Giữ 3 bản gần nhất.
# Máy build không có .NET: DOTNET="bash scripts/dotnet-docker.sh dotnet" deploy/release.sh <phiên bản>
set -euo pipefail

ver=${1:?Cách dùng: SERVER=user@máy-chủ $0 <phiên bản, ví dụ 2026.12.17-1>}
[[ $ver =~ ^[0-9A-Za-z._-]+$ ]] || { echo "Phiên bản chỉ gồm chữ, số, dấu chấm, gạch" >&2; exit 64; }
server=${SERVER:?Đặt SERVER=user@địa-chỉ-máy-chủ}
root=$(cd "$(dirname "$0")/.." && pwd)
out="out/$ver"
read -r -a dotnet <<< "${DOTNET:-dotnet}"

cd "$root"
[[ -z $(git status --porcelain) ]] || { echo "Còn thay đổi chưa commit; phát hành từ bản đã commit" >&2; exit 1; }
rm -rf "$out"
"${dotnet[@]}" publish src/FieldSalesDms.Web -c Release -o "$out" -p:InformationalVersion="$ver+$(git rev-parse --short HEAD)"
rsync -a --delete deploy/ "$out/deploy/"
git rev-parse HEAD > "$out/COMMIT"

rsync -az --rsync-path="sudo mkdir -p /opt/fieldsalesdms/releases/$ver && sudo rsync" "$out/" "$server:/opt/fieldsalesdms/releases/$ver/"
ssh -t "$server" "sudo bash /opt/fieldsalesdms/releases/$ver/deploy/activate.sh $ver"
