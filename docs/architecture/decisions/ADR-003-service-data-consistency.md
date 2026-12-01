# ADR-003: Service-owned data and eventual consistency

- **Status:** Accepted; HTTP outbox remains the default and optional Service Bus delivery is available for local integration testing
- **Date:** 2026-12-01

## Context

Grievance, department, status, and authentication data originated in the M1 database. The target services must not depend on cross-database joins, shared EF entities, cross-database triggers, or distributed transactions.

## Decision

Assign each record type to one owning service (see [database ownership](../DATABASE_OWNERSHIP.md)). Grievance Service commits business changes and outbox events atomically. The hosted dispatcher sends contracts through either service-authenticated HTTP or an optional Service Bus topic transport. HTTP remains the default. Consumers deduplicate by event ID where they persist records and update only their local database. The local emulator provides subscriptions for Department and Status; broker delivery still requires cloud dead-letter/replay operations, monitoring, and production configuration before it can be considered production-ready. Use synchronous service APIs only for data required to complete a request, such as resolving a category's department during grievance submission.

## Consequences

- Cross-service projections and status history may be eventually consistent.
- The outbox records attempt count, last error, and next retry time and retries indefinitely. Status history and assignment creation are idempotent. Invalid broker events are dead-lettered by consumers, but there is no dead-letter/replay UI or operational alerting; these remain production-readiness gaps.
- Grievance Service owns current state and persists its status event in the same database transaction. Delivery outages do not silently lose that event. Status Service owns history/SLA projections; Department Service closes completed assignments after a resolved/rejected event.
- Grievance creation fails explicitly if the required Department routing lookup fails. No distributed transaction is used.
- Each service has a separate database, DbContext, EF entity set, and migrations. Cross-service identifiers remain scalar IDs; no cross-database foreign keys or triggers are created.
- The service databases, migrations, authenticated HTTP outbox delivery, optional broker publisher/consumers, and local emulator topic configuration are implemented. Operational replay/consistency tooling and live broker runtime validation remain outstanding.
