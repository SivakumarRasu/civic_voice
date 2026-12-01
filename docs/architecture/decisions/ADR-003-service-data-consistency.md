# ADR-003: Service-owned data and eventual consistency

- **Status:** Accepted as the migration target; implementation deferred
- **Date:** 2026-12-01

## Context

Grievance, department, status, and authentication data currently coexist in the M1 database. The target services must not depend on cross-database joins, shared EF entities, or distributed transactions.

## Decision

Assign each record type to one owning service (see [database ownership](../DATABASE_OWNERSHIP.md)). Persist each service's business change and outbox event atomically. Use Azure Service Bus for at-least-once event delivery; consumers deduplicate by event ID and update only their local database. Use synchronous service APIs only for data required to complete a request, such as resolving a category's department during grievance submission.

## Consequences

- Cross-service projections and status history may be eventually consistent.
- Each owner is responsible for retries, idempotency, dead-letter handling, and replay visibility.
- Outbox tables, broker setup, service databases, and operational monitoring are required before the data migration relies on events; they are not part of Phase 1 scaffolding.
