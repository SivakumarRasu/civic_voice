# API Contract Plan

## Conventions

- Base path: `/api/v1`; the gateway is the client-facing entry point for service APIs.
- JSON request/response bodies use service-owned DTOs. `CivicVoice.Shared` is not a shared domain-model package.
- Use resource IDs in paths and scalar IDs for cross-service references.
- Use RFC 9457 `ProblemDetails` for errors. Validation errors are 400, missing resources 404, stale writes 409, and unexpected errors 500 with a trace ID. Do not return stack traces to clients.
- API hosts expose `/health`; OpenAPI JSON is available at `/openapi/v1.json` in Development only.
- Authentication/authorization policies must be decided and implemented before business routes are exposed outside local development.

## Planned public resources

| Owner | Contract | Notes |
|---|---|---|
| Grievance | `POST /api/v1/grievances`, `GET /api/v1/grievances/{grievanceId}`, `GET /api/v1/grievances` | List filters and pagination are defined with the endpoint implementation; responses include IDs for category, ward, department, and current state. |
| Grievance | `POST /api/v1/grievances/{grievanceId}/attachments`, `POST /api/v1/grievances/{grievanceId}/feedback` | Validate attachment constraints and resolved-state feedback rules in the owner service. |
| Department | `GET /api/v1/departments`, `GET /api/v1/categories`, `GET /api/v1/wards`, `GET /api/v1/categories/{categoryId}/routing` | Grievance submission uses the routing contract to resolve the department ID; routing data is owned by Department Service. |
| Department | `GET /api/v1/assignments`, `POST /api/v1/assignments` | Assignment mutations are authorized and persisted only by Department Service. |
| Status | `GET /api/v1/status/grievances/{grievanceId}`, `GET /api/v1/status/grievances/{grievanceId}/history` | Returns status history and SLA/escalation state maintained by Status Service. |

The Phase 1 YARP routes forward `/api/v1/grievances/{**catch-all}`, `/api/v1/departments/{**catch-all}`, and `/api/v1/status/{**catch-all}` to the corresponding local ports. The API projects currently implement only health and OpenAPI infrastructure, so the planned business routes return not-found until the next implementation phase.

## Integration events (planned)

Events are versioned, immutable integration contracts published via the transactional outbox. Initial candidates are `GrievanceSubmitted`, `GrievanceStateChanged`, `AssignmentChanged`, and `SlaBreached`. Each envelope includes `eventId`, `occurredAtUtc`, `schemaVersion`, and the owning aggregate ID. Payloads contain only the fields needed by consumers; consumers do not receive direct database access.

- Grievance Service publishes `GrievanceSubmitted` and `GrievanceStateChanged`.
- Department Service publishes `AssignmentChanged`.
- Status Service consumes relevant events and owns history, SLA, and escalation records; it may publish `SlaBreached`.
- Functions may consume approved events for asynchronous work such as notifications. Its triggers and consumers are not implemented in Phase 1.

## Authentication

There is no Auth API in this scaffold. M1 MVC keeps its existing ASP.NET Core Identity cookie flow. Before external access or API mutations, define an authenticated identity/token contract and authorization roles/scopes, migrate or federate existing users, and ensure the MVC sign-in flow remains compatible. The future policy must not expose the development/demo credentials documented for M1 to production.
