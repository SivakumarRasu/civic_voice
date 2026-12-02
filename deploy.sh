
#!/usr/bin/env bash

set -Eeuo pipefail
set +x

cd "$(dirname "${BASH_SOURCE[0]}")"

# ==========================================
# Azure configuration
# ==========================================

RG="civicvoice-rg"
ENVIRONMENT="civicvoice-env-v2"
ACR_NAME="civicvoiceacr2026"
ACR="${ACR_NAME}.azurecr.io"
SOLUTION="CivicVoice.slnx"

ALL_SERVICES=(department status grievance gateway mvc)

declare -A PROJECTS=(
    [mvc]="src/CivicVoice.MVC/CivicVoice.MVC.csproj"
    [gateway]="src/CivicVoice.ApiGateway/CivicVoice.ApiGateway.csproj"
    [grievance]="src/Services/CivicVoice.Grievance.API/CivicVoice.Grievance.API.csproj"
    [department]="src/Services/CivicVoice.Department.API/CivicVoice.Department.API.csproj"
    [status]="src/Services/CivicVoice.Status.API/CivicVoice.Status.API.csproj"
)

declare -A OLD_IMAGES
UPDATED_SERVICES=()

START_TIME=$(date +%s)
COMMIT=$(git rev-parse --short HEAD)
TAG="$(date -u +%Y%m%d-%H%M%S)-${COMMIT}-${RANDOM}"

# ==========================================
# Utility functions
# ==========================================

section() {
    echo
    echo "=========================================="
    echo "$1"
    echo "=========================================="
}

fail() {
    echo "ERROR: $*" >&2
    exit 1
}

