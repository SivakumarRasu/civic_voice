#!/usr/bin/env bash
set -euo pipefail

export NVM_DIR="${NVM_DIR:-/usr/local/share/nvm}"
if [[ -s "${NVM_DIR}/nvm.sh" ]]; then
  source "${NVM_DIR}/nvm.sh"
fi

if ! command -v dotnet-ef >/dev/null 2>&1; then
  dotnet tool install --global dotnet-ef --version 10.0.0
fi

if ! command -v func >/dev/null 2>&1; then
  npm_path="$(command -v npm)"
  sudo "$npm_path" install --global azure-functions-core-tools@4 --unsafe-perm true
fi
