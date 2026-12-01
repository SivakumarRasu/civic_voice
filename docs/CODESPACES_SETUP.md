# CivicVoice Codespaces Setup

This guide covers the MVC application, Ocelot gateway, .NET 10 Grievance, Department, and Status APIs with independent SQL Server databases, and a Durable Functions SLA escalation workflow. M1-backed workflows remain the default during migration; the MCP host remains a scaffold.

## Recommended Codespaces machine

Use at least **4 cores and 16 GB RAM** for the complete stack. SQL Server, the MVC application, and optional local-cloud or messaging services can exceed the capacity of smaller instances. Start only the services required for the phase being developed. Changing a Codespaces machine type can affect billing; select a larger type yourself only after reviewing the cost.

The workspace used to prepare this configuration reports Linux x86_64, 2 cores, 7.8 GiB RAM, and approximately 15 GiB free disk space. This is below the recommended size.

## Included tools

The devcontainer is based on the official .NET 10 devcontainer image and adds:

- Docker CLI and Compose v2 via the official `docker-outside-of-docker` devcontainer feature.
- Azure CLI and GitHub CLI via official devcontainer features.
- Node.js LTS for Azure Functions Core Tools v4.
- `dotnet-ef` 10.0.0, Microsoft SQL command-line tools 18, and SQLPackage.
- VS Code C# Dev Kit, GitHub Copilot, GitHub Copilot Chat, and SQL Server extensions.

The feature identifiers were checked against the official `devcontainers/features` repository. Azure Functions Core Tools is installed by `.devcontainer/setup.sh`; there is no official Azure Functions Core Tools feature at the feature identifier checked for this setup.

## Secrets and local environment

Never commit `.env`, connection strings containing passwords, JWT signing keys, Azure credentials, Service Bus keys, or Storage account keys. `.env` is ignored by Git; `.env.example` contains placeholders only.

For Codespaces, create a repository or organization secret named `MSSQL_SA_PASSWORD` with a unique, strong development password, then rebuild the container so Compose can use it. Do not change the machine type as part of this step.

For local Compose use:

```bash
cp .env.example .env
# Edit .env and set MSSQL_SA_PASSWORD to a strong development-only password.
```

The MVC application's connection string is supplied through Compose as `ConnectionStrings__DefaultConnection`; the three APIs use `ConnectionStrings__GrievanceDatabase`, `ConnectionStrings__DepartmentDatabase`, and `ConnectionStrings__StatusDatabase`. Compose points them at separate databases on the same SQL Server instance. When running outside Compose, provide complete connection strings through those environment variables. The server name must be reachable from each process (`sqlserver` from the Compose network, or `localhost` when SQL Server is reachable on the same host).

Set `JWT_SIGNING_KEY` and `CIVICVOICE_SERVICE_API_KEY` to separate random development secrets of at least 32 bytes before starting MVC, gateway, or API hosts. They map to `Authentication__SigningKey` and `ServiceAuthentication__ApiKey`. Never use the example placeholders in a shared or production environment.

## SQL Server and EF Core

Compose uses Microsoft's `mcr.microsoft.com/mssql/server:2022-latest` Developer image, accepts its EULA with `ACCEPT_EULA=Y`, and requires the `MSSQL_SA_PASSWORD` environment variable. SQL data persists in the named `mssql-data` volume. SQL Server is not published to a host port or Codespaces forwarded port; app containers connect using `sqlserver:1433`.

The Compose default preserves the existing M1 database name, `CivicVoiceDb`. `CIVICVOICE_DATABASE` changes the database used by the M1 MVC app; changing it does not copy data. M1 EF Core migrations remain in `src/CivicVoice.Infrastructure/Migrations`; they are not replaced or removed. The APIs use separate `CivicVoiceGrievanceDB`, `CivicVoiceDepartmentDB`, and `CivicVoiceStatusDB` databases, each with its own DbContext and migrations. Do not point service connection strings at the M1 database.

