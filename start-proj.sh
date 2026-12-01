#!/usr/bin/env bash
# CivicVoice Codespaces launcher. Run from the repository root.
set -Eeuo pipefail
umask 077
cd -- "$(dirname -- "${BASH_SOURCE[0]}")"
ROOT=$PWD
STATE="$ROOT/.civicvoice-run"
mkdir -p "$STATE/logs"
if [[ -d .git ]]; then
  grep -qxF '/.civicvoice-run/' .git/info/exclude 2>/dev/null || echo '/.civicvoice-run/' >> .git/info/exclude
fi
names=(department status grievance gateway functions mvc redisinsight)
ports=(5003 5004 5002 5001 7071 5000 5540)
listening(){ (echo >/dev/tcp/127.0.0.1/"$1") >/dev/null 2>&1; }
owned(){ local p; [[ -f "$STATE/$1.pid" ]] || return 1; read -r p < "$STATE/$1.pid"; [[ "$p" =~ ^[0-9]+$ ]] && kill -0 "$p" 2>/dev/null && [[ $(ps -o pgid= -p "$p" | tr -d ' ') == "$p" ]] && grep -zFxq "CIVICVOICE_RUN_OWNER=$STATE/$1" "/proc/$p/environ" 2>/dev/null; }
stop_apps(){ for ((i=${#names[@]}-1;i>=0;i--)); do n=${names[i]}; if owned "$n"; then read -r p < "$STATE/$n.pid"; kill -TERM -- "-$p" 2>/dev/null || true; echo "Stopped $n (TERM sent)"; fi; rm -f "$STATE/$n.pid"; done; }
status(){ for i in "${!names[@]}"; do n=${names[i]}; p=${ports[i]}; if listening "$p"; then s=LISTENING; else s=OFFLINE; fi; printf '%-15s %-6s %s\n' "$n" "$p" "$s"; done; docker ps --format 'table {{.Names}}\t{{.Status}}' 2>/dev/null || true; }
case ${1:-start} in
 stop) stop_apps; exit;;
 status) status; exit;;
 logs) n=${2:-mvc}; [[ " ${names[*]} " == *" $n "* ]] || { echo 'Unknown service'; exit 1; }; tail -n 80 -F "$STATE/logs/$n.log"; exit;;
 restart) stop_apps; sleep 3;;
 start) ;;
 *) echo 'Usage: ./start-proj.sh {start|stop|restart|status|logs SERVICE}'; exit 1;;
esac
command -v flock >/dev/null && { exec 9>"$STATE/start.lock"; flock -n 9 || { echo 'Another startup is running'; exit 1; }; }
[[ -f CivicVoice.slnx && -f .devcontainer/docker-compose.yml ]] || { echo 'Place script in repository root'; exit 1; }
[[ -f .civicvoice-env.sh ]] || { echo 'Missing .civicvoice-env.sh'; exit 1; }
set -a
source .civicvoice-env.sh
set +a
export ASPNETCORE_ENVIRONMENT=Development DOTNET_ENVIRONMENT=Development
export ConnectionStrings__Redis="${ConnectionStrings__Redis:-redis:6379}"
export DepartmentServiceUrl="${DepartmentServiceUrl:-http://localhost:5003}"
export StatusServiceUrl="${StatusServiceUrl:-http://localhost:5004}"
export ServiceApiIntegration__Enabled="${ServiceApiIntegration__Enabled:-true}"
export FUNCTIONS_WORKER_RUNTIME=dotnet-isolated
if [[ -n ${AZURE_STORAGE_CONNECTION_STRING:-} ]]; then
 export ConnectionStrings__BlobStorage="${ConnectionStrings__BlobStorage:-$AZURE_STORAGE_CONNECTION_STRING}"
 export BlobStorage__ConnectionString="${BlobStorage__ConnectionString:-$AZURE_STORAGE_CONNECTION_STRING}"
 export AzureWebJobsStorage="${AzureWebJobsStorage:-$AZURE_STORAGE_CONNECTION_STRING}"