on_error() {
    local code=$?
    echo
    echo "DEPLOYMENT FAILED (exit code: $code)"

    if (( ${#UPDATED_SERVICES[@]} > 0 )); then
        echo "Applications already updated:"
        printf ' - %s\n' "${UPDATED_SERVICES[@]}"
        echo "Previous image references:"

        for service in "${UPDATED_SERVICES[@]}"; do
            echo "$service : ${OLD_IMAGES[$service]}"
        done

        echo "Review these applications before retrying."
    fi

    exit "$code"
}

trap on_error ERR

# ==========================================
# Service selection
# ==========================================

if [[ $# -eq 0 || "${1:-}" == "all" ]]; then
    SERVICES=("${ALL_SERVICES[@]}")
elif [[ $# -eq 1 && -n "${PROJECTS[${1}]:-}" ]]; then
    SERVICES=("$1")
else
    echo "Usage:"
    echo "  ./deploy.sh"
    echo "  ./deploy.sh all"
    echo "  ./deploy.sh mvc"
    echo "  ./deploy.sh gateway"
    echo "  ./deploy.sh grievance"
    echo "  ./deploy.sh department"
    echo "  ./deploy.sh status"
    exit 1
fi

section "CIVICVOICE AZURE DEPLOYMENT"

echo "Image tag   : $TAG"
echo "Environment : $ENVIRONMENT"
echo "Services    : ${SERVICES[*]}"
echo "Git commit  : $COMMIT"

# ==========================================
# Validate prerequisites
# ==========================================

section "STEP 1: VALIDATING PREREQUISITES"

for cmd in az docker dotnet git curl; do
    command -v "$cmd" >/dev/null 2>&1 ||
        fail "$cmd is not installed."
done

docker info >/dev/null 2>&1 ||
    fail "Docker is not running."

az account show >/dev/null 2>&1 ||
    fail "Azure login required. Run az login."

[[ -f "$SOLUTION" ]] ||
    fail "Solution file not found."

[[ -f Dockerfile ]] ||
    fail "Dockerfile not found."

az acr show \
    -n "$ACR_NAME" \
    -g "$RG" \
    -o none

ENV_ID=$(az containerapp env show \
    -n "$ENVIRONMENT" \
    -g "$RG" \
    --query id -o tsv)

for service in "${ALL_SERVICES[@]}"; do

    APP="civicvoice-${service}-v2"

    ACTUAL_ENV=$(az containerapp show \
        -n "$APP" -g "$RG" \
        --query properties.managedEnvironmentId \
        -o tsv)

    [[ "${ACTUAL_ENV,,}" == "${ENV_ID,,}" ]] ||
        fail "$APP belongs to an unexpected environment."

    OLD_IMAGES[$service]=$(az containerapp show \
        -n "$APP" -g "$RG" \
        --query "properties.template.containers[0].image" \
        -o tsv)

    echo "Verified: $APP"

done

echo "Available disk space:"
df -h .

# ==========================================
# Build and test
# ==========================================

section "STEP 2: BUILDING SOLUTION"

dotnet restore "$SOLUTION"

dotnet build "$SOLUTION" \
    --configuration Release \
    --no-restore

section "STEP 3: RUNNING AUTOMATED TESTS"

dotnet test "$SOLUTION" \
    --configuration Release \
    --no-build \
    --no-restore \
    --verbosity normal

echo "Build and tests completed successfully."

# ==========================================
# Authenticate with Azure Container Registry
# ==========================================

section "STEP 4: AUTHENTICATING WITH ACR"

az acr login --name "$ACR_NAME"

# ==========================================
# Build and push Docker images
# ==========================================

section "STEP 5: BUILDING AND PUSHING IMAGES"

for service in "${SERVICES[@]}"; do

    PROJECT="${PROJECTS[$service]}"
    IMAGE="${ACR}/civicvoice-${service}:${TAG}"

    [[ -f "$PROJECT" ]] ||
        fail "Project not found: $PROJECT"

    echo
    echo "Building: $service"
    echo "Project:  $PROJECT"
    echo "Image:    $IMAGE"

    docker build \
        --build-arg "PROJECT_PATH=$PROJECT" \
        --tag "$IMAGE" \
        --file Dockerfile \
        .

    echo "Pushing $IMAGE"

    docker push "$IMAGE"

    az acr repository show \
        --name "$ACR_NAME" \
        --image "civicvoice-${service}:${TAG}" \
        --query digest \
        -o tsv

    echo "Removing local image to conserve disk space."

    docker image rm "$IMAGE"

    # Remove unused build cache only.
    # Never delete containers or volumes.
    docker builder prune -f

    echo "Remaining disk space:"
    df -h .

done

# ==========================================
# Revision verification
# ==========================================

wait_for_revision() {

    local app="$1"
    local revision="$2"
    local state
    local health
    local running

    for ((attempt=1; attempt<=40; attempt++)); do

        state=$(az containerapp revision show \
            -n "$app" -g "$RG" \
            --revision "$revision" \
            --query properties.provisioningState \
            -o tsv)

        health=$(az containerapp revision show \
            -n "$app" -g "$RG" \
            --revision "$revision" \
            --query properties.healthState \
            -o tsv)

        running=$(az containerapp revision show \
            -n "$app" -g "$RG" \
            --revision "$revision" \
            --query properties.runningState \
            -o tsv)

        echo "$app: $state / $health / $running"

        if [[ "$state" == "Failed" ||
              "$running" == "Failed" ||
              "$running" == "Degraded" ]]; then
            return 1
        fi

        if [[ "$state" == "Provisioned" &&
              "$health" == "Healthy" ]]; then
            return 0
        fi

        # Scale-to-zero applications may have no
        # running replicas until a request arrives.
        if [[ "$state" == "Provisioned" &&
              "$running" == "ScaledToZero" ]]; then
            echo "Revision provisioned; runtime test pending."
            return 0
        fi

        sleep 15

    done

    echo "Revision verification timed out."
    return 1
}

# ==========================================
# Deploy images to existing Container Apps
# ==========================================

section "STEP 6: UPDATING AZURE CONTAINER APPS"

for service in "${SERVICES[@]}"; do

    APP="civicvoice-${service}-v2"
    IMAGE="${ACR}/civicvoice-${service}:${TAG}"

    echo
    echo "Deploying: $APP"
    echo "Previous:  ${OLD_IMAGES[$service]}"
    echo "New:       $IMAGE"

    # Update the image only.
    # Existing secrets, environment variables,
    # ingress and scaling settings are preserved.

    UPDATED_SERVICES+=("$service")

    REVISION=$(az containerapp update \
        --name "$APP" \
        --resource-group "$RG" \
        --image "$IMAGE" \
        --query properties.latestRevisionName \
        --output tsv)

    echo "Revision: $REVISION"

    wait_for_revision "$APP" "$REVISION"

done

# ==========================================
# Public website verification
# ==========================================

section "STEP 7: VERIFYING PUBLIC WEBSITE"

MVC_FQDN=$(az containerapp show \
    -n civicvoice-mvc-v2 \
    -g "$RG" \
    --query properties.configuration.ingress.fqdn \
    -o tsv)

URL="https://${MVC_FQDN}"

check_endpoint() {

    local path="$1"
    local status

    for ((attempt=1; attempt<=5; attempt++)); do

        status=$(curl -sS \
            --max-time 120 \
            -o /dev/null \
            -w "%{http_code}" \
            "${URL}${path}") || status="000"

        echo "$path : HTTP $status (attempt $attempt)"

        if [[ "$status" == "200" ]]; then
            return 0
        fi

        sleep 15

    done

    return 1
}

check_endpoint "/"
check_endpoint "/Account/Login"
check_endpoint "/Account/Register"

# ==========================================
# Final resource verification
# ==========================================

section "STEP 8: FINAL DEPLOYMENT STATUS"

az containerapp list \
    -g "$RG" \
    --query "[].{Name:name,Image:properties.template.containers[0].image,Min:properties.template.scale.minReplicas,Max:properties.template.scale.maxReplicas,State:properties.provisioningState}" \
    -o table

# ==========================================
# Deployment summary
# ==========================================

END_TIME=$(date +%s)
DURATION=$((END_TIME - START_TIME))

section "DEPLOYMENT COMPLETED"

echo "Image version : $TAG"
echo "Services      : ${SERVICES[*]}"
echo "Duration      : $((DURATION / 60))m $((DURATION % 60))s"
echo "Build         : PASSED"
echo "Tests         : PASSED"
echo "HTTP checks   : PASSED"
echo "Website       : $URL"

echo
echo "Previous image references (for manual rollback):"

for service in "${SERVICES[@]}"; do
    echo "$service : ${OLD_IMAGES[$service]}"
done

echo
echo "Authenticated workflows require functional testing."
echo "=========================================="
