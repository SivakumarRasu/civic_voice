# Database Ownership and Consistency

## Ownership

Each service is the sole writer and source of truth for its owned records. Cross-service references are scalar IDs, never EF navigation properties or shared EF entities.

| Data | Source of truth | Cross-service references |
|---|---|---|
| Grievances, grievance attachment metadata, feedback, and current grievance state | Grievance Service | `DepartmentId`, `CategoryId`, `WardId`, and status references are IDs |
| Departments, categories, wards, assignments, and category-to-department routing rules | Department Service | `GrievanceId` is an ID |
| Status history, SLA tracking, SLA policy records, and escalation history | Status Service | `GrievanceId`, `CategoryId`, and `DepartmentId` are IDs |
| Users, roles, and authentication records | Existing MVC ASP.NET Core Identity store during M1 transition | A future auth integration uses a stable subject/user ID, not user-table joins |
| Attachment binary content | Object/blob storage; metadata belongs to Grievance Service | Grievance attachment metadata holds a storage key |

The existing M1 `CivicVoiceDbContext` and its migrations still contain records from multiple future ownership areas. That is a temporary migration state, not permission for new APIs to share the context. Phase 1 does not create service databases, copy data, or alter the M1 schema. After service migration, each service gets its own database, DbContext, EF entities, and migration history. A service may use the same SQL Server instance, but it must use a separate database and credentials scoped to its own data.

## Consistency plan

1. **Within a service:** make each business change and its outbox event atomic in that service's database.
2. **Between services:** publish versioned domain events through Azure Service Bus from the outbox. Consumers persist their local projection/record and processed event ID in one local transaction, then acknowledge the message.
3. **Retries and duplicates:** use stable event IDs, idempotent handlers, bounded retry, and a dead-letter queue with an operator-visible replay procedure. Consumers must tolerate at-least-once delivery.
4. **Read-after-write:** the owning service is authoritative immediately. Other service views (for example status history after a grievance transition) are eventually consistent; APIs return the owner/resource version or timestamps so clients can communicate that state.
5. **Synchronous requirements:** grievance submission may query Department Service for category routing. If that required lookup is unavailable, submission fails explicitly rather than persisting a guessed department. Do not use a distributed transaction.
6. **Status lifecycle:** Grievance Service owns and atomically changes the current grievance state. It publishes the state-change event through its outbox. Status Service owns the immutable history, SLA timers, and escalation records generated from that event. A status-history outage must not cause the state change and event to be silently lost.
7. **No cross-database reads/writes:** use service APIs or integration events. Store external IDs and, where necessary, event-time display snapshots rather than adding cross-service foreign keys or EF navigation properties.

The outbox, broker subscriptions, service databases, replay operations, and consistency monitoring are architectural requirements for the data-migration phase; they are not implemented by the Phase 1 host scaffolds.
