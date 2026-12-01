# Database ownership and consistency

## Database boundaries and sources of truth

Each API owns one SQL Server database, an EF Core DbContext, its entities, and migration history. Cross-service data is represented by scalar IDs only.

| Database | Source-of-truth data | Local relationships |
|---|---|---|
| `CivicVoiceGrievanceDB` | Grievances, attachment metadata, feedback, and current grievance state | Attachments reference grievances; feedback references grievances. Department, category, and ward are scalar IDs. |
| `CivicVoiceDepartmentDB` | Departments, categories and their department/SLA mapping, wards, officer membership, assignments | Categories, memberships, and assignments reference local departments. Grievance IDs are scalar references. |
| `CivicVoiceStatusDB` | Status history, SLA tracking projection, and escalation history | No cross-database foreign keys. Grievance, category, and department are scalar IDs. |
| Existing `CivicVoiceDb` | M1 Identity users/roles and the complete transitional M1 model | M1 relationships remain intact until an explicit, verified cutover. No API service uses this DbContext. |

`Department.Category.DefaultSlaHours` is the policy source of truth. The due time calculated at grievance creation is authoritative on the Grievance record; Status Service keeps a local SLA projection copied from status events. Grievance Service owns current state; Status Service owns the immutable history and reporting projection. Attachment bytes remain in external/object storage; only metadata and a storage key are owned by Grievance Service.

No separate Auth API or Auth database is created. M1 ASP.NET Core Identity remains the identity source of truth in the existing M1 database. The MVC application issues short-lived API JWTs after its authenticated cookie/antiforgery flow; service APIs validate those tokens. This avoids creating a second user/role store during Phase 2.

## Database diagram

```mermaid
erDiagram
  GRIEVANCE_DB {
    int Grievances_Id PK
    string CitizenId
    int WardId
    int CategoryId
    int DepartmentId
    int Status
    datetime2 CreatedAtUtc
    datetime2 DueAtUtc
    rowversion RowVersion
    long GrievanceAttachments_Id PK
    int GrievanceAttachments_GrievanceId FK
    long Feedback_Id PK
    int Feedback_GrievanceId FK
    string Feedback_CitizenId
    uniqueidentifier OutboxMessages_Id PK
  }
  DEPARTMENT_DB {
    int Departments_Id PK
    string Departments_Name UK
    int Categories_Id PK
    int Categories_DepartmentId FK
    int Categories_DefaultSlaHours
    int Wards_Id PK
    int OfficerDepartments_Id PK
    int OfficerDepartments_DepartmentId FK
    long Assignments_Id PK
    int Assignments_DepartmentId FK
    int Assignments_GrievanceId
    uniqueidentifier Assignments_EventId UK
  }
  STATUS_DB {
    int StatusHistory_Id PK
    uniqueidentifier StatusHistory_EventId UK
    int StatusHistory_GrievanceId
    int SlaTracking_GrievanceId PK
    int SlaTracking_DepartmentId
    datetime2 SlaTracking_DeadlineUtc
    int EscalationHistory_Id PK
    uniqueidentifier EscalationHistory_EventId UK
    int EscalationHistory_GrievanceId
  }
  M1_DB {
    string AspNetUsers_Id PK
    string AspNetRoles_Id PK
    int M1_Grievances_Id
  }
  GRIEVANCE_DB ||--o{ GRIEVANCE_DB : "attachments and feedback; local FK"
  DEPARTMENT_DB ||--o{ DEPARTMENT_DB : "category, membership and assignment; local FK"
```

The diagram deliberately shows no relationship line between service databases. The M1 database is shown separately because it remains intact during migration.

## Constraints and operational configuration

- Grievance uses a SQL Server `rowversion` for conditional status updates; feedback is unique per grievance/citizen and attachment storage keys are unique.
- Department enforces unique department/category/ward names, unique officer membership per department, and unique assignment event IDs.
- Status enforces unique history/escalation event IDs, one SLA projection per grievance, and indexes for grievance history and department/deadline/status reporting.
- Service-owned timestamps are UTC `datetime2`; database relationships exist only within a service.
- Development seed data is applied only in Development. APIs run EF migrations at startup; design-time factories also support `dotnet ef`.
- Connection strings are supplied through `ConnectionStrings__GrievanceDatabase`, `ConnectionStrings__DepartmentDatabase`, and `ConnectionStrings__StatusDatabase`. The M1 app continues to use `ConnectionStrings__DefaultConnection`.
- The initial migrations are `InitialGrievance`, `InitialDepartment`, and `InitialStatus`. They were applied to the three independent local databases during Phase 2 validation. No M1 database/schema migration was run.

## Consistency and delivery

1. Grievance Service calls Department Service for the route/SLA policy, then atomically persists the new grievance and its outbox messages.
2. The Grievance outbox dispatcher sends versioned status and assignment contracts with `X-Service-Key`. The Status write and Department assignment/status synchronization endpoints require service authentication.
3. Outbox events are at-least-once. Status history is deduplicated by event ID, assignment requests are deduplicated by event ID, and closing an already inactive assignment is idempotent. Consumers update only their local database.
4. Grievance current state is immediately authoritative. Status history/SLA projections and assignment workload are eventually consistent while outbox delivery is pending.
5. Delivery failures increment attempts and store `LastError`/`NextAttemptAtUtc`; retry delay grows exponentially to 256 seconds and retries continue. There is no broker, dead-letter queue, or operator replay UI in Phase 2. Operators need database/log monitoring until that operational surface is built.
6. No distributed transaction or cross-database trigger is used. Existing M1 SQL scripts/triggers and database are retained; service-owned history is created from outbox events.

## Non-destructive M1 migration

See [the M1 data import and cutover plan](M1_DATA_IMPORT_PLAN.md). No M1 data has been copied or rewritten by Phase 2.