The devcontainer waits for SQL Server's TCP port health check before starting the application container. After connecting to the devcontainer, apply the existing migration with:

```bash
dotnet ef database update \
  --project src/CivicVoice.Infrastructure \
  --startup-project src/CivicVoice.MVC
```

`src/CivicVoice.MVC` also calls the existing initializer on startup, which runs `MigrateAsync()` and seeds demo data. The initializer currently logs and catches migration/seed failures, so check application logs rather than treating a running web process alone as proof that the database is ready.

Existing SQL scripts under `src/CivicVoice.Infrastructure/Sql` and `.devcontainer/mssql` are retained. The current M1 initializer does not automatically apply all custom SQL objects; do not run scripts against a database until you have reviewed their intended order and verified the target database. The APIs apply their own migrations on startup. Department, category, and ward seed IDs are fixed catalog identifiers; the Development seed uses `IDENTITY_INSERT` to preserve those IDs while API-created records continue to receive SQL Server-generated IDs. The Status Service migration `UseExternalGrievanceIdsForSlaTracking` rebuilds only its `SlaTracking` table while copying its rows, changing `GrievanceId` from a local identity to an externally assigned key. To apply that migration manually, configure `ConnectionStrings__StatusDatabase` for the Status database and run:

```bash
dotnet ef database update \
  --project src/Services/CivicVoice.Status.API \
  --startup-project src/Services/CivicVoice.Status.API \
  --context StatusDbContext
```

M1 data has not been imported; see [the non-destructive import plan](architecture/M1_DATA_IMPORT_PLAN.md) before planning any migration.

## Build, tests, and run

From the repository root in the devcontainer:

```bash
dotnet restore CivicVoice.slnx
dotnet build CivicVoice.slnx
dotnet test CivicVoice.slnx
dotnet run --project src/CivicVoice.MVC/CivicVoice.MVC.csproj
```

The gateway and service hosts can be started individually with `dotnet run --project` and the matching project path under `src/`. Configure the environment variables above first. API hosts apply migrations at startup; Development mode also adds service seed data.

For a complete local API stack, start each process in a separate terminal:

```bash
dotnet run --project src/Services/CivicVoice.Department.API/CivicVoice.Department.API.csproj
dotnet run --project src/Services/CivicVoice.Status.API/CivicVoice.Status.API.csproj
dotnet run --project src/Services/CivicVoice.Grievance.API/CivicVoice.Grievance.API.csproj
dotnet run --project src/CivicVoice.ApiGateway/CivicVoice.ApiGateway.csproj
```

In Compose, service-to-service URLs use the local defaults in API settings; override `DepartmentServiceUrl` and `StatusServiceUrl` if hosts run at different addresses. API business endpoints are available through the gateway under `/api/...` and `/api/v1/...`; internal service writes are not gateway routes. See the [API contract plan](architecture/API_CONTRACT_PLAN.md) for endpoint access rules.

The MVC HTTP launch profile binds to `0.0.0.0:5000`, which is reachable through Codespaces forwarding. The Codespaces proxy provides the forwarded HTTPS URL; the application itself listens on HTTP inside the private development container. `ServiceApiIntegration:Enabled` defaults to `false`; set `ServiceApiIntegration__Enabled=true` only when the gateway and service APIs are running and their connection settings point to reachable hosts. The current devcontainer Compose file does not start the gateway or service APIs. Do not publish database, Redis, internal API, or privileged MCP ports.

To start services directly from the repository root after setting `.env`:

```bash
docker compose --env-file .env -f .devcontainer/docker-compose.yml up -d sqlserver
docker compose --env-file .env -f .devcontainer/docker-compose.yml ps
```

Codespaces normally starts the configured `app` and its required `sqlserver` dependency when it creates the devcontainer. The database is not mapped to a public or forwarded port.

## Optional local services

