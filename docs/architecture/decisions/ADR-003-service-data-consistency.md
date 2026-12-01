# ADR-003: Service-owned data and eventual consistency

- **Status:** Accepted; Phase 2 uses an HTTP outbox while broker delivery remains deferred
- **Date:** 2026-12-01

## Context

Grievance, department, status, and authentication data originated in the M1 database. The target services must not depend on cross-database joins, shared EF entities, cross-database triggers, or distributed transactions.

## Decision

Assign each record type to one owning service (see [database ownership](../DATABASE_OWNERSHIP.md)). Grievance Service commits business changes and outbox events atomically. In Phase 2, a hosted dispatcher sends contracts over service-authenticated HTTP with retry/backoff. Consumers deduplicate by event ID where they persist records and update only their local database. Azure Service Bus is the target transport for a later phase, after subscriptions, dead-letter/replay operations, and monitoring are implemented. Use synchronous service APIs only for data required to complete a request, such as resolving a category's department during grievance submission.

## Consequences

- Cross-service projections and status history may be eventually consistent.
- The Phase 2 outbox records attempt count, last error, and next retry time and retries indefinitely. Status history and assignment creation are idempotent. There is no dead-letter/replay UI or operational alerting yet; these remain production-readiness gaps.
- Grievance Service owns current state and persists its status event in the same database transaction. Delivery outages do not silently lose that event. Status Service owns history/SLA projections; Department Service closes completed assignments after a resolved/rejected event.
- Grievance creation fails explicitly if the required Department routing lookup fails. No distributed transaction is used.
- Each service has a separate database, DbContext, EF entity set, and migrations. Cross-service identifiers remain scalar IDs; no cross-database foreign keys or triggers are created.
- The service databases, migrations, authenticated outbox delivery, and idempotent consumers are implemented. Broker subscriptions and operational replay/consistency tooling remain outstanding.
