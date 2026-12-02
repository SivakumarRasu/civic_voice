#!/usr/bin/env bash
set -Eeuo pipefail
set +x
umask 077
cd -- "$(dirname -- "${BASH_SOURCE[0]}")"
RG=civicvoice-rg
TOOL=tools/CivicVoice.UserAdmin/CivicVoice.UserAdmin.csproj
fail(){ printf 'ERROR: %s\n' "$*" >&2; exit 1; }
for cmd in az dotnet; do command -v "$cmd" >/dev/null || fail "$cmd is required"; done
[[ -f "$TOOL" ]] || fail "Missing $TOOL. Implement the Identity administration console project before running this launcher."
az account show -o none >/dev/null 2>&1 || fail 'Azure CLI is not authenticated. Run az login --use-device-code first.'
printf 'WARNING: This tool modifies LIVE CivicVoice production accounts.\n'
read -r -p 'Type MANAGE to continue: ' confirm
[[ "$confirm" == MANAGE ]] || exit 0
# Use a clean application configuration; do not inherit local database settings.
while IFS= read -r name; do
 case "$name" in
  *__*|CIVICVOICE_*|JWT_SIGNING_KEY|MSSQL_SA_PASSWORD|AZURE_STORAGE_CONNECTION_STRING|AzureWebJobsStorage|AzureFunctionsJobHost__*|ASPNETCORE_URLS|DOTNET_STARTUP_HOOKS|DOTNET_ADDITIONAL_DEPS)
   unset "$name"
   ;;
 esac
done < <(compgen -e)
export DOTNET_ENVIRONMENT=Production ASPNETCORE_ENVIRONMENT=Production
export DatabaseInitialization__ApplyMigrations=false DatabaseInitialization__SeedDevelopmentData=false DevelopmentFeatures__EnableQuickLogin=false BackgroundServices__EnableOutboxDispatcher=false
secret(){ local value; value=$(az containerapp secret show -g "$RG" -n "$1" --secret-name "$2" --query value -o tsv 2>/dev/null) || return 1; [[ -n "$value" && "$value" != null && "$value" != None ]] || return 1; printf '%s' "$value"; }
# Build before loading secrets into the environment.
dotnet build "$TOOL" -c Release --nologo
ConnectionStrings__DefaultConnection=$(secret civicvoice-mvc-v2 mvc-db) || fail 'Cannot retrieve MVC database secret.'
ConnectionStrings__DepartmentDatabase=$(secret civicvoice-department-v2 department-db) || fail 'Cannot retrieve Department database secret.'
export ConnectionStrings__DefaultConnection ConnectionStrings__DepartmentDatabase
# Azure CLI has already returned the secrets; do not pass its authentication context to the console.
unset AZURE_CLIENT_SECRET AZURE_CLIENT_ID AZURE_TENANT_ID AZURE_SUBSCRIPTION_ID
# The console must validate both strings using SqlConnectionStringBuilder before connecting.
exec dotnet run --project "$TOOL" -c Release --no-build --no-launch-profile -- --production
