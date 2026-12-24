#!/usr/bin/env bash
# Chờ ứng dụng trả 200 ở /healthz, tối đa WAIT_SECONDS (mặc định 60) giây.
set -euo pipefail
url=${HEALTHZ_URL:-http://127.0.0.1:5000/healthz}
for _ in $(seq "${WAIT_SECONDS:-60}"); do
    if curl -fsS -o /dev/null --max-time 2 "$url"; then exit 0; fi
    sleep 1
done
exit 1
