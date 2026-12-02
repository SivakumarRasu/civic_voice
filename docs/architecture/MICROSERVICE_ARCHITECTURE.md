# CivicVoice Microservice Architecture

## Phase 2 scope and transition

The M1 MVC application, Domain, Application, Infrastructure, existing `CivicVoiceDb`, migrations, and Identity remain available as a transitional monolith. Phase 2 adds business APIs and separate SQL Server databases for Grievance, Department, and Status. Service APIs own their DbContexts, entities, migrations, and local relationships; no service shares M1 EF entities or another service's database.

M1 data has not been copied or modified. Keep M1 available until the non-destructive import/cutover gates in [the import plan](M1_DATA_IMPORT_PLAN.md) are met. M1 Identity remains the identity source; there is no separate Auth API. MVC issues short-lived JWTs for service APIs through an authenticated antiforgery-protected flow. Internal writes use a distinct service key.

## Runtime and data ownership

```mermaid
flowchart LR
    Citizen[Citizen / Officer / Commissioner]
    MVC[CivicVoice.MVC<br/>M1 UI + ASP.NET Identity]
    M1DB[(CivicVoiceDb<br/>M1 transitional)]
    Gateway[CivicVoice.ApiGateway<br/>Ocelot :5001]
    Grievance[CivicVoice.Grievance.API :5002]
    Department[CivicVoice.Department.API :5003]
    Status[CivicVoice.Status.API :5004]
    GrievanceDB[(CivicVoiceGrievanceDB)]
    DepartmentDB[(CivicVoiceDepartmentDB)]
    StatusDB[(CivicVoiceStatusDB)]
    Functions[CivicVoice.Functions :7071]
    MCP[CivicVoice.MCP :5006]
    Bus[(Azure Service Bus<br/>optional event transport)]

    Citizen --> MVC
    MVC --> M1DB
    Citizen --> Gateway
    Gateway --> Grievance
    Gateway --> Department
    Gateway --> Status
    Grievance --> GrievanceDB
    Department --> DepartmentDB
    Status --> StatusDB
    Grievance -->|synchronous route and SLA lookup| Department
    Grievance -.->|transactional outbox via authenticated HTTP| Status
    Grievance -.->|assignment and completion events via authenticated HTTP| Department
    Grievance -.->|optional outbox publisher| Bus
    Bus -.->|Department / Status consumers| Department
    Functions -->|scheduled SLA breach query and escalation| Status
    Bus -.->|future consumers| Functions
    MCP -.->|future approved tools| Gateway
```

Database ownership:

- **Grievance:** grievances, current state, photo metadata, feedback, and outbox.
- **Department:** departments, categories/SLA policies, wards, officer membership, assignments, and routing.
- **Status:** status history, SLA tracking projection, and escalation history.
- **M1:** legacy user/role store and original monolithic data until explicit migration.

## Service dependency diagram

```mermaid
flowchart TD
    Client[Browser / API client] --> MVC[CivicVoice.MVC]
    Client --> Gateway[CivicVoice.ApiGateway]
    MVC -->|Identity cookie + antiforgery-protected short JWT| Gateway
    Gateway --> Grievance[CivicVoice.Grievance.API]
    Gateway --> Department[CivicVoice.Department.API]
    Gateway --> Status[CivicVoice.Status.API]

    Grievance -->|route/SLA lookup| Department
    Grievance -->|outbox: status + assignment events| Department
    Grievance -->|outbox: history + SLA events| Status
    Grievance --> GrievanceDB[(Grievance DB)]
    Department --> DepartmentDB[(Department DB)]
    Status --> StatusDB[(Status DB)]

    MVC --> M1App[CivicVoice.Application]
    M1App --> M1Domain[CivicVoice.Domain]
    M1App --> M1Infra[CivicVoice.Infrastructure]
    M1Infra --> M1DB[(CivicVoiceDb)]

    Grievance --> Shared[CivicVoice.Shared: contracts, auth, hosting]
    Department --> Shared
    Status --> Shared
    Gateway --> Shared

    MCP[CivicVoice.MCP] -. future tools .-> Gateway
    Functions[CivicVoice.Functions] -->|scheduled SLA escalation| Status
    Functions -. future event consumers .-> Bus[(Azure Service Bus)]
```

The transactional outbox defaults to authenticated HTTP delivery and can be configured to publish to Azure Service Bus. Department and Status subscribe to their own topic subscriptions when broker configuration is provided. The optional local emulator is not started by the supported development launcher; see [the development guide](../DEVELOPMENT_GUIDE.md) for the supported workflow. Cloud dead-letter/replay operations, alerting, and production broker verification are outstanding. Only Grievance Service performs the synchronous routing lookup; no API accesses another service database.

## API and security boundary

The gateway exposes approved public routes under `/api/...` and compatible `/api/v1/...` paths. Internal service-only endpoints (status history writes, assignment synchronization/lookups, and SLA escalation) are omitted from gateway routes. API hosts also enforce JWT role checks or the `X-Service-Key` service policy; gateway routing is not the authorization boundary.

API contract paths, roles, validation and error semantics are maintained in [the API contract plan](API_CONTRACT_PLAN.md). JWT signing and service credentials are supplied through environment variables; never commit populated `.env` files.

## Database model

Each service has independent EF migrations and local foreign keys only. The detailed table diagram, constraints, consistency, and current outbox behavior are in [database ownership](DATABASE_OWNERSHIP.md). The M1 database remains untouched.

## Local ports and runtime state

| Component | Port | Phase 2 state |
|---|---:|---|
| MVC | 5000 (HTTP), 5007 (HTTPS profile) | M1 application and token bridge |
| API Gateway | 5001 | Ocelot public routes |
| Grievance API | 5002 | Business API, SQL database, migration and Development seed |
| Department API | 5003 | Business API, SQL database, migration and Development seed |
| Status API | 5004 | History/SLA API, SQL database, migration and Development seed |
| Auth API | 5005 | Not created; M1 Identity is retained |
| MCP | 5006 | Host shell; MCP protocol is not implemented |
| Azure Functions | 7071 | Timer-triggered Durable SLA escalation workflow; local Durable Task Scheduler required |

APIs and gateway expose `/health`; API OpenAPI is available at `/openapi/v1.json` only in Development. For local startup, SQL configuration, keys, and test commands, see [the development guide](../DEVELOPMENT_GUIDE.md).
