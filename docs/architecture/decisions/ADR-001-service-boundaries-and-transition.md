# ADR-001: Service boundaries and incremental M1 transition

- **Status:** Accepted for Phase 1
- **Date:** 2026-12-01

## Context

M1 is an operational MVC application with one `CivicVoiceDbContext` and a database containing data that belongs to several future service boundaries. A big-bang extraction would risk breaking citizen reporting, officer workflows, commissioner reporting, and authentication.

## Decision

Create separate Grievance, Department, and Status API hosts, a YARP edge gateway, and supporting Shared, Functions, and MCP projects. Keep M1 MVC, Domain, Application, Infrastructure, database, migrations, and Identity functional as a transitional monolith. New service code owns its own API contracts and will own its own EF models and DbContext when persistence work begins. The gateway forwards service-specific paths but does not access databases directly.

## Consequences

- M1 behavior remains available while endpoints/data migrate incrementally.
- There is temporary overlap between the M1 monolith's code/data and future service ownership.
- Phase 1 service hosts expose infrastructure endpoints only; business APIs and independent databases are follow-on work.
- Each service can be deployed and scaled independently after service-owned persistence and integration contracts are implemented.
- Migration gates must compare behavior and records before retiring any M1 path.
