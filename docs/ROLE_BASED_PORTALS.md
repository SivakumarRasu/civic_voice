# CivicVoice Role-Based Portals

## Routes

| Page | Route | Access |
|---|---|---|
| Shared login | `/Account/Login` | Anonymous |
| Shared registration | `/Account/Register` | Anonymous; registration creates Citizens only |
| Citizen dashboard | `/citizen`, `/citizen/dashboard` | Citizen |
| Report a grievance | `/citizen/report` | Citizen |
| My cases | `/citizen/cases` | Citizen; owner-scoped |
| Commissioner dashboard | `/commissioner`, `/commissioner/dashboard` | Commissioner |
| All cases | `/commissioner/cases` | Commissioner |
| SLA analytics | `/commissioner/sla` | Commissioner |
| Officer dashboard | `/officer`, `/officer/dashboard` | DepartmentOfficer or Commissioner |
| Department cases | `/officer/cases` | DepartmentOfficer or Commissioner; officers are assignment-scoped |
| Case inspection | `/complaint/{id}` | Citizen owner, assigned officer, or Commissioner |
| Attachment retrieval | `/complaint/{id}/attachments/{attachmentId}` | Same case-level authorization |
| Account profile | `/Account/Profile` | Authenticated user |

`/service/{id}` remains as a compatibility route and redirects to the case inspection page when service integration is enabled.

## Role permissions

| Role | Dashboard and cases | Case inspection | State changes |
|---|---|---|---|
| Citizen | Own grievance dashboard and list | Own grievances only | Submit grievances and feedback through existing workflows |
| DepartmentOfficer | Assigned department dashboard and cases | Cases assigned to the officer | Existing authorized status transitions only |
| Commissioner | City-wide dashboard, cases, and SLA analytics | City-wide cases | Existing authorized status transitions |

Authorization is enforced by MVC policies and by the underlying service APIs. Registration does not accept a role field. Anonymous-case privacy remains enforced by the grievance service and MVC presentation. Department query parameters are checked against the officer's server-side assignments before a case list is built.

## Data sources and extensions

With `ServiceApiIntegration:Enabled=true`, grievance creation and reads use the Grievance API via the configured API Gateway. Department/category/ward data, status history, SLA metrics, and attachment bytes are retrieved through their respective existing APIs. Identity and account profile data remain in the MVC Identity database. The legacy MVC data path remains available when integration is disabled.

Backward-compatible service additions support grievance list filtering/pagination, SLA analytics, and authorized attachment reads. Attachment bytes are proxied through MVC after the Grievance API checks access to the parent grievance; storage keys and blob credentials are not sent to browsers. Status changes continue to use the existing optimistic-concurrency `If-Match` contract.

## Files and preserved functionality

The implementation adds role-specific dashboard/profile presentation, a shared authentication layout, shared portal navigation, grievance filters and pagination, an attachment preview partial, and responsive CSS/JavaScript. Existing Identity login/logout/password workflows, grievance creation, feedback, status transitions, service architecture, and standalone mode are retained.

No new frontend framework or package dependency was introduced. The officer case list reuses assignment checks and the service API's department restrictions; officers cannot choose an unassigned department. The account page is shared across the authenticated roles rather than duplicated.

## Validation

- `dotnet test tests/CivicVoice.Tests/CivicVoice.Tests.csproj --no-restore --verbosity minimal` — passed, 31 tests.
- `dotnet test tests/CivicVoice.Service.Tests/CivicVoice.Service.Tests.csproj --no-restore --verbosity minimal` — passed, 27 tests.
- `dotnet build src/CivicVoice.ApiGateway/CivicVoice.ApiGateway.csproj --verbosity minimal` — passed.
- `dotnet build CivicVoice.slnx --no-restore --verbosity minimal` — passed, 0 errors.
- Package restore/build output reports existing NuGet advisories for `System.Security.Cryptography.Pkcs` 9.0.4 and `System.Security.Cryptography.Xml` 9.0.0; these unrelated dependencies were not changed.

The MVC and service test projects compile the changed MVC and service API projects. The public home and login pages were smoke-tested in the browser after the MVC restart; role-authenticated workflows and mobile viewport layouts were not browser-tested. The supplied startup script and its environment configuration were left unchanged.

## Startup troubleshooting

The provided MVC log showed startup terminating during MVC endpoint discovery because the `Create` GET and POST actions mixed conventional `[HttpGet]`/`[HttpPost]` attributes with explicit `/citizen/report` routes. Both actions now use explicit attribute routes for `/Grievances/Create` and `/citizen/report`. The login page was also missing jQuery before the validation scripts; `_ValidationScriptsPartial` now loads it first. After rebuilding, MVC started on port 5000 and the login page returned successfully in the browser.

## Limitations

- In standalone mode, authoritative Status API history and SLA analytics are unavailable; the analytics page identifies that data as unavailable instead of inventing it.
- The Officer cases path retrieves the relevant assigned department cases before applying some list-level filters and paging in MVC. This is correct for authorization but can be further optimized with server-side assignment-aware paging.
- SLA aggregates and escalations depend on records emitted to the Status API; existing legacy grievances without status tracking cannot contribute historical SLA metrics.
- Assignment/reassignment controls are not added where the current MVC workflow does not provide an existing authorized operation.
- Live integration, responsive browser checks, and startup-script execution require the local dependencies and app services to be running; these were not started as part of this verification.
