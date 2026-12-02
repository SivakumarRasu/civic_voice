# CivicVoice

CivicVoice is a municipal grievance reporting and tracking application built with ASP.NET Core MVC and .NET 10. Its services use SQL Server and Entity Framework Core; the Grievance API supports Azure Blob Storage attachments. Production applications are deployed to Azure Container Apps.

## Application architecture

- **MVC** — citizen, officer, and commissioner web experiences and Identity.
- **Department API** — departments, categories, wards, and assignments.
- **Grievance API** — grievance workflows, attachments, feedback, and outbox.
- **Status API** — status history and SLA reporting.
- **Ocelot API Gateway** — local API routing.
- **Infrastructure and Domain projects** — MVC persistence, domain logic, and EF Core migrations.

Redis, Azure Service Bus, Azure Functions, and MCP source projects remain in the repository for their existing optional integrations. They are not started by the standard development launcher or included in the current production deployment workflow.

## Requirements

- .NET 10 SDK
- Docker with Compose
- Azure CLI, `sqlcmd`, and OpenSSL for local infrastructure validation
- Azure CLI authentication for cloud-connected development and deployment

## Development

The supported development entry point is [`run-dev.sh`](./run-dev.sh). Configure `MSSQL_SA_PASSWORD` as a Codespaces secret or in an ignored `.env` file, then run:

```bash
git pull
./run-dev.sh local
```

Local mode uses the existing Compose SQL Server and Azurite services and starts the MVC, gateway, and three APIs. For status, logs, stopping, and restarting:

```bash
./run-dev.sh status
./run-dev.sh logs mvc
./run-dev.sh stop
./run-dev.sh restart local
```

Cloud-connected development requires explicit confirmation and uses live Azure SQL and Blob Storage. It disables migrations, demo seeding, Quick Login, and background outbox processing:

```bash
./run-dev.sh stop
./run-dev.sh cloud
```

Cloud mode can modify live records and attachments. Review the warning and only type `CONNECT` if you intend to use live resources. See the [Development Guide](./docs/DEVELOPMENT_GUIDE.md) for setup, credential handling, troubleshooting, and safety details.

## Build and tests

```bash
dotnet build CivicVoice.slnx
dotnet test CivicVoice.slnx
```

## Production deployment

[`deploy.sh`](./deploy.sh) builds and deploys the selected application to the existing Azure Container Apps environment. It preserves existing Azure secrets and does not rely on local development environment variables.

```bash
./deploy.sh mvc
```

Deploy all configured applications with:

```bash
./deploy.sh
```

Do not run deployment commands unless you intend to update Azure resources.

## Production user management

The [`manage-users.sh`](./manage-users.sh) launcher runs the isolated .NET console administration tool. It requires Azure CLI authentication and a deliberate `MANAGE` confirmation, then reads the existing MVC and Department database secrets from Azure Container Apps without writing them to disk:

```bash
az login --use-device-code
./manage-users.sh
```

The tool validates the approved production SQL server, database names, encryption, and certificate validation before connecting. Each account or assignment change requires a second `CONFIRM` prompt. It does not start web applications, run migrations, seed users, or deploy Azure resources. Use only for authorized production administration. See the [Development Guide](./docs/DEVELOPMENT_GUIDE.md#production-user-management) for safeguards and limitations.

## Documentation

- [Development Guide](./docs/DEVELOPMENT_GUIDE.md) — supported local/cloud development and deployment workflows.
- [Architecture documentation](./docs/architecture/) — service boundaries, data ownership, API contracts, and architecture decisions.
- [Implementation progress](./docs/IMPLEMENTATION_PROGRESS.md) — project status and tracked milestones.
- [Role-based portals](./docs/ROLE_BASED_PORTALS.md) — user roles and portal behavior.

## Credentials and generated files

Never commit `.env`, `.civicvoice-*.sh`, credentials, certificates, runtime logs, or generated build/test output. Use Codespaces secrets, Azure CLI authentication, or ignored local configuration. Local Quick Login and demo data are Development-only; do not use development credentials with production resources.
