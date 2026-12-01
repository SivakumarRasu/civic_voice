# CivicVoice Phase 1 Architecture

## Scope and transition

Phase 1 creates the solution and service-host boundaries; it does not migrate M1 workflows or data. The MVC app continues to use the existing Domain, Application, Infrastructure, `CivicVoiceDb`, migrations, and Identity setup so the M1 user experience remains available. The new API services currently expose host infrastructure only: `/health` and a development-only OpenAPI document. Domain routes and persistence are planned, not implemented.

`CivicVoice.Shared` contains only reusable API hosting infrastructure (JSON console logging setup, health/OpenAPI registration, and the shared exception handler). Domain entities, persistence models, repositories, DbContexts, and service DTOs belong to their owning service.

## Runtime and ownership diagram

```mermaid
flowchart LR
    Citizen[Citizen / Officer / Commissioner]
    MVC[CivicVoice.MVC<br/>M1 presentation + Identity]
    LegacyDB[(CivicVoiceDb<br/>M1 transitional database)]
    Gateway[CivicVoice.ApiGateway<br/>YARP]
    Grievance[CivicVoice.Grievance.API]
    Department[CivicVoice.Department.API]
    Status[CivicVoice.Status.API]
    GrievanceDB[(Grievance database)]
    DepartmentDB[(Department database)]
    StatusDB[(Status database)]
    Bus[(Azure Service Bus<br/>planned domain events)]
    Functions[CivicVoice.Functions]
    MCP[CivicVoice.MCP<br/>host shell)]

    Citizen --> MVC
    MVC --> LegacyDB
    Citizen --> Gateway
    Gateway --> Grievance
    Gateway --> Department
    Gateway --> Status
    Grievance --> GrievanceDB
    Department --> DepartmentDB
    Status --> StatusDB
    Grievance -->|routing lookup by ID| Department
    Grievance -.->|outbox events, planned| Bus
    Department -.->|outbox events, planned| Bus
    Bus -.->|consume, planned| Status
    Bus -.->|consume, planned| Functions
    MCP -.->|tools call approved APIs, planned| Gateway
```

The database nodes and event flow are the target architecture, not resources provisioned by this phase. During the transition, the M1 database remains the only database in active use. The gateway's development routes are configured, but downstream business routes are not implemented yet.

## Service dependency diagram

```mermaid
flowchart TD
    Client[Browser / external API client] --> MVC[CivicVoice.MVC]
    Client --> Gateway[CivicVoice.ApiGateway]
    Gateway --> Grievance[CivicVoice.Grievance.API]
    Gateway --> Department[CivicVoice.Department.API]
    Gateway --> Status[CivicVoice.Status.API]
    Grievance --> Department
    Grievance -. publishes events .-> Bus[(Azure Service Bus)]
    Department -. publishes events .-> Bus
    Bus -. consumed by .-> Status
    Bus -. consumed by .-> Functions[CivicVoice.Functions]
    MCP[CivicVoice.MCP] -. future tool calls .-> Gateway

    MVC --> M1App[CivicVoice.Application]
    M1App --> M1Domain[CivicVoice.Domain]
    M1App --> M1Infra[CivicVoice.Infrastructure]
    MVC --> M1Infra
    M1Infra --> M1DB[(CivicVoiceDb)]

    Grievance --> Shared[CivicVoice.Shared: hosting only]
    Department --> Shared
    Status --> Shared
    Gateway --> Shared
    MCP --> Shared
```

Only the Grievance service performs a synchronous service-to-service lookup (Department routing data) in the initial contract plan. Other cross-service updates use events. No service references another service's project or database. The legacy MVC references are transitional and will be removed only after feature parity and data migration are verified.

## Local ports

| Component | Port | Phase 1 state |
|---|---:|---|
| MVC | 5000 (HTTP), 5007 (HTTPS profile) | M1 application |
| API Gateway | 5001 | YARP routes configured |
| Grievance API | 5002 | Host scaffold |
| Department API | 5003 | Host scaffold |
| Status API | 5004 | Host scaffold |
| Auth API | 5005 | Not created; M1 Identity remains in MVC |
| MCP | 5006 | Host shell; MCP protocol not implemented |
| Azure Functions | 7071 | Isolated-worker health trigger scaffold |

The APIs and gateway use `/health`. API hosts expose `/openapi/v1.json` only in Development. Production gateway destination hosts are configuration defaults and should be overridden for the deployment environment.
