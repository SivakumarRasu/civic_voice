# CivicVoice Implementation Progress

## Phase 1 — Microservice architecture and solution restructuring

**Status: Complete**

- Stable M1 baseline identified as `59a0b1303c19617dcda0405d816e2d6efc71cd93`; local annotated tag `v1.0-m1` points to it.
- Work is on `feature/m2-architecture`. No push or merge has been performed.
- M1 MVC, Domain, Application, Infrastructure, tests, database, migrations, and SQL scripts are retained.
- Added .NET 10 Grievance, Department, and Status API projects, YARP gateway, Functions host, shared hosting/contracts project, and MCP host shell.
- Documented service boundaries, API contracts, database ownership, service dependencies, and architecture decisions.

## Phase 2 — Business microservices and independent SQL Server databases

**Status: Implemented; local validation complete. Production migration/operations remain future work.**

- Implemented service-owned EF entities and DbContexts for grievances/attachments/feedback/outbox, departments/categories/wards/officer memberships/assignments, and status history/SLA/escalations. No cross-service EF references or foreign keys were added.
- Added SQL Server Code First migrations (`InitialGrievance`, `InitialDepartment`, `InitialStatus`) and applied each to its own local database. No M1 schema/data changes or imports were performed.
- Implemented grievance create/read/list/search/filter/pagination, metadata validation, Department routing/SLA lookup, status transition validation and ETag concurrency, feedback eligibility/uniqueness, department catalogs/management/routing/assignments/workload, and status history/SLA breach/report/escalation APIs.
- Kept ASP.NET Core Identity in M1 MVC (no separate Auth API/database). The MVC app issues short-lived JWTs via an antiforgery-protected endpoint; APIs validate JWT roles and require the service key for internal writes.
- Added a transactional Grievance outbox with authenticated HTTP delivery, retry/backoff, idempotent status/assignment handling, and terminal-assignment completion. Azure Service Bus, dead-letter/replay operations, and consistency alerting are not implemented.
- Added Development-only seed data and per-service environment-based connection strings.
- Added the non-destructive M1 import/cutover plan, database ownership diagram, updated API contracts and ADRs, requirements traceability, and Phase 2 Postman examples. Updated Codespaces setup instructions.
- M1 MVC data/workflows remain in place; the existing database and SQL scripts are preserved. No production import, cutover, push, or merge was performed.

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
