
#!/usr/bin/env bash

set -Eeuo pipefail
set +x

RG="civicvoice-rg"
ENV="civicvoice-env-v2"
ACR="civicvoiceacr2026.azurecr.io"
TAG="v3"

echo "========== VALIDATING CREDENTIALS =========="

REQUIRED_VARS=(
    ConnectionStrings__DefaultConnection
    ConnectionStrings__DepartmentDatabase
    ConnectionStrings__GrievanceDatabase
    ConnectionStrings__StatusDatabase
    Authentication__SigningKey
    ServiceAuthentication__ApiKey
    BlobStorage__ConnectionString
    DP_CERT_BASE64
    DP_CERT_PASSWORD
)

for var in "${REQUIRED_VARS[@]}"; do
    if [[ -z "${!var:-}" ]]; then
        echo "ERROR: $var is missing"
        exit 1
    fi
    echo "$var : LOADED"
done

for var in "${REQUIRED_VARS[@]:0:4}"; do
    if [[ "${!var}" != *"Server=tcp:civicvoice-sql-2026.database.windows.net,1433;"* ]]; then
        echo "ERROR: Incorrect Azure SQL server in $var"
        exit 1
    fi
done

IDENTITY_ID=$(az identity show \
    -g "$RG" -n civicvoice-identity \
    --query id -o tsv)

COMMON=(
    --resource-group "$RG"
    --environment "$ENV"
    --user-assigned "$IDENTITY_ID"
    --registry-server "$ACR"
    --registry-identity "$IDENTITY_ID"
    --target-port 8080
    --transport auto
    --cpu 0.25
    --memory 0.5Gi
    --min-replicas 1
    --max-replicas 1
    --output table
)

verify_secret() {
    local app="$1"
    local secret="$2"
    local expected="$3"
    local actual

    actual=$(az containerapp secret show \
        -n "$app" -g "$RG" \
        --secret-name "$secret" \
        --query value -o tsv)

    if [[ "$actual" != "$expected" ]]; then
        echo "ERROR: Secret mismatch: $app / $secret"
        exit 1
    fi

    echo "Verified: $app / $secret"
}

get_fqdn() {
    az containerapp show \
        -n "$1" -g "$RG" \
        --query properties.configuration.ingress.fqdn \
        -o tsv
}

wait_healthy() {
    local app="$1"
    local revision
    local health

    revision=$(az containerapp show \
        -n "$app" -g "$RG" \
        --query properties.latestRevisionName -o tsv)

    for ((i=1; i<=30; i++)); do
        health=$(az containerapp revision show \
            -n "$app" -g "$RG" \
            --revision "$revision" \
            --query properties.healthState -o tsv)

        echo "$app : ${health:-Pending}"

        if [[ "$health" == "Healthy" ]]; then
            return 0
        fi

        sleep 15
    done

    echo "ERROR: Health verification timed out: $app"
    return 1
}

echo "========== VERIFYING DEPARTMENT =========="

verify_secret civicvoice-department-v2 \
    department-db "$ConnectionStrings__DepartmentDatabase"

verify_secret civicvoice-department-v2 \
    jwt-signing-key "$Authentication__SigningKey"

verify_secret civicvoice-department-v2 \
    service-api-key "$ServiceAuthentication__ApiKey"

DEPARTMENT_FQDN=$(get_fqdn civicvoice-department-v2)

echo "========== DEPLOYING STATUS API =========="

az containerapp create \
    "${COMMON[@]}" \
    --name civicvoice-status-v2 \
    --image "$ACR/civicvoice-status:$TAG" \
    --ingress internal \
    --secrets \
        "status-db=$ConnectionStrings__StatusDatabase" \
        "jwt-signing-key=$Authentication__SigningKey" \
        "service-api-key=$ServiceAuthentication__ApiKey" \
    --env-vars \
        "ASPNETCORE_ENVIRONMENT=Production" \
        "DOTNET_ENVIRONMENT=Production" \
        "ConnectionStrings__StatusDatabase=secretref:status-db" \
        "Authentication__SigningKey=secretref:jwt-signing-key" \
        "ServiceAuthentication__ApiKey=secretref:service-api-key" \
        "ServiceBus__ConnectionString="

verify_secret civicvoice-status-v2 \
    status-db "$ConnectionStrings__StatusDatabase"

verify_secret civicvoice-status-v2 \
    jwt-signing-key "$Authentication__SigningKey"

verify_secret civicvoice-status-v2 \
    service-api-key "$ServiceAuthentication__ApiKey"

wait_healthy civicvoice-status-v2

STATUS_FQDN=$(get_fqdn civicvoice-status-v2)

echo "========== DEPLOYING GRIEVANCE API =========="

az containerapp create \
    "${COMMON[@]}" \
    --name civicvoice-grievance-v2 \
    --image "$ACR/civicvoice-grievance:$TAG" \
    --ingress internal \
    --secrets \
        "grievance-db=$ConnectionStrings__GrievanceDatabase" \
        "jwt-signing-key=$Authentication__SigningKey" \
        "service-api-key=$ServiceAuthentication__ApiKey" \
        "blob-connection=$BlobStorage__ConnectionString" \
    --env-vars \
        "ASPNETCORE_ENVIRONMENT=Production" \
        "DOTNET_ENVIRONMENT=Production" \
        "ConnectionStrings__GrievanceDatabase=secretref:grievance-db" \
        "Authentication__SigningKey=secretref:jwt-signing-key" \
        "ServiceAuthentication__ApiKey=secretref:service-api-key" \
        "BlobStorage__ConnectionString=secretref:blob-connection" \
        "BlobStorage__ContainerName=civicvoice-attachments" \
        "DepartmentServiceUrl=https://${DEPARTMENT_FQDN}/" \
        "ServiceBus__ConnectionString="

