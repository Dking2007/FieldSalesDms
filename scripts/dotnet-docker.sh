#!/usr/bin/env bash
# Chạy lệnh dotnet trong container .NET SDK 10 khi máy chưa cài .NET (chỉ cần Docker).
# Ví dụ: scripts/dotnet-docker.sh dotnet test
#        scripts/dotnet-docker.sh dotnet ef migrations add AddOutlet --project src/FieldSalesDms.Web --output-dir Data/Migrations
# Test dùng Testcontainers nên container được nối vào Docker của máy (docker.sock).
set -euo pipefail
ROOT="$(cd "$(dirname "$0")/.." && pwd)"
CACHE="${FIELDSALES_NUGET_CACHE:-$HOME/.cache/fieldsales-nuget}"
mkdir -p "$CACHE"
exec docker run --rm --network host \
  -v /var/run/docker.sock:/var/run/docker.sock \
  -v "$ROOT":/w -v "$CACHE":/nuget -w /w \
  -e DOTNET_CLI_TELEMETRY_OPTOUT=1 -e DOTNET_NOLOGO=1 -e TESTCONTAINERS_HOST_OVERRIDE=127.0.0.1 \
  --user "$(id -u):$(id -g)" -e HOME=/tmp -e NUGET_PACKAGES=/nuget/packages -e DOTNET_CLI_HOME=/tmp \
  --group-add "$(stat -c %g /var/run/docker.sock)" \
  mcr.microsoft.com/dotnet/sdk:10.0 bash -c 'export PATH="$PATH:/nuget/tools"; "$@"' _ "$@"
