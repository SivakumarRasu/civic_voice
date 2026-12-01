# CivicVoice Implementation Progress

## Phase 1 — Microservice architecture and solution restructuring

**Status: Complete**

- Stable M1 baseline identified as `59a0b1303c19617dcda0405d816e2d6efc71cd93`; local annotated tag `v1.0-m1` points to it.
- Work is on `feature/m2-architecture`. No push or merge has been performed.
- M1 MVC, Domain, Application, Infrastructure, tests, database, migrations, and SQL scripts are retained.
- Added .NET 10 Grievance, Department, and Status API projects, Ocelot gateway, Functions host, shared hosting/contracts project, and MCP host shell.
- Documented service boundaries, API contracts, database ownership, service dependencies, and architecture decisions.

## Phase 2 — Business microservices and independent SQL Server databases

**Status: Implemented; local validation complete. Production migration/operations remain future work.**

- Implemented service-owned EF entities and DbContexts for grievances/attachments/feedback/outbox, departments/categories/wards/officer memberships/assignments, and status history/SLA/escalations. No cross-service EF references or foreign keys were added.
- Added SQL Server Code First migrations (`InitialGrievance`, `InitialDepartment`, `InitialStatus`) and applied each to its own local database. No M1 schema/data changes or imports were performed.
- Implemented grievance create/read/list/search/filter/pagination, metadata validation, Department routing/SLA lookup, status transition validation and ETag concurrency, feedback eligibility/uniqueness, department catalogs/management/routing/assignments/workload, and status history/SLA breach/report/escalation APIs.
- Kept ASP.NET Core Identity in M1 MVC (no separate Auth API/database). Authenticated MVC-to-service calls use short-lived server-side JWTs; APIs validate JWT roles and require the service key for internal writes.
- Added a transactional Grievance outbox with authenticated HTTP delivery, retry/backoff, idempotent status/assignment handling, and terminal-assignment completion. Azure Service Bus, dead-letter/replay operations, and consistency alerting are not implemented.
- Added Development-only seed data and per-service environment-based connection strings.
- Added the non-destructive M1 import/cutover plan, database ownership diagram, updated API contracts and ADRs, requirements traceability, and Phase 2 Postman examples. Updated Codespaces setup instructions.
- M1 MVC data/workflows remain in place; the existing database and SQL scripts are preserved. The Phase 2 commit was pushed to `feature/m2-architecture` before the current uncommitted Phase 3 changes. No production import, cutover, or merge was performed.

### Phase 2 validation

- `dotnet restore CivicVoice.slnx` — succeeded earlier in this work.
- `dotnet test CivicVoice.slnx --no-restore` — succeeded: 21 M1 tests and 23 service tests passed (44 total, 0 failed).
- `dotnet build CivicVoice.slnx --no-restore` — succeeded, 0 errors (23 transitive package advisory warnings).
- Applied each generated service migration independently to local SQL Server successfully. These changes did not target the M1 database.
- `git diff --check` — passed after normalizing line endings in modified source/config files.
- The build reports transitive NU1902/NU1903 advisories for `System.Security.Cryptography.Pkcs` 9.0.4 and `System.Security.Cryptography.Xml` 9.0.0. No unrelated package upgrade was included.

### Remaining limitations

- A live authenticated end-to-end service flow and gateway authorization smoke test have not been performed.
- The HTTP outbox currently retries indefinitely without a dead-letter/replay UI or operational alerting.
- Photo binary upload/storage is not implemented; Grievance accepts and validates metadata/storage keys only.
- Identity remains in the M1 database; signing-key rotation, production secret management, and user migration/federation remain deployment decisions.
- The import plan is preparatory only; no M1 records have been imported.

## Phase 3 — Authentication, API gateway, and MVC integration

**Status: In progress; the first security and integration slice is implemented.**

- Hardened Identity: citizen-only self-registration, development-only POST/antiforgery quick login, stronger password policy, login lockout, and secure production cookies. Added baseline browser security headers.
- Removed the browser-facing API token endpoint. Authenticated MVC service requests now receive a short-lived JWT from a server-side delegating handler; token claims use the Identity subject and role claims.
- Replaced the YARP gateway configuration with Ocelot route tables for Development and Production. Protected service routes require JWTs, public catalog/routing routes are explicit, rate limits are configured, and internal write routes are not exposed through the gateway.
- Added optional typed MVC client integration for Department catalogs and Grievance creation/read. `ServiceApiIntegration:Enabled` defaults to `false` so existing M1 workflows remain available during migration; unsupported photo upload is rejected when this service-backed create path is enabled.
- Secured MVC grievance pages against anonymous access and cross-citizen reads; officers are limited to records assigned to their officer identity. Officer dashboards now reject departments outside their assignments. Dashboard counts use only the principal-visible result set.
- Added JWT issuer/delegating-handler unit tests.

### Phase 3 validation