verify_secret civicvoice-grievance-v2 \
    grievance-db "$ConnectionStrings__GrievanceDatabase"

verify_secret civicvoice-grievance-v2 \
    jwt-signing-key "$Authentication__SigningKey"

verify_secret civicvoice-grievance-v2 \
    service-api-key "$ServiceAuthentication__ApiKey"

verify_secret civicvoice-grievance-v2 \
    blob-connection "$BlobStorage__ConnectionString"

wait_healthy civicvoice-grievance-v2

GRIEVANCE_FQDN=$(get_fqdn civicvoice-grievance-v2)

echo "========== GENERATING GATEWAY ROUTES =========="

ROUTE_CONFIG=$(jq -r \
    --arg grievance "$GRIEVANCE_FQDN" \
    --arg department "$DEPARTMENT_FQDN" \
    --arg status "$STATUS_FQDN" \
    '
    .Routes | to_entries[] |
    .key as $i |
    .value.DownstreamHostAndPorts[0].Host as $host |
    (
        if $host == "grievance-api" then $grievance
        elif $host == "department-api" then $department
        elif $host == "status-api" then $status
        else error("Unknown downstream host: " + $host)
        end
    ) as $fqdn |
    "Routes__\($i)__DownstreamHostAndPorts__0__Host=\($fqdn)",
    "Routes__\($i)__DownstreamHostAndPorts__0__Port=443",
    "Routes__\($i)__DownstreamScheme=https"
    ' src/CivicVoice.ApiGateway/ocelot.Production.json)

mapfile -t ROUTE_ENV <<< "$ROUTE_CONFIG"

echo "Generated ${#ROUTE_ENV[@]} route variables"

echo "========== DEPLOYING GATEWAY =========="

az containerapp create \
    "${COMMON[@]}" \
    --name civicvoice-gateway-v2 \
    --image "$ACR/civicvoice-gateway:$TAG" \
    --ingress internal \
    --secrets \
        "jwt-signing-key=$Authentication__SigningKey" \
    --env-vars \
        "ASPNETCORE_ENVIRONMENT=Production" \
        "DOTNET_ENVIRONMENT=Production" \
        "Authentication__SigningKey=secretref:jwt-signing-key" \
        "${ROUTE_ENV[@]}"

verify_secret civicvoice-gateway-v2 \
    jwt-signing-key "$Authentication__SigningKey"

GATEWAY_FQDN=$(get_fqdn civicvoice-gateway-v2)

az containerapp update \
    -n civicvoice-gateway-v2 -g "$RG" \
    --set-env-vars \
        "GlobalConfiguration__BaseUrl=https://${GATEWAY_FQDN}" \
    -o none

wait_healthy civicvoice-gateway-v2

echo "========== DEPLOYING MVC =========="

az containerapp create \
    "${COMMON[@]}" \
    --name civicvoice-mvc-v2 \
    --image "$ACR/civicvoice-mvc:$TAG" \
    --ingress external \
    --secrets \
        "mvc-db=$ConnectionStrings__DefaultConnection" \
        "jwt-signing-key=$Authentication__SigningKey" \
        "blob-connection=$BlobStorage__ConnectionString" \
        "dp-certificate=$DP_CERT_BASE64" \
        "dp-certificate-password=$DP_CERT_PASSWORD" \
    --env-vars \
        "ASPNETCORE_ENVIRONMENT=Production" \
        "DOTNET_ENVIRONMENT=Production" \
        "ASPNETCORE_HTTP_PORTS=8080" \
        "ConnectionStrings__DefaultConnection=secretref:mvc-db" \
        "Authentication__SigningKey=secretref:jwt-signing-key" \
        "Authentication__Issuer=CivicVoice.MVC" \
        "Authentication__Audience=CivicVoice.Api" \
        "ServiceApiIntegration__Enabled=true" \
        "ReverseProxy__Enabled=true" \
        "ApiGateway__BaseAddress=https://${GATEWAY_FQDN}/" \
        "DataProtection__BlobConnectionString=secretref:blob-connection" \
        "DataProtection__CertificateBase64=secretref:dp-certificate" \
        "DataProtection__CertificatePassword=secretref:dp-certificate-password"

verify_secret civicvoice-mvc-v2 \
    mvc-db "$ConnectionStrings__DefaultConnection"

verify_secret civicvoice-mvc-v2 \
    jwt-signing-key "$Authentication__SigningKey"

verify_secret civicvoice-mvc-v2 \
    blob-connection "$BlobStorage__ConnectionString"

verify_secret civicvoice-mvc-v2 \
    dp-certificate "$DP_CERT_BASE64"

verify_secret civicvoice-mvc-v2 \
    dp-certificate-password "$DP_CERT_PASSWORD"

wait_healthy civicvoice-mvc-v2

MVC_FQDN=$(get_fqdn civicvoice-mvc-v2)

echo "=========================================="
echo " ALL APPLICATIONS DEPLOYED"
echo "=========================================="
echo "Department : https://$DEPARTMENT_FQDN"
echo "Status     : https://$STATUS_FQDN"
echo "Grievance  : https://$GRIEVANCE_FQDN"
echo "Gateway    : https://$GATEWAY_FQDN"
echo "Website    : https://$MVC_FQDN"
echo "=========================================="

echo "========== PUBLIC ENDPOINT TESTS =========="

for path in / /Account/Login /Account/Register; do
    echo "Testing $path"
    curl -sS --max-time 90 \
        -o /dev/null \
        -w "HTTP Status: %{http_code}\n" \
        "https://${MVC_FQDN}${path}"
done
