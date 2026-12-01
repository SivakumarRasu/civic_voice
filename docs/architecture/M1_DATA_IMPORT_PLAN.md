# M1 data import and cutover plan

## Safety and current state

Phase 2 creates empty service databases and Development-only seed data; it does not copy, alter, or delete M1 records. Keep the existing `CivicVoiceDb`, M1 EF migrations, and checked-in SQL scripts intact. Never point service migrations or import tooling at `CivicVoiceDb`.

Before any real import, obtain owner approval, capture and verify a restorable backup, freeze a source snapshot or establish a change-capture window, and record row counts/checksums. Use a staging database or isolated import environment; do not use production credentials in local development.

## Ownership mapping

| M1 source data | Service destination | Mapping guidance |
|---|---|---|
| Grievances and current state | Grievance `Grievances` | Preserve grievance IDs where feasible so scalar references stay stable. Map citizen ID, ward/category/department IDs, anonymity, description, status, and UTC created/due times. Do not copy cross-service entities/navigation properties. |
| M1 photo path/metadata | Grievance `GrievanceAttachments` plus approved blob/object storage | Inventory paths and formats first. Copy and verify actual files through an approved storage process; write metadata/storage keys only after successful copy. Missing files must be reported, not silently mapped to successful attachments. |
| Feedback | Grievance `Feedback` | Preserve grievance/citizen linkage and rating/comment/time. Resolve duplicate feedback per grievance/citizen before import to satisfy the unique constraint. |
| Departments, categories, wards | Department corresponding tables | Preserve IDs where feasible; verify unique names, active state, valid department/category mapping, and valid 1-720 hour SLA policies. |
| Assignments/officer membership | Department assignment/membership tables | Preserve grievance IDs as scalar references. Validate officers against the retained Identity subject IDs and department membership. Record conflicting or orphaned references for review. |
| Status history and current SLA values | Status `StatusHistory`, `SlaTracking`, `EscalationHistory` | Preserve event ordering and UTC timestamps. Generate deterministic unique event IDs for imported rows and record an import provenance key so reruns are idempotent. Do not create triggers or cross-database foreign keys. |
| Users and roles | Existing M1 Identity store | No user import in Phase 2. A future Auth decision must choose migration or federation and keep user subject IDs stable across service references. |

## Execution and verification gates

1. Inventory source tables, custom SQL triggers, lookup values, row counts, identity ranges, time zones, photo storage, duplicate keys, and orphaned references. Document the source schema version and export snapshot.
2. Produce a reviewed mapping and transformation report. Validate statuses, IDs, strings/lengths, SLA bounds, and business rules without writing to destination.
3. Back up the three empty/target service databases and run import against a disposable copy. Use deterministic mappings, checkpoints, and an import ledger. Make each service import independently resumable; never use a distributed transaction across databases.
4. Compare per-entity source/target counts, key coverage, status histories, feedback uniqueness, category routing, SLA deadlines, and attachment checksums. Reconcile every rejected/transformed row with an owner.
5. Run representative citizen, officer, commissioner, feedback, routing, assignment, history, and SLA workflows against imported data. Compare results with M1 before changing traffic.
6. For cutover, agree on a write freeze or explicit delta-capture procedure, capture the final delta, verify it, and switch traffic behind a reversible feature/configuration gate. Keep M1 read-only and available for rollback through an agreed observation window.
7. Retire M1 data paths/triggers only after sign-off, restore testing, service owner acceptance, audit retention review, and rollback-window expiry. Keep backups under the organization's retention policy.

No import, production cutover, legacy trigger removal, or M1 database modification is part of Phase 2.
