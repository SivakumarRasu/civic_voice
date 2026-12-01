# Infrastructure

Phase 1 does not add deployment manifests or provision service databases. The existing `.devcontainer/docker-compose.yml` remains the local SQL Server and optional integration-service setup; it is deliberately not duplicated here.

Deployment/IaC should be added with the service database migration and runtime environment decisions. It must provision service-isolated database credentials and Azure Service Bus resources without committing secrets. See [database ownership](../docs/architecture/DATABASE_OWNERSHIP.md) and [the consistency ADR](../docs/architecture/decisions/ADR-003-service-data-consistency.md).
