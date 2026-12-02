# CivicVoice Development Guide

The supported entry points are `./run-dev.sh` for local or cloud-connected development and `./deploy.sh` for Azure Container Apps deployment. The older startup scripts are retired.

## Fresh Codespaces setup

1. Create the Codespace from the CivicVoice repository.
2. Configure `MSSQL_SA_PASSWORD` as a Codespaces secret, or put it only in the ignored `.env` file.
3. Pull the repository:

```bash
git pull
```

4. Start local development:

```bash
./run-dev.sh local
```

The normal local workflow is:

```bash
git pull
./run-dev.sh local
```

Prerequisites are Docker, the .NET 10 SDK, Azure CLI, `sqlcmd`, and `openssl`. Docker Compose must include the existing `sqlserver` and `azurite` services.

## Local development

Local mode uses the existing Compose project and persistent volumes. It starts only `sqlserver` and `azurite`; it does not recreate the active Codespaces app container or start Redis, RedisInsight, Service Bus, Durable Task Scheduler, or Azure Functions.

The launcher:

- validates SQL authentication with `sqlcmd`;
- validates Azurite authentication;
- creates `civicvoice-attachments`;
- enables migrations and development seeding;
- enables Quick Login;
- disables Redis and Service Bus;
- starts Department, Status, Grievance, Gateway, and MVC in dependency order.

## SQL password setup

Set a Codespaces secret:

```text
MSSQL_SA_PASSWORD=<existing persistent database password>
```

Or use the ignored local `.env`:

```dotenv
MSSQL_SA_PASSWORD=<existing persistent database password>
```

Do not generate or change this password for an existing persistent SQL volume.

## Cloud-connected development

Cloud mode requires explicit confirmation and live Azure access:

```bash
./run-dev.sh stop
./run-dev.sh cloud
```

Authenticate when required:

```bash
az login --use-device-code
```

The launcher retrieves only the five documented Container App database/blob secrets. It disables migrations, seeding, Identity role initialization, Quick Login, Redis, Service Bus, Azure Functions, and outbox processing.

Cloud operations can modify live Azure SQL records and Blob attachments. Do not use cloud mode for cleanup, load, or destructive tests.

## Ports and forwarding

Normal local access is `http://localhost:5000`.

In Codespaces, use the private forwarded MVC URL:

```text
https://<CODESPACE_NAME>-5000.<GITHUB_CODESPACES_PORT_FORWARDING_DOMAIN>
```

Keep all development ports private. The launcher never changes a port to public visibility.

## Status, logs, stop, and restart

```bash
./run-dev.sh status
./run-dev.sh logs mvc
./run-dev.sh logs gateway
./run-dev.sh logs department
./run-dev.sh logs grievance
./run-dev.sh logs status
./run-dev.sh stop
./run-dev.sh restart local
./run-dev.sh restart cloud
```

Logs are stored under the ignored `.civicvoice-dev/logs/` directory.

## Troubleshooting

### Port conflicts

The launcher reports occupied ports and never stops unrelated processes. Stop the conflicting process yourself or choose the command:

```bash
./run-dev.sh stop
```

Only processes with verified CivicVoice launcher ownership are stopped.

### SQL firewall

Cloud mode never changes firewall rules. If Azure SQL rejects the Codespaces IP, add that public IP manually in the Azure SQL server networking configuration or use an approved organizational network access method.

### Azurite

Verify Docker and Azurite:

```bash
docker compose -p civic_voice_devcontainer -f .devcontainer/docker-compose.yml up -d sqlserver azurite
docker compose -p civic_voice_devcontainer -f .devcontainer/docker-compose.yml ps
```

Do not delete the `mssql-data` or `azurite-data` volumes to solve a password or key issue.

## Credential management

Do not print or commit secrets. `.gitignore` and `.dockerignore` exclude `.civicvoice-*.sh`, `.civicvoice-dev/`, `.env*`, certificates, keys, `secrets.json`, and `local.settings.json`. Use Codespaces secrets or ignored environment files instead.

The launcher generates in-memory development JWT and service keys. It does not persist cloud credentials or production signing keys and does not copy production Data Protection certificates.

## Configuration switches

| Setting | Default | Purpose |
|---|---:|---|
| `DatabaseInitialization__ApplyMigrations` | `true` | Applies EF Core migrations at startup |
| `DatabaseInitialization__SeedDevelopmentData` | Development-only | Seeds development roles and data |
| `DevelopmentFeatures__EnableQuickLogin` | Development only | Enables MVC Quick Login UI and action |
| `BackgroundServices__EnableOutboxDispatcher` | `true` | Registers the grievance outbox dispatcher |

Cloud mode explicitly sets all four switches to safe values. Development seeding is rejected outside `ASPNETCORE_ENVIRONMENT=Development`.

## Production deployment

Deployment continues to use `deploy.sh` and existing Azure secrets:

```bash
./deploy.sh mvc
```

Or deploy all configured applications:

```bash
./deploy.sh
```

`deploy.sh` preserves existing Azure secrets and does not source or depend on development environment variables.

## Production user management

Use the separate `manage-users.sh` launcher only for authorized production account administration:

```bash
az login --use-device-code
./manage-users.sh
```

The launcher checks Azure CLI authentication, asks for `MANAGE`, clears inherited application configuration, and retrieves the existing `mvc-db` and `department-db` Container App secrets into process environment variables. The secrets are not printed or persisted to disk. The .NET 10 console validates both connection strings with `SqlConnectionStringBuilder`, requires the approved production SQL host and exact database names, and requires encryption with server-certificate validation. It refuses local or unexpected database targets.

Every write—including account creation, password reset, account activation/deactivation, unlock, and department assignment—requires a separate `CONFIRM`. Passwords are read without echo, confirmed, and passed only in process memory. Identity password/role operations use the existing `UserManager`, `RoleManager`, and MVC Identity database context; no SQL hash manipulation, web host, migration, seeding, or background worker is involved. The tool requires the existing Commissioner and DepartmentOfficer roles to be initialized; it does not create roles.

There is no MVC-side officer-to-department mapping in the current data model. Department membership is stored only in the Department API database using its existing `OfficerDepartmentRecord`; the console verifies the MVC Identity role before writing that database. MVC Identity writes use a database transaction. A Department assignment is one atomic write in its database, so there is no cross-database update to reconcile.

Deactivation uses Identity lockout with a reserved maximal lockout end date and verifies that Identity considers the account locked. The tool refuses to deactivate the last active Commissioner. Password resets and status changes rotate the Identity security stamp, which invalidates MVC cookie sessions when the standard security-stamp validation runs. Already-issued 10-minute bearer tokens are stateless and remain valid until expiry.

The tool does not write to production during builds or automated tests; tests use EF Core's isolated InMemory provider. Do not pass passwords on command lines, enable shell tracing, redirect credentials to logs, or run the console with arbitrary database settings. To build without accessing Azure:

```bash
dotnet build tools/CivicVoice.UserAdmin/CivicVoice.UserAdmin.csproj
dotnet test CivicVoice.slnx
```