These are opt-in Compose profiles and are not started by default:

```bash
docker compose --env-file .env -f .devcontainer/docker-compose.yml \
  --profile local-cloud up -d redis azurite
docker compose --env-file .env -f .devcontainer/docker-compose.yml \
  --profile local-messaging up -d servicebus-emulator
docker compose --env-file .env -f .devcontainer/docker-compose.yml \
  --profile local-cloud --profile local-workflows up -d azurite durable-task-scheduler
```

Redis and Azurite use persistent local volumes. The Azure Service Bus emulator uses Microsoft's Linux container image and the checked-in sample namespace configuration; it is intended only for local testing, and emulator entities do not persist across its restarts. The emulator and its management endpoint are not published to the host. Containerized applications should use Compose service names (for example `redis`, `azurite`, and `servicebus-emulator`) rather than `localhost`.

The emulator provisions the `civicvoice-events` topic with `department-events` and `status-events` subscriptions; only status-change events are forwarded to the Status subscription. The emulator's startup logs include its SQL connection string; do not share raw logs, and rotate the development SQL password if those logs are shared or the password is reused elsewhere. When running the API processes inside the Compose network, configure the optional integrations with these environment variables (keep them in the shell or an ignored local environment file):

```bash
export ConnectionStrings__Redis=redis:6379
export BlobStorage__ConnectionString='DefaultEndpointsProtocol=http;AccountName=devstoreaccount1;AccountKey=Eby8vdM02xNOcqFeqCnf2h==;BlobEndpoint=http://azurite:10000/devstoreaccount1;'
export ServiceBus__ConnectionString='Endpoint=sb://servicebus-emulator;SharedAccessKeyName=RootManageSharedAccessKey;SharedAccessKey=SAS_KEY_VALUE;UseDevelopmentEmulator=true;'
export ServiceBus__TopicName=civicvoice-events
export ServiceBus__DepartmentSubscription=department-events
export ServiceBus__StatusSubscription=status-events
```

Set `EventDelivery__Transport=ServiceBus` only for the Grievance API when testing broker delivery. Its default remains authenticated HTTP outbox delivery. Department and Status APIs start their subscribers only when the Service Bus connection string is configured. The sample Azurite and emulator credentials are public development-only values; never reuse them outside local development. If the applications run outside Compose, use reachable endpoints and never expose emulator ports publicly.

The optional Durable Task Scheduler emulator and Azurite profiles support the Functions SLA escalation workflow. Start them before `func start` in `src/CivicVoice.Functions`; the devcontainer provides the emulator connection settings. The workflow checks for breaches every five minutes and uses the Status API's service-authenticated read/write endpoints. The escalation event ID is deterministic for each grievance/deadline pair, so repeated sweeps do not create duplicate escalation records. A `409 Conflict` caused by a grievance being resolved between the breach query and escalation is treated as an expected race. Start the Status API first and set `ServiceAuthentication__ApiKey` to the same development key in both processes.

The M1-backed MVC workflows remain available while service-backed grievance creation/catalog lookup is opt-in. The gateway and APIs expose health checks; API OpenAPI documents are available only in Development. The Functions timer workflow requires the optional Durable Task Scheduler emulator and Azurite for local execution. The MCP protocol is not implemented. Keep these forwarded ports private.

## Forwarded ports

| Port | Intended service | Current state |
| --- | --- | --- |
| 5000 | MVC application | M1 |
| 5001 | Ocelot API gateway | Explicitly configured service routes |
| 5002 | Grievance API | Grievance business API |
| 5003 | Department API | Department/catalog/assignment API |
| 5004 | Status API | Status history and SLA API |
| 5005 | Auth API | Not created; M1 Identity remains in MVC |
| 5006 | MCP server | Host shell; MCP protocol not implemented |
| 5007 | MVC HTTPS profile | M1 alternate local profile |
| 7071 | Azure Functions | Health endpoint and scheduled SLA escalation workflow |

