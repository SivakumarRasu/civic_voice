#!/usr/bin/env bash
set -euo pipefail

source /etc/os-release
install -d -m 0755 /etc/apt/keyrings
curl -fsSL https://packages.microsoft.com/keys/microsoft.asc \
  | gpg --dearmor --yes -o /etc/apt/keyrings/microsoft.gpg
chmod a+r /etc/apt/keyrings/microsoft.gpg
echo "deb [arch=amd64 signed-by=/etc/apt/keyrings/microsoft.gpg] https://packages.microsoft.com/ubuntu/${VERSION_ID}/prod ${VERSION_CODENAME} main" \
  > /etc/apt/sources.list.d/microsoft-prod.list

apt-get update
ACCEPT_EULA=Y apt-get install -y --no-install-recommends \
  ca-certificates curl gpg unzip unixodbc-dev msodbcsql18 mssql-tools18

curl -fsSL -o /tmp/sqlpackage.zip https://aka.ms/sqlpackage-linux
install -d /opt/sqlpackage
unzip -q /tmp/sqlpackage.zip -d /opt/sqlpackage
rm /tmp/sqlpackage.zip
chmod +x /opt/sqlpackage/sqlpackage
