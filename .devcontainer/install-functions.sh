#!/usr/bin/env bash
set -Eeuo pipefail

export NVM_DIR="${NVM_DIR:-/usr/local/share/nvm}"
if [[ -s "${NVM_DIR}/nvm.sh" ]]; then
  source "${NVM_DIR}/nvm.sh"
fi

if ! command -v npm >/dev/null 2>&1; then
  echo 'Cannot install Azure Functions Core Tools: npm is not available.' >&2
  exit 1
fi

check_func() {
  local version
  command -v func >/dev/null 2>&1 || return 1
  version=$(timeout 30 func --version 2>/dev/null) || return 1
  [[ "$version" =~ ^4\. ]] || return 1
  printf 'Azure Functions Core Tools ready: %s (%s)\n' "$version" "$(command -v func)"
}

if check_func; then
  exit 0
fi

echo 'Installing Azure Functions Core Tools v4 with npm'
npm install --global --allow-scripts=azure-functions-core-tools azure-functions-core-tools@4

package_dir="$(npm root --global)/azure-functions-core-tools"
func_bin="$package_dir/bin/func"
platform="$(node -p 'process.platform + "-" + process.arch')"
version="$(node -p "require('$package_dir/package.json').version")"
archive="$package_dir/bin/Azure.Functions.Cli.$platform.$version.zip"

if [[ ! -x "$func_bin" && ! -f "$archive" ]]; then
  node "$package_dir/lib/install.js"
fi

if [[ ! -x "$func_bin" && -f "$archive" ]]; then
  if ! command -v unzip >/dev/null 2>&1; then
    echo 'Cannot extract Azure Functions Core Tools: unzip is not available.' >&2
    exit 1
  fi
  unzip -oq "$archive" -d "$package_dir/bin"
  chmod +x "$func_bin"
  for worker in "$package_dir/bin"/in-proc*/func; do
    [[ ! -f "$worker" ]] || chmod +x "$worker"
  done
fi

if ! check_func; then
  echo 'Core Tools installation completed but func verification failed.' >&2
  exit 1
fi