These ports are configured private. Use the HTTPS URL displayed in the Codespaces **Ports** view for browser access; do not hand-construct the forwarded URL. SQL Server (1433), Redis (6379), Azurite, and Service Bus are intentionally not forwarded.

## Azure CLI authentication

No Azure resources are created by this setup. For an interactive browser-capable terminal, use:

```bash
az login
```

If a browser cannot be opened, use the device-code flow:

```bash
az login --use-device-code
```

Complete authentication in the browser/device page shown by Azure CLI. Sign out with `az logout` when finished. Do not put access tokens or credentials in files or commit them. GitHub CLI authentication, if needed, can use `gh auth login --web`.

## Compatibility findings

- The projects target `net10.0`, matching the installed .NET 10 SDK and ASP.NET Core runtime; no framework upgrade was needed.
- No .NET Framework, LocalDB, Windows Integrated Authentication, IIS Express, or Windows-only file path dependencies were found in project source/configuration.
- The prior default SQL connection used `Trusted_Connection=True`; that Windows-authentication setting has been removed. Runtime connection details now come from environment configuration.
- The previous devcontainer used SQL Server 2019 and embedded an `sa` password in both Compose and `devcontainer.json`; the replacement uses SQL Server 2022 and an environment secret.
- GitHub Codespaces ports are HTTPS-forwarded by the Codespaces proxy. This application currently has no custom forwarded-header middleware because it does not generate absolute URLs from proxy headers; revisit that if an API, authentication callback, or secure-cookie flow depends on the externally forwarded scheme.
- Running the full stack is not verified in the current workspace: its Docker CLI and Docker socket are absent. A process listens on local port 1433, but its identity and credentials are not available to this task; do not assume it is the configured SQL Server container.
- With a deliberately unreachable database configured for an isolated HTTP check, `GET /Account/Login` returned HTTP 200. The database-dependent home page returned HTTP 500 in that check; no login submission or grievance workflow was attempted without the database.
- Azure CLI, GitHub CLI, Azure Functions Core Tools, and SQL tools are configured for creation of the devcontainer. Their installation could not be verified in this already-running workspace because its configured devcontainer was not rebuilt.
- Build restore reported existing transitive `System.Security.Cryptography.Pkcs` 9.0.4 and `System.Security.Cryptography.Xml` 9.0.0 vulnerability advisories. This environment task did not change application dependencies; review those advisories separately before production use.

## Troubleshooting

- **Compose says `MSSQL_SA_PASSWORD` is missing:** add it as a Codespaces secret and rebuild, or set it in an ignored local `.env`.
- **Compose cannot find Docker:** use a Codespaces devcontainer rebuild with Docker-outside-of-Docker enabled. The current workspace has no Docker binary/socket, so containers cannot be started from it.
- **SQL connection fails:** ensure `sqlserver` is healthy; use the Compose service DNS name from the app container and `localhost` only for a process in the same network namespace. Check the `ConnectionStrings__DefaultConnection` environment variable without printing its secret value.
- **Azure Functions Core Tools is missing:** `.devcontainer/setup.sh` installs and verifies v4 with npm after container creation; `./start-proj.sh` and `./fix-functions.sh` use the same installer to recover if it is later missing. The npm install is used because the Microsoft APT repository may not publish Core Tools for every Ubuntu release/architecture.
- **EF tool is missing:** run `bash .devcontainer/setup.sh`, or install `dotnet-ef` version 10.0.0 with `dotnet tool install --global dotnet-ef --version 10.0.0`.
- **Port is not reachable:** confirm the process listens on `0.0.0.0` and the port is forwarded privately in the Codespaces Ports view.
- **SQL volume needs to be reset:** named volumes preserve data. Do not remove the volume unless intentionally discarding the local database.
- **Azure CLI login fails in a terminal:** retry with `az login --use-device-code`; no paid Azure resources are needed for local setup.
