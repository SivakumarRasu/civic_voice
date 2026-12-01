# CivicVoice API contracts

## Conventions and availability

- The gateway is the client-facing entry point. Business endpoints are available under both `/api/...` and the compatible `/api/v1/...` paths.
- JSON request and response types are service-owned. `CivicVoice.Shared` contains integration/event contracts and shared infrastructure, not EF entities or DbContexts.
- API hosts expose `/health`; OpenAPI JSON is available at `/openapi/v1.json` in Development only.
- Validation errors use Problem Details. Automatic request validation returns 400, invalid business values return 422, missing resources return 404, forbidden access returns 403, duplicate/conflicting operations return 409, stale ETags return 412, and status changes without `If-Match` return 428.
- The MVC app retains ASP.NET Core Identity. It creates a 10-minute bearer token server-side in its typed API client's delegating handler; tokens are never returned to browser code. Do not send the MVC cookie to API hosts.
- JWTs use the configured issuer/audience/signing key and `sub` plus `role` claims. Commissioner, DepartmentOfficer, and Citizen role checks are applied per operation. Internal writes require the `X-Service-Key` service credential.
- Internal status writes, status escalation, assignment synchronization, and grievance-to-assignment lookups are not gateway routes. The API hosts authorize those endpoints with the service policy.

## Grievance Service (`:5002`)

| Method and path | Access | Contract |
|---|---|---|
| `POST /api/grievances` | Citizen | Create from `wardId`, `categoryId`, `description` (10-2000 chars), optional `isAnonymous`, and optional photograph metadata. Category routing and the 1-720 hour SLA policy come from Department Service. Returns 201, an ETag, and the created grievance. |
| `GET /api/grievances` | Commissioner; DepartmentOfficer scoped to a department | Paginated search. Supports `page` (1+), `pageSize` (1-100), `search`, `status`, `wardId`, `categoryId`, `departmentId`, and commissioner-only `citizenId`. Response includes items and total counts. |
| `GET /api/grievances/{id}` | Owning Citizen, assigned DepartmentOfficer, or Commissioner | Returns the grievance and attachment metadata. Anonymous citizen identity is masked from officers. |
| `GET /api/grievances/my` | Citizen | The authenticated citizen's paginated grievances; caller identity is enforced server-side. |
| `GET /api/grievances/department/{departmentId}` | Commissioner or member DepartmentOfficer | Department-scoped paginated search. |
| `PUT /api/grievances/{id}/status` | Assigned DepartmentOfficer or Commissioner | Validates the M1 transition graph, requires the current `If-Match` ETag, and returns a new ETag. |
| `POST /api/grievances/{id}/feedback` | Owning Citizen | Rating 1-5, optional comments up to 1000 chars; only resolved grievances and one feedback per citizen/grievance. |
| `GET /api/grievances/{id}/feedback` | Authorized grievance reader | Returns feedback; citizen identifiers are masked from officers for anonymous grievances. |

Photograph metadata accepts JPEG, PNG, or WebP up to 5 MB. Binary transfer/storage is not provided by this API yet; the submitted `storageKey` must refer to storage managed separately.

## Department Service (`:5003`)

| Method and path | Access | Contract |
|---|---|---|
| `GET /api/departments`, `GET /api/departments/{id}` | Public | Active department catalog. |
| `POST /api/departments` | Commissioner | Create a department. |
| `GET /api/categories`, `GET /api/wards` | Public | Active catalog and ward data. |
| `POST /api/categories`, `POST /api/wards` | Commissioner | Create catalog data; categories bind to a department and define a 1-720 hour default SLA. |
| `POST /api/departments/route` | Public | Validate category/ward and return the owning department ID and approved SLA hours. |
| `POST /api/departments/{id}/officers` | Commissioner | Register an officer's service-owned department membership. |
| `POST /api/assignments` | Commissioner or service | Create/reassign an assignment. A provided officer must be an active department member. Event IDs make outbox retries idempotent. |
| `GET /api/assignments/department/{id}` | Commissioner or member DepartmentOfficer | List department assignments. |
| `GET /api/departments/{id}/workload` | Commissioner or member DepartmentOfficer | Count current active assignments; final resolved/rejected status events retire those assignments. |

The service also has service-only assignment lookup and status synchronization endpoints. They are intentionally omitted from gateway routes.

## Status Service (`:5004`)

| Method and path | Access | Contract |
|---|---|---|
| `GET /api/status/{grievanceId}/history` | DepartmentOfficer or Commissioner | Ordered immutable status history. |
| `GET /api/sla/breaches` | Commissioner or service credential | Open, overdue grievances; optional `departmentId` filter. The service credential is used by the internal Durable SLA workflow. |
| `GET /api/sla/report` | Commissioner | Department-wise totals, open, breached, and resolved counts. |
| `POST /api/status/history` | Service credential only | Internal idempotent status-history/SLA projection update. Not routed by the gateway. |
| `POST /api/sla/escalate` | Commissioner or service credential | Escalate an active breached grievance. This write is not routed by the gateway. |

Status history and SLA records use grievance, category, and department IDs only. They do not have foreign keys into other service databases.

## Service integration and delivery

Grievance creation calls Department Service synchronously for routing. If that required lookup fails, creation fails rather than guessing a department. The grievance and corresponding outbox events are committed in the Grievance database. A hosted dispatcher delivers events over authenticated HTTP to Status and Department Services, stores attempt/error state, and retries with backoff. Status history deduplicates by event ID; Department assignment creation deduplicates by event ID, and terminal status synchronization idempotently closes active assignments.

This HTTP outbox is the Phase 2 transition mechanism, not the final broker architecture. Azure Service Bus consumers, dead-letter/replay operations, and cross-service observability remain future work; do not describe them as operational in this phase.
