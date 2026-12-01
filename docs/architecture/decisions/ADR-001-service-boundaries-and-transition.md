# ADR-001: Service boundaries and incremental M1 transition

- **Status:** Accepted; Phase 2 implementation in place
- **Date:** 2026-12-01

## Context

M1 is an operational MVC application with one `CivicVoiceDbContext` and a database containing data that belongs to several future service boundaries. A big-bang extraction would risk breaking citizen reporting, officer workflows, commissioner reporting, and authentication.

## Decision

Create separate Grievance, Department, and Status API hosts, an Ocelot edge gateway, and supporting Shared, Functions, and MCP projects. Keep M1 MVC, Domain, Application, Infrastructure, database, migrations, and Identity functional as a transitional monolith. Each API owns its own contracts, EF entities, DbContext, SQL Server database, and migration history. The gateway forwards approved service routes but does not access databases directly.

## Consequences

- M1 behavior remains available while endpoints/data migrate incrementally.
- There is temporary overlap between the M1 monolith's code/data and future service ownership.
- Service hosts now expose Phase 2 business APIs and independent SQL Server databases. Event delivery currently uses a service-authenticated HTTP outbox; Azure Service Bus remains future work.
- Each service can be deployed and scaled independently, subject to the remaining production hardening and operations work.
- Migration gates must compare behavior and records before retiring any M1 path.
- Ocelot route configuration is environment-specific; only explicitly listed routes are reachable through the gateway.