fi
export COMPOSE_PROJECT_NAME="${COMPOSE_PROJECT_NAME:-civic_voice_devcontainer}"
NETWORK="${COMPOSE_PROJECT_NAME}_default"
compose=(docker compose -p "$COMPOSE_PROJECT_NAME" -f .devcontainer/docker-compose.yml --profile local-cloud --profile local-messaging --profile local-workflows)
[[ ! -f .env ]] || compose+=(--env-file .env)
docker info >/dev/null
# Explicit targets avoid recreating the active Codespaces app container.
"${compose[@]}" up -d --wait --wait-timeout 180 sqlserver redis azurite
infra_failed=0
"${compose[@]}" up -d --wait --wait-timeout 180 servicebus-emulator durable-task-scheduler || infra_failed=1
for endpoint in sqlserver:1433 redis:6379 azurite:10000 azurite:10001 azurite:10002; do
 host=${endpoint%:*}; port=${endpoint#*:}; timeout 5 bash -c 'echo >/dev/tcp/$1/$2' _ "$host" "$port" 2>/dev/null || { echo "Cannot reach $endpoint; check Docker network"; exit 1; }
done
for key in Authentication__SigningKey ServiceAuthentication__ApiKey ConnectionStrings__DefaultConnection ConnectionStrings__GrievanceDatabase ConnectionStrings__DepartmentDatabase ConnectionStrings__StatusDatabase; do [[ -n ${!key:-} ]] || { echo "Missing setting: $key"; exit 1; }; done
if [[ -z ${ServiceBus__ConnectionString:-} ]]; then echo 'WARNING: Service Bus credentials missing; broker integration not enabled.'; fi
if [[ -z ${BlobStorage__ConnectionString:-} ]]; then echo 'WARNING: BlobStorage__ConnectionString missing; check application configuration.'; fi
dotnet restore CivicVoice.slnx
dotnet build CivicVoice.slnx --no-restore
launch(){ local n=$1 port=$2 dir=$3; shift 3; if owned "$n" && listening "$port"; then echo "$n already running"; return 0; fi; if listening "$port" || owned "$n"; then echo "$n: port/process already occupied; inspect before restarting"; return 1; fi; (cd "$dir"; exec nohup setsid env "CIVICVOICE_RUN_OWNER=$STATE/$n" "$@" </dev/null >"$STATE/logs/$n.log" 2>&1 9>&-) & local pid=$!; echo "$pid" > "$STATE/$n.pid"; for ((j=0;j<120;j++)); do if listening "$port"; then echo "$n listening on $port"; return 0; fi; if ! kill -0 "$pid" 2>/dev/null; then break; fi; sleep 1; done; echo "$n failed to start; inspect $STATE/logs/$n.log"; return 1; }
api(){ launch "$1" "$2" "$ROOT" dotnet run --project "$3" --no-build --no-launch-profile --urls "http://0.0.0.0:$2"; }
failed=$infra_failed
api department 5003 src/Services/CivicVoice.Department.API || failed=1
api status 5004 src/Services/CivicVoice.Status.API || failed=1
api grievance 5002 src/Services/CivicVoice.Grievance.API || failed=1
api gateway 5001 src/CivicVoice.ApiGateway || failed=1
api mvc 5000 src/CivicVoice.MVC || failed=1
export NVM_DIR="${NVM_DIR:-/usr/local/share/nvm}"
if [[ -s "$NVM_DIR/nvm.sh" ]]; then source "$NVM_DIR/nvm.sh"; fi
if bash .devcontainer/install-functions.sh >"$STATE/logs/func-version.log" 2>&1; then
 launch functions 7071 "$ROOT/src/CivicVoice.Functions" func start --port 7071 --verbose || failed=1
else
 echo "WARNING: Azure Functions Core Tools setup failed; see $STATE/logs/func-version.log. Portal is running; SLA workflow is not."
 failed=1
fi
# RedisInsight is a sibling container; proxy its HTTP UI, not Redis itself.
if ! docker container inspect civicvoice-redisinsight >/dev/null 2>&1; then
 docker run -d --name civicvoice-redisinsight --network "$NETWORK" --restart unless-stopped -v civicvoice-redisinsight-data:/data redis/redisinsight:latest >/dev/null || failed=1
fi
if docker container inspect civicvoice-redisinsight >/dev/null 2>&1; then
 docker start civicvoice-redisinsight >/dev/null || failed=1
 if ! docker network inspect "$NETWORK" --format '{{range .Containers}}{{println .Name}}{{end}}' | grep -Fxq civicvoice-redisinsight; then
  docker network connect "$NETWORK" civicvoice-redisinsight || failed=1
 fi
 if ! command -v socat >/dev/null; then
  echo 'Installing socat for RedisInsight proxy'
  sudo apt-get update && sudo apt-get install -y socat || failed=1
 fi
 if command -v socat >/dev/null; then
  launch redisinsight 5540 "$ROOT" socat TCP-LISTEN:5540,bind=127.0.0.1,fork,reuseaddr TCP:civicvoice-redisinsight:5540 || failed=1
  ready=0
  for ((i=0;i<60;i++)); do
   if curl -fsS --max-time 3 http://127.0.0.1:5540/ >/dev/null 2>&1; then ready=1; break; fi
   sleep 1
  done
  if (( ! ready )); then echo 'RedisInsight HTTP check failed'; failed=1; fi
 fi
else failed=1; fi
# Codespaces forwarding is managed by VS Code; print the private forwarding instructions.
if [[ -n ${CODESPACE_NAME:-} && -n ${GITHUB_CODESPACES_PORT_FORWARDING_DOMAIN:-} ]]; then
 echo "RedisInsight: https://${CODESPACE_NAME}-5540.${GITHUB_CODESPACES_PORT_FORWARDING_DOMAIN}"
 echo "Functions: https://${CODESPACE_NAME}-7071.${GITHUB_CODESPACES_PORT_FORWARDING_DOMAIN}"
 echo 'In PORTS, manually forward 5540 and 7071 as private HTTP ports if not already forwarded.'
fi

status
if [[ -n ${CODESPACE_NAME:-} && -n ${GITHUB_CODESPACES_PORT_FORWARDING_DOMAIN:-} ]]; then echo "Portal: https://${CODESPACE_NAME}-5000.${GITHUB_CODESPACES_PORT_FORWARDING_DOMAIN}"; else echo 'Portal: http://localhost:5000'; fi
echo 'Port checks establish reachability only. Keep forwarded ports private.'
exit "$failed"
