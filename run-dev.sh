#!/usr/bin/env bash
# CivicVoice unified local development launcher.
set -Eeuo pipefail
umask 077
set +x

cd -- "$(dirname -- "${BASH_SOURCE[0]}")"
ROOT=$PWD
STATE="$ROOT/.civicvoice-dev"
mkdir -p "$STATE/logs" "$STATE/pids"
LOCK="$STATE/start.lock"

names=(department status grievance gateway mvc)
ports=(5003 5004 5002 5001 5000)
dirs=("src/Services/CivicVoice.Department.API" "src/Services/CivicVoice.Status.API" "src/Services/CivicVoice.Grievance.API" "src/CivicVoice.ApiGateway" "src/CivicVoice.MVC")

fail() { echo "ERROR: $*" >&2; exit 1; }

usage() {
  cat <<'EOF'
Usage:
  ./run-dev.sh
  ./run-dev.sh local
  ./run-dev.sh cloud
  ./run-dev.sh status
  ./run-dev.sh stop
  ./run-dev.sh restart local
  ./run-dev.sh restart cloud
  ./run-dev.sh logs mvc|gateway|department|grievance|status
  ./run-dev.sh --help
EOF
}

clear_civicvoice_environment() {
  while IFS='=' read -r key _; do
    case "$key" in
      ConnectionStrings__*|Redis__*|BlobStorage__*|ServiceBus__*|\
      Authentication__*|ServiceAuthentication__*|DataProtection__*|\
      DatabaseInitialization__*|DevelopmentFeatures__*|BackgroundServices__*|\
      ServiceApiIntegration__*|ApiGateway__*|DepartmentServiceUrl|StatusServiceUrl|\
      ReverseProxy__*|AzureWebJobsStorage|AZURE_STORAGE_CONNECTION_STRING|\
      AzureFunctionsJobHost__*|FUNCTIONS_WORKER_RUNTIME)
        unset "$key"
        ;;
    esac
  done < <(env)
}

print_menu() {
  cat <<'EOF'
==================================================
        CIVICVOICE DEVELOPMENT LAUNCHER
==================================================

[1] Local Development
    Docker SQL Server + Azurite Blob Storage

[2] Cloud-Connected Development
    Azure SQL + Azure Blob Storage

[3] Application Status

[4] Stop Applications

[5] View Application Logs

[0] Exit

Enter your choice:
EOF
}

listening() { (echo >/dev/tcp/127.0.0.1/"$1") >/dev/null 2>&1; }

owned() {
  local name=$1 pid pgid
  [[ -f "$STATE/pids/$name.pid" ]] || return 1
  read -r pid < "$STATE/pids/$name.pid"
  [[ "$pid" =~ ^[0-9]+$ ]] || return 1
  kill -0 "$pid" 2>/dev/null || return 1
  pgid=$(ps -o pgid= -p "$pid" 2>/dev/null | tr -d ' ')
  [[ "$pgid" == "$pid" ]] || return 1
  grep -zFxq "CIVICVOICE_RUN_OWNER=$STATE/$name" "/proc/$pid/environ" 2>/dev/null
}