- `dotnet build src/CivicVoice.MVC/CivicVoice.MVC.csproj --no-restore` — succeeded, 0 errors.
- `dotnet test tests/CivicVoice.Tests/CivicVoice.Tests.csproj --no-build` and `dotnet test tests/CivicVoice.Service.Tests/CivicVoice.Service.Tests.csproj --no-build` — succeeded: 27 MVC/M1 tests and 25 service tests passed (52 total, 0 failed), including new token, ownership, assignment, and authorization tests.
- `dotnet build CivicVoice.slnx --no-restore` — succeeded after adding the missing configuration namespace to the shared Service Bus subscriber (0 errors; existing transitive vulnerability advisories remain).
- Earlier local gateway smoke test: `/health` returned 200, protected grievance route without a JWT returned 401, and internal status-write path returned 404. Public category lookup returned 502 because the Department API was not running.
- Ocelot Production configuration started successfully in a local smoke test: `/health` returned 200, protected grievance/status reads returned 401 without a JWT, and the internal status-history write route returned 404.
- A live authenticated MVC → gateway → service workflow has not been verified; the public category lookup previously returned 502 because the Department API was not running.
- NuGet audit currently reports transitive moderate/high advisories for `System.Security.Cryptography.Pkcs` 9.0.4 and high advisories for `System.Security.Cryptography.Xml` 9.0.0; no package upgrade has been applied.

Phase 3 is not complete: full MVC workflow migration, browser-level registration/role authorization tests, production key management/rotation, and end-to-end authenticated service startup validation remain outstanding. Trusted forwarded-header handling and optional photo storage integration have been added but still need runtime verification. No cloud services were provisioned, and no new changes were pushed or merged.

## Phase 4 — Azure integrations (Redis, Blob Storage, Service Bus)

**Status: Local integration code and emulator configuration implemented; runtime validation remains blocked in this workspace.**

- Department catalog caching uses Redis when configured and falls back to in-memory caching otherwise; catalog writes invalidate affected cache entries.
- Grievance photo upload stores private JPEG/PNG/WebP blobs in Azure Blob Storage or Azurite, enforces a 5 MB cap, and verifies the uploaded blob's owner metadata before grievance creation. MVC's service-backed upload path is wired to the Grievance API.
- Grievance outbox delivery can be switched to Service Bus; Department and Status consumers handle their respective events. HTTP outbox delivery remains the default.
- Added local emulator topic and subscription configuration, including a status-event correlation filter, and documented opt-in Redis/Azurite/Service Bus environment settings.
- `dotnet build CivicVoice.slnx --no-restore` — succeeded, 0 errors.
- `dotnet test tests/CivicVoice.Tests/CivicVoice.Tests.csproj --no-build` — succeeded, 27 passed.
- `dotnet test tests/CivicVoice.Service.Tests/CivicVoice.Service.Tests.csproj --no-build` — succeeded, 25 passed.
- `docker compose config -q` passed. The local Azurite, Service Bus emulator, and Durable Task Scheduler containers started; the Service Bus emulator successfully created the configured topic, subscriptions, and status-event filter, and emulator ports were reachable from the app network.
- Client-level photo upload/ownership and broker publish/consume were not exercised. Emulator containers were stopped after validation; no Azure resources were provisioned. Operational retry/dead-letter/replay coverage remains outstanding.

## Phase 5 — Serverless workflows

**Status: Durable SLA escalation workflow implemented; local emulator/runtime validation remains outstanding.**

- Added a Durable Functions orchestration, started by a five-minute timer, that queries overdue grievances and calls the Status API's escalation endpoint.
- Service-to-service authorization is used for both the breach query and escalation write. The breach query now accepts the existing service authorization policy in addition to commissioner JWTs; gateway authorization remains in place for browser access.
- Escalation event IDs are stable per grievance and SLA deadline to keep repeated scheduled sweeps idempotent. A concurrent resolution conflict is handled as an expected no-op.
- Added optional Durable Task Scheduler emulator configuration alongside Azurite and documented startup settings.
- `dotnet build src/CivicVoice.Functions/CivicVoice.Functions.csproj --no-restore -m:1 /nodeReuse:false --verbosity minimal` — succeeded, 0 warnings and 0 errors.
- `dotnet build CivicVoice.slnx --no-restore -m:1 /nodeReuse:false --verbosity quiet` — exited successfully; existing transitive `System.Security.Cryptography.Pkcs` and `System.Security.Cryptography.Xml` advisories remain.
- The latest test rerun did not complete: the MVC/M1 project reported 25 passed before its test host crashed; the service project reported 8 passed before its test host crashed. The earlier 52-test run passed before the Phase 5 changes; rerun the suites serially in a stable environment before treating them as current verification.
- Durable Task Scheduler, Azurite, and Service Bus emulator containers started successfully; local Function execution was not verified because Azure Functions Core Tools could not install its host binary in this already-running container. No cloud resources were provisioned.
