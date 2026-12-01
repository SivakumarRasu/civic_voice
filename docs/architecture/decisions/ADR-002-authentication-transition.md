# ADR-002: Retain M1 Identity in MVC for Phase 1

- **Status:** Accepted for Phase 1; revisit before exposing service APIs
- **Date:** 2026-12-01

## Context

M1 uses ASP.NET Core Identity with MVC cookie authentication. Extracting users and roles into a new service without a compatible token/cookie, role-authorization, and data-migration plan could break sign-in or create two competing identity stores.

## Decision

Do not create an Auth API in Phase 1. Keep the existing Identity store and cookie flow in MVC as the sole M1 identity source of truth. This is a migration decision, not a claim that the current demo password policy is production-ready. Service hosts currently have no business endpoints; before they accept protected traffic, define token validation, role/scope mapping, secret/key management, user migration or federation, and the MVC compatibility path.

## Consequences

- Existing M1 login and role-protected screens are unchanged.
- User and role records remain in the legacy M1 database until an explicit auth migration.
- Gateway/API authorization is not considered complete for production. Business routes must not be exposed until the agreed auth policy is implemented and tested.
