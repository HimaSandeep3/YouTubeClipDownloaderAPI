#!/usr/bin/env bash
# Starts ClipMaker in GitHub Codespaces. Run it from the project folder:
#   bash deploy/codespace.sh
set -euo pipefail
cd "$(dirname "$0")"

if [ -z "${SARVAM_API_KEY:-}" ]; then
  read -rsp "Paste your Sarvam API key for captions (it stays hidden), or press Enter to skip: " SARVAM_API_KEY
  echo
fi
export SARVAM_API_KEY

echo "Building and starting ClipMaker. The first time takes a few minutes..."
docker compose up -d --build

for _ in $(seq 30); do
  if curl -fs http://localhost:8080/health >/dev/null; then
    echo
    echo "ClipMaker is running."
    if [ -n "${CODESPACE_NAME:-}" ]; then
      echo "Your link: https://$CODESPACE_NAME-8080.${GITHUB_CODESPACES_PORT_FORWARDING_DOMAIN:-app.github.dev}"
      echo "To share it, open the PORTS tab, right-click port 8080, then Port Visibility > Public."
    else
      echo "Open http://localhost:8080"
    fi
    exit 0
  fi
  sleep 2
done

echo "ClipMaker did not start. These are the last messages:"
docker compose logs --tail 30
exit 1
