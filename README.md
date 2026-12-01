# CivicVoice — Municipal Grievance Redressal System (Milestone 1)

A complete, production-grade municipal grievance reporting and tracking web application built with **ASP.NET Core MVC 10**, **SQL Server Developer Edition**, **Entity Framework Core 10**, and **Clean Architecture**.

---

## 🏛️ Project Overview

Citizens can register municipal complaints regarding problems such as water leakage, damaged roads, garbage collection, streetlights, drainage, and sanitation.

- Every grievance belongs to a **Ward** and a **Category**.
- The **Category** automatically determines the responsible **Department** and assigns a binding **SLA deadline** (e.g., 24h, 48h, 72h).
- The system manages multi-stage status lifecycles (`Submitted` → `Assigned` → `InProgress` → `Resolved` / `Rejected`).
- All status transitions are immutably audited via a SQL Server database trigger (`trg_GrievanceStatusHistory`).
- Citizens can rate and submit feedback for resolved grievances with duplicate-prevention enforcement.

---

## 🏗️ Solution Structure

```
src/
├── CivicVoice.MVC/                         # Existing M1 MVC application and Identity sign-in
├── CivicVoice.ApiGateway/                  # Ocelot edge gateway
├── Services/
│   ├── CivicVoice.Grievance.API/           # Grievance, attachment metadata, feedback, current state
│   ├── CivicVoice.Department.API/          # Departments, categories, wards, routing, assignments
│   └── CivicVoice.Status.API/              # Status history, SLA, escalations
├── CivicVoice.Domain/                      # Existing M1 domain (MVC transition path)
├── CivicVoice.Application/                 # Existing M1 application layer
├── CivicVoice.Infrastructure/              # Existing M1 EF Core context and migrations
├── CivicVoice.Shared/                      # Shared API hosting/error middleware only
├── CivicVoice.Functions/                   # Durable Functions SLA escalation workflow
└── CivicVoice.MCP/                         # MCP host scaffold; protocol tools are not implemented yet
tests/
└── CivicVoice.Tests/                       # Existing M1 unit tests
docs/                                        # Architecture, ownership, contracts, ADRs, and setup
infrastructure/                              # Deployment/IaC decisions (service resources deferred)
postman/                                     # Phase 1 host health-check collection
CivicVoice.slnx
```

Phase 1 establishes service boundaries and runnable host scaffolding while the existing MVC continues to use the M1 application and database. Service-owned entities and DbContexts are intentionally not shared or copied; service persistence and business endpoints are follow-on work. See [docs/IMPLEMENTATION_PROGRESS.md](docs/IMPLEMENTATION_PROGRESS.md) for phase status and [docs/architecture/](docs/architecture/) for boundaries and decisions.

---

## 👥 User Roles & Academic Demonstration Credentials

| Role | Email | Password | Responsibilities |
|---|---|---|---|
| **Citizen** | `citizen@civicvoice.local` | `Password123!` | Report complaints, upload photos, track SLA status, submit ratings |
| **Roads Officer** | `roads_officer@civicvoice.local` | `Password123!` | Department 2 worklist, update status (`Assigned` → `InProgress` → `Resolved`) |
| **Water Officer** | `water_officer@civicvoice.local` | `Password123!` | Department 1 worklist, resolve water leakage complaints |
| **Commissioner** | `commissioner@civicvoice.local` | `Password123!` | City-wide SLA analytics, department performance report, CSV exports |

> 💡 **Quick Demo Feature:** The navigation bar and login page include **1-Click Evaluation Logins** for instant role switching without typing credentials.

---

## 🗄️ SQL Server Database Objects

The database `CivicVoiceDb` includes all required native SQL Server objects:

1. **`vw_DepartmentSlaReport` (SQL View):**
   Aggregates total, open, resolved, and SLA-breached grievances per department without double-counting.
2. **`usp_SearchGrievances` (Stored Procedure):**
   Full parameterized multi-field query for description, ward, category, department, and SLA breach status.
3. **`trg_GrievanceStatusHistory` (Audit Trigger):**
   AFTER UPDATE trigger on `Grievances` table that detects `Status` changes, captures timestamps (`SYSUTCDATETIME()`), multi-row updates, and avoids recursion via `TRIGGER_NESTLEVEL()`.

---

## ⚙️ How to Run the Application

### Prerequisites
- .NET 10 SDK
- SQL Server (Developer Edition or Express) running locally

For Linux and GitHub Codespaces setup, environment variables, SQL Server, and run instructions, see [docs/CODESPACES_SETUP.md](docs/CODESPACES_SETUP.md).

---

## 🧪 Verified M1 Requirements Checklist

- [x] **Compiling Solution (.NET 10, C# 13, SQL Server)**
- [x] **7 Core Domain Entities & Relationships Configured**
- [x] **Clean Architecture (Domain, Application, Infrastructure, Web, Tests)**
- [x] **EF Core 10 Migrations Applied to SQL Server (`CivicVoiceDb`)**
- [x] **SQL View `vw_DepartmentSlaReport` Created & Verified**
- [x] **Stored Procedure `usp_SearchGrievances` Created & Verified**
- [x] **Database Trigger `trg_GrievanceStatusHistory` Created & Verified**
- [x] **Grievance Registration with Department Routing & SLA Calculation**
- [x] **Photo Evidence Upload with 5MB & Extension Validation**
- [x] **Anonymous Grievance Masking**
- [x] **State Machine Lifecycle Validation (`Submitted` → `Assigned` → `InProgress` → `Resolved` / `Rejected`)**
- [x] **Citizen Satisfaction Feedback (1–5 Stars) with Unique Constraint**
- [x] **ASP.NET Core Identity Role-Based Access Control (Citizen, Officer, Commissioner)**
- [x] **Remote Validation (`/Validation/ValidateWard`)**
- [x] **Custom Validation Attribute (`[NotFutureDate]`) & `IValidatableObject`**
- [x] **Attribute Routing with Integer Constraint (`/complaint/{id:int}`)**
- [x] **Action Filter for Audit Logging (`AuditLoggingActionFilter`)**
- [x] **Live AJAX Search & Filtering with Debouncing (Phase 9)**
- [x] **CSV Export with Safe Escaping and Authorization (Phase 12)**
- [x] **21 Comprehensive xUnit Unit Tests (100% Passing)**
