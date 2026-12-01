# Phase 2 requirements traceability

| Requirement | Implementation | Verification |
|---|---|---|
| Independent service-owned databases and EF contexts | `GrievanceDbContext`, `DepartmentDbContext`, `StatusDbContext`; independent migrations and connection strings | Initial migrations applied separately to local SQL Server databases; `dotnet build CivicVoice.slnx` |
| Grievance create, read, citizen/department list, search, filtering, pagination | `GrievancesController`, `GrievanceService`, list and response DTOs | `GrievanceServiceTests.SearchAsync_AppliesStatusFilterAndPagination`; create and invalid-input service tests |
| Photograph metadata and M1-compatible validation | Grievance request/attachment records; JPEG/PNG/WebP metadata, 5 MB cap | API request validation and `GrievanceService.CreateAsync` validation; binary storage is external/out of scope |
| Department routing and SLA calculation | `DepartmentService.RouteAsync`; Grievance `CreateAsync` calls routing client and stores deadline | `RouteAsync_UsesCategoryDepartmentAndSlaPolicy`; `CreateAsync_RoutesCategoryAndCalculatesSla` |
| Status transitions, concurrency, and history | M1 transition graph, rowversion/ETag, Grievance transactional outbox, Status event consumer | Transition theory cases, stale-version test, idempotent status-event test; SQL rowversion migration |
| Feedback ownership, resolved-only eligibility, uniqueness | Grievance service checks; unique grievance/citizen index | `SubmitFeedback_RequiresResolvedOwnedGrievanceAndPreventsDuplicates`; ownership rejection test |
| Department/ward/category management and assignment | Department controllers/service and local EF relationships | Routing and assignment membership/idempotency service tests |
| Workload updates when grievances close | Terminal status event closes Department active assignment | `CompleteAssignmentsAsync_OnlyClosesFinalStatuses` theory |
| Status/SLA tracking and escalation | Status service history, projection, breach/report/escalation APIs | `StatusEvents_AreIdempotentAndUpdateSlaProjection`; invalid deadline and escalation tests |
| Internal writes protected | Service-key authentication policy; gateway omits internal history, escalation, assignment synchronization routes | Build + API policy configuration review; live authorization endpoint tests are a remaining validation item |
| Development data and SQL configuration | Development-only seeds; per-service `ConnectionStrings__*` values | Seed behavior exercised in tests; database migrations applied locally |
| Preserve M1 data and avoid cross-database triggers | New service schemas only; import plan and ownership docs | No M1 migration/import executed; target SQL Server databases applied independently |

Service test source is [CivicVoice.Service.Tests](../../tests/CivicVoice.Service.Tests). Phase 2 is complete only after the final full-suite results are recorded in [implementation progress](../IMPLEMENTATION_PROGRESS.md).