stop_apps() {
  local stopped=0
  for ((i=${#names[@]}-1;i>=0;i--)); do
    n=${names[i]}
    if owned "$n"; then
      read -r pid < "$STATE/pids/$n.pid"
      kill -TERM -- "-$pid" 2>/dev/null || true
      echo "Stopped $n."
      stopped=1
    fi
    rm -f "$STATE/pids/$n.pid"
  done
  [[ $stopped == 1 ]] || echo "No launcher-owned application processes were running."
}

status() {
  printf 'Mode: %s\n' "$(cat "$STATE/mode" 2>/dev/null || echo unknown)"
  printf '%-15s %-6s %s\n' "Application" "Port" "Status"
  for i in "${!names[@]}"; do
    n=${names[i]}; p=${ports[i]}
    if owned "$n"; then
      if listening "$p"; then s=HEALTHY; else s=STARTING/OFFLINE; fi
    elif listening "$p"; then
      s='PORT CONFLICT'
    else
      s=OFFLINE
    fi
    printf '%-15s %-6s %s\n' "$n" "$p" "$s"
  done
}

confirm_cloud() {
  cat <<'EOF'
WARNING: LIVE AZURE RESOURCES

This mode connects local development code to live Azure
SQL databases and Azure Blob Storage.

Application operations can modify production records
and attachments.

Automatic migrations: DISABLED
Demo seeding: DISABLED
Quick Login: DISABLED
Background event processing: DISABLED

Type CONNECT to continue:
EOF
  read -r answer
  [[ "$answer" == "CONNECT" ]] || fail "Cloud mode cancelled."
}

set_password_from_config() {
  local password=""
  password=${MSSQL_SA_PASSWORD:-}
  if [[ -z "$password" && -f .env ]]; then
    password=$(sed -n 's/^MSSQL_SA_PASSWORD=//p' .env | tail -n 1)
  fi
  if [[ -z "$password" && -f .civicvoice-env.sh ]]; then
    password=$(bash -c 'source ./.civicvoice-env.sh 2>/dev/null; printf "%s" "${MSSQL_SA_PASSWORD:-}"')
  fi
  if [[ -z "$password" ]]; then
    echo "The existing SQL password could not be found."
    echo "Configure future Codespaces sessions with the MSSQL_SA_PASSWORD secret,"
    echo "or add it to an ignored .env file (MSSQL_SA_PASSWORD=...)."
    read -rsp "Enter the existing SQL Server sa password: " password
    echo
  fi
  [[ -n "$password" ]] || fail "SQL Server password is required."
  MSSQL_SA_PASSWORD=$password
  export MSSQL_SA_PASSWORD
}

validate_local_infrastructure() {
  command -v docker >/dev/null || fail "Docker is required for local mode."
  docker info >/dev/null 2>&1 || fail "Docker is unavailable. Start Docker and retry."

  local project="${COMPOSE_PROJECT_NAME:-civic_voice_devcontainer}"
  export COMPOSE_PROJECT_NAME="$project"
  local compose=(docker compose -p "$project" -f .devcontainer/docker-compose.yml)

  set_password_from_config
  export MSSQL_SA_PASSWORD

  "${compose[@]}" up -d --wait --wait-timeout 180 sqlserver azurite ||
    fail "Could not start only sqlserver and azurite."

  local host="${sqlhost:-}"
  if [[ -n ${CODESPACE_NAME:-} || -n ${GITHUB_CODESPACES_PORT_FORWARDING_DOMAIN:-} ]]; then
    echo "$host" >/dev/null
  fi
  timeout 5 bash -c 'echo >/dev/tcp/sqlserver/1433' 2>/dev/null ||
    fail "Cannot reach sqlserver:1433 from the existing Docker network."
  timeout 5 bash -c 'echo >/dev/tcp/azurite/10000' 2>/dev/null ||
    fail "Cannot reach Azurite from the existing Docker network."

  local sqlcmd_out
  sqlcmd_out=$(SQLCMDPASSWORD="$MSSQL_SA_PASSWORD" sqlcmd -S sqlserver,1433 -U sa -C -b -Q "SET NOCOUNT ON; SELECT 1 AS Connected;" 2>&1) ||
    fail "SQL authentication failed. Verify MSSQL_SA_PASSWORD against the persistent SQL volume."

  local azurite_key='Eby8vdM02xNOcqFeqCnf2h=='
  local azurite_full_key='Eby8vdM02xNOcqFeqCnf2h=='
  if [[ -f .civicvoice-env.sh ]] && grep -q 'AZURE_STORAGE_CONNECTION_STRING=' .civicvoice-env.sh; then
    local configured_key
    configured_key=$(bash -c 'source ./.civicvoice-env.sh 2>/dev/null; printf "%s" "$AZURE_STORAGE_CONNECTION_STRING"' |
      sed -n 's/.*AccountKey=\([^;]*\).*/\1/p')
    [[ -n "$configured_key" ]] && azurite_full_key=$configured_key
  fi
  local blob_conn="DefaultEndpointsProtocol=http;AccountName=devstoreaccount1;AccountKey=${azurite_full_key};BlobEndpoint=http://azurite:10000/devstoreaccount1;QueueEndpoint=http://azurite:10001/devstoreaccount1;TableEndpoint=http://azurite:10002/devstoreaccount1;"

  command -v az >/dev/null || fail "Azure CLI is required to validate and create the Azurite attachment container."
  az storage container create --name civicvoice-attachments --connection-string "$blob_conn" --auth-mode key -o none >/dev/null 2>&1 ||
    fail "Azurite authentication failed. Configure a valid Azurite development account key."
  az storage container exists --name civicvoice-attachments --connection-string "$blob_conn" --auth-mode key --query exists -o tsv 2>/dev/null |
    grep -qx true || fail "The civicvoice-attachments container is not reachable in Azurite."

  local sa_password=${MSSQL_SA_PASSWORD//\"/\"\"}
  local sql_base="Server=sqlserver,1433;User Id=sa;Password=\"${sa_password}\";Encrypt=True;TrustServerCertificate=True;MultipleActiveResultSets=true"
  export ConnectionStrings__DefaultConnection="$sql_base;Database=CivicVoiceDb"
  export ConnectionStrings__DepartmentDatabase="$sql_base;Database=CivicVoiceDepartmentDB"
  export ConnectionStrings__GrievanceDatabase="$sql_base;Database=CivicVoiceGrievanceDB"
  export ConnectionStrings__StatusDatabase="$sql_base;Database=CivicVoiceStatusDB"
  export BlobStorage__ConnectionString="$blob_conn"
  export BlobStorage__ContainerName=civicvoice-attachments
  export AzureWebJobsStorage="$blob_conn"
  export Authentication__SigningKey="$(openssl rand -hex 32)"
  export ServiceAuthentication__ApiKey="$(openssl rand -hex 32)"
}

validate_cloud_infrastructure() {
  command -v az >/dev/null || fail "Azure CLI is required."
  az account show >/dev/null 2>&1 || fail "Azure CLI authentication missing. Run: az login --use-device-code"

  az sql server show -g civicvoice-rg -n civicvoice-sql-2026 >/dev/null 2>&1 ||
    fail "Expected Azure SQL server was not found in the authenticated subscription."
  az storage account show -g civicvoice-rg -n civicvoiceblob2026 >/dev/null 2>&1 ||
    fail "Expected Azure storage account was not found in the authenticated subscription."

  local secrets_output app secret var value
  for spec in \
    "civicvoice-mvc-v2:mvc-db:ConnectionStrings__DefaultConnection:CivicVoiceDb" \
    "civicvoice-department-v2:department-db:ConnectionStrings__DepartmentDatabase:CivicVoiceDepartmentDB" \
    "civicvoice-grievance-v2:grievance-db:ConnectionStrings__GrievanceDatabase:CivicVoiceGrievanceDB" \
    "civicvoice-status-v2:status-db:ConnectionStrings__StatusDatabase:CivicVoiceStatusDB"; do
    IFS=: read -r app secret var db <<<"$spec"
    az containerapp show -g civicvoice-rg -n "$app" >/dev/null 2>&1 ||
      fail "Expected Container App $app was not found."
    value=$(az containerapp secret show -g civicvoice-rg -n "$app" --secret-name "$secret" --query value -o tsv 2>/dev/null)
    [[ -n "$value" && "$value" != "null" ]] || fail "Missing or invalid secret $secret for $app."
    [[ "$value" == *"civicvoice-sql-2026.database.windows.net"* ]] ||
      fail "The SQL secret for $app does not point to the expected Azure SQL server."
    [[ "$value" == *"Database=$db"* ]] ||
      fail "The SQL secret for $app does not point to the expected database $db."
    printf -v "$var" '%s' "$value"
    export "$var"
  done

  local blob
  blob=$(az containerapp secret show -g civicvoice-rg -n civicvoice-grievance-v2 \
    --secret-name blob-connection --query value -o tsv 2>/dev/null)
  [[ -n "$blob" && "$blob" != "null" ]] || fail "Missing or invalid Blob Storage secret."
  [[ "$blob" == *"AccountName=civicvoiceblob2026"* || "$blob" == *".blob.core.windows.net"* ]] ||
    fail "The Blob Storage secret does not point to the expected storage account."
  export BlobStorage__ConnectionString="$blob"
  export BlobStorage__ContainerName=civicvoice-attachments

  openssl rand -base64 64 >/dev/null 2>&1 || fail "openssl is required to generate development authentication keys."
  local signing_key service_key
  signing_key=$(openssl rand -hex 32)
  service_key=$(openssl rand -hex 32)
  export Authentication__SigningKey="$signing_key"
  export ServiceAuthentication__ApiKey="$service_key"

  local test_connection=${ConnectionStrings__DefaultConnection}
  export Authentication__Issuer=CivicVoice.MVC
  export Authentication__Audience=CivicVoice.Api
  export DataProtection__BlobConnectionString=
  export DataProtection__CertificateBase64=
  export DataProtection__CertificatePassword=
  export DataProtection__ApplicationName=CivicVoice.Development.Cloud
  export DatabaseInitialization__ApplyMigrations=false
  export DatabaseInitialization__SeedDevelopmentData=false
  export DevelopmentFeatures__EnableQuickLogin=false
  export BackgroundServices__EnableOutboxDispatcher=false
  export ServiceBus__ConnectionString=
  export ConnectionStrings__Redis=
  export ReverseProxy__Enabled=false
}

configure_common() {
  export ASPNETCORE_ENVIRONMENT=Development
  export DOTNET_ENVIRONMENT=Development
  export Authentication__Issuer=CivicVoice.MVC
  export Authentication__Audience=CivicVoice.Api
  export ServiceApiIntegration__Enabled=true
  export ApiGateway__BaseAddress=http://localhost:5001/
  export DepartmentServiceUrl=http://localhost:5003/
  export StatusServiceUrl=http://localhost:5004/
  export ServiceBus__ConnectionString="${ServiceBus__ConnectionString:-}"
  export ConnectionStrings__Redis="${ConnectionStrings__Redis:-}"
  export ReverseProxy__Enabled=false
}

launch_app() {
  local name=$1 port=$2 dir=$3 i pid
  if owned "$name"; then
    if listening "$port"; then echo "$name is already running."; return 0; fi
  fi
  if listening "$port"; then
    echo "ERROR: $name port $port is occupied by a process not owned by this launcher." >&2
    return 1
  fi
  (
    cd "$ROOT/$dir"
    exec nohup setsid env \
      "CIVICVOICE_RUN_OWNER=$STATE/$name" \
      ASPNETCORE_ENVIRONMENT="$ASPNETCORE_ENVIRONMENT" \
      DOTNET_ENVIRONMENT="$DOTNET_ENVIRONMENT" \
      Authentication__Issuer="$Authentication__Issuer" \
      Authentication__Audience="$Authentication__Audience" \
      Authentication__SigningKey="$Authentication__SigningKey" \
      ServiceAuthentication__ApiKey="$ServiceAuthentication__ApiKey" \
      ConnectionStrings__DefaultConnection="${ConnectionStrings__DefaultConnection:-}" \
      ConnectionStrings__DepartmentDatabase="${ConnectionStrings__DepartmentDatabase:-}" \
      ConnectionStrings__GrievanceDatabase="${ConnectionStrings__GrievanceDatabase:-}" \
      ConnectionStrings__StatusDatabase="${ConnectionStrings__StatusDatabase:-}" \
      ConnectionStrings__Redis="${ConnectionStrings__Redis:-}" \
      BlobStorage__ConnectionString="${BlobStorage__ConnectionString:-}" \
      BlobStorage__ContainerName="${BlobStorage__ContainerName:-civicvoice-attachments}" \
      ServiceBus__ConnectionString="${ServiceBus__ConnectionString:-}" \
      DataProtection__BlobConnectionString="${DataProtection__BlobConnectionString:-}" \
      DataProtection__CertificateBase64="${DataProtection__CertificateBase64:-}" \
      DataProtection__CertificatePassword="${DataProtection__CertificatePassword:-}" \
      DataProtection__ApplicationName="${DataProtection__ApplicationName:-CivicVoice.Development.Local}" \
      DatabaseInitialization__ApplyMigrations="${DatabaseInitialization__ApplyMigrations:-true}" \
      DatabaseInitialization__SeedDevelopmentData="${DatabaseInitialization__SeedDevelopmentData:-true}" \
      DevelopmentFeatures__EnableQuickLogin="${DevelopmentFeatures__EnableQuickLogin:-true}" \
      BackgroundServices__EnableOutboxDispatcher="${BackgroundServices__EnableOutboxDispatcher:-true}" \
      ServiceApiIntegration__Enabled="$ServiceApiIntegration__Enabled" \
      ApiGateway__BaseAddress="$ApiGateway__BaseAddress" \
      DepartmentServiceUrl="$DepartmentServiceUrl" \
      StatusServiceUrl="$StatusServiceUrl" \
      ReverseProxy__Enabled=false \
      dotnet run --no-build --no-launch-profile --urls "http://0.0.0.0:$port"
  ) </dev/null >"$STATE/logs/$name.log" 2>&1 9>&- &
  pid=$!
  echo "$pid" > "$STATE/pids/$name.pid"

  for ((i=0;i<120;i++)); do
    if listening "$port"; then
      if [[ "$name" == mvc ]]; then
        if curl -fsS --max-time 3 http://127.0.0.1:5000/Account/Login >/dev/null 2>&1; then return 0; fi
      else
        curl -fsS --max-time 3 "http://127.0.0.1:$port/health" >/dev/null 2>&1 && return 0
      fi
    fi
    kill -0 "$pid" 2>/dev/null || break
    sleep 1
  done
  echo "ERROR: $name failed to become healthy; see $STATE/logs/$name.log" >&2
  return 1
}

start_mode() {
  local mode=$1
  clear_civicvoice_environment
  mkdir -p "$STATE/logs" "$STATE/pids"
  exec 9>"$LOCK"
  flock -n 9 || fail "Another CivicVoice launcher execution holds the startup lock."

  if [[ "$mode" == cloud ]]; then
    confirm_cloud
  fi

  if [[ "$mode" == local ]]; then
    validate_local_infrastructure
    export DatabaseInitialization__ApplyMigrations=true
    export DatabaseInitialization__SeedDevelopmentData=true
    export DevelopmentFeatures__EnableQuickLogin=true
    export BackgroundServices__EnableOutboxDispatcher=true
    export DataProtection__BlobConnectionString=
    export DataProtection__CertificateBase64=
    export DataProtection__CertificatePassword=
    export DataProtection__ApplicationName=CivicVoice.Development.Local
  else
    validate_cloud_infrastructure
  fi
  configure_common

  # Cloud mode retains its safety overrides in configure_common's explicit launch environment.
  dotnet restore CivicVoice.slnx >/dev/null &&
    dotnet build CivicVoice.slnx --no-restore >/dev/null ||
    fail "Restore or build failed."

  for i in "${!names[@]}"; do
    if ! launch_app "${names[i]}" "${ports[i]}" "${dirs[i]}"; then
      stop_apps
      fail "Startup aborted safely. Review $STATE/logs/${names[i]}.log"
    fi
  done
  echo "$mode" >"$STATE/mode"
  status
  if [[ -n ${CODESPACE_NAME:-} && -n ${GITHUB_CODESPACES_PORT_FORWARDING_DOMAIN:-} ]]; then
    echo "Portal: https://${CODESPACE_NAME}-5000.${GITHUB_CODESPACES_PORT_FORWARDING_DOMAIN}"
  else
    echo "Portal: http://localhost:5000"
  fi
  echo "Use VS Code Ports to keep forwarded ports private."
}

case "${1:-menu}" in
  --help|-h)
    usage ;;
  menu)
    print_menu
    read -r choice
    case "$choice" in
      1) start_mode local ;;
      2) start_mode cloud ;;
      3) status ;;
      4) exec 9>"$LOCK"; flock -n 9 || fail "Another launcher execution is active."; stop_apps ;;
      5)
        echo "Available logs: mvc gateway department grievance status"
        read -r name
        [[ "$name" =~ ^(mvc|gateway|department|grievance|status)$ ]] || fail "Unknown application."
        tail -n 80 -F "$STATE/logs/$name.log"
        ;;
      0) exit 0 ;;
      *) fail "Invalid menu choice." ;;
    esac ;;
  local) start_mode local ;;
  cloud) start_mode cloud ;;
  status) status ;;
  stop)
    stop_apps ;;
  restart)
    [[ "${2:-}" =~ ^(local|cloud)$ ]] || fail "Restart requires local or cloud."
    stop_apps
    sleep 2
    start_mode "$2" ;;
  logs)
    name=${2:-}
    [[ "$name" =~ ^(mvc|gateway|department|grievance|status)$ ]] || fail "Unknown application."
    [[ -f "$STATE/logs/$name.log" ]] || fail "No log exists for $name."
    tail -n 80 -F "$STATE/logs/$name.log" ;;
  *) usage; exit 1 ;;
esac
