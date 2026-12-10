#!/usr/bin/env bash
set -euo pipefail

pids=$(lsof -tiTCP:5263 -sTCP:LISTEN || true)
if [[ -z "$pids" ]]; then
    echo "No web server is listening on port 5263."
    exit 0
fi

for pid in $pids; do
    command=$(ps -p "$pid" -o comm= || true)
    if [[ "${command##*/}" != "derp-host" ]]; then
        echo "Refusing to stop unrelated process $pid ($command) on port 5263." >&2
        exit 1
    fi
done

for pid in $pids; do
    echo "Stopping derp-host (PID $pid) on port 5263."
    kill -TERM "$pid"
done

for ((attempt = 0; attempt < 50; attempt++)); do
    if ! lsof -tiTCP:5263 -sTCP:LISTEN >/dev/null; then
        echo "Port 5263 is free."
        exit 0
    fi
    sleep 0.1
done

echo "Port 5263 is still occupied after waiting 5 seconds." >&2
exit 1
