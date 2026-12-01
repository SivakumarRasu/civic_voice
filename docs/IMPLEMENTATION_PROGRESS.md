# CivicVoice Implementation Progress

## Phase 1 — Microservice architecture and solution restructuring

**Status: Complete**

- Stable M1 baseline identified as `59a0b1303c19617dcda0405d816e2d6efc71cd93`; local annotated tag `v1.0-m1` points to it.
- Work is on `feature/m2-architecture`. No push or merge has been performed.
- Existing M1 MVC, Domain, Application, Infrastructure, and test projects are under `src/` and `tests/`. The M1 application and database path are retained during migration.
- Added .NET 10 scaffolds for the Grievance, Department, and Status APIs, a YARP API gateway, an Azure Functions isolated-worker host, a shared hosting project, and an MCP host shell.
- API hosts use development-only OpenAPI documents, `/health`, JSON console logging, and common Problem Details exception handling. Gateway development routes target the three local APIs.
- API hosts and the MVC application have non-conflicting local ports. The MVC HTTPS profile uses 5007 because 5001 is the gateway port.
- Documented data ownership, service dependencies, API contract plans, transition consistency, and architecture decisions in `docs/architecture/`.
- No Auth API was added in Phase 1. M1 ASP.NET Core Identity remains in the MVC app; moving it requires a compatible token/cookie transition and data migration before service endpoints are exposed.
- No service business endpoints, new service databases, MCP protocol tools, or event-bus consumers were introduced; those are beyond scaffolding and are explicitly captured as follow-on work.

### Validation

- `dotnet restore CivicVoice.slnx` — succeeded for all 12 projects.
- `dotnet build CivicVoice.slnx --no-restore` — succeeded with 0 errors. It reports 15 existing NU1902/NU1903 advisories for transitive `System.Security.Cryptography.Pkcs` 9.0.4 and `System.Security.Cryptography.Xml` 9.0.0 dependencies in M1 Infrastructure/MVC; those unrelated dependencies were not changed.
- `dotnet test tests/CivicVoice.Tests/CivicVoice.Tests.csproj --no-build` — 21 passed, 0 failed.
- Runtime smoke checks — Gateway `/health`, Grievance API `/health`, and Grievance API `/openapi/v1.json` returned HTTP 200. Database-backed MVC flows were not exercised because they require the configured SQL Server and M1 database.

## Next phase

Implement a service boundary incrementally: start with service-owned persistence and versioned API contracts, then migrate M1 workflows without removing the MVC fallback until parity is verified. See [the API contract plan](architecture/API_CONTRACT_PLAN.md) and [database ownership](architecture/DATABASE_OWNERSHIP.md).
