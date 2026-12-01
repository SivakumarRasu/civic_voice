# ADR-002: Retain M1 Identity in MVC during service extraction

- **Status:** Accepted for incremental migration; revisit before production deployment or user-store migration
- **Date:** 2026-12-01

## Context

M1 uses ASP.NET Core Identity with MVC cookie authentication. Extracting users and roles into a new service without a compatible token/cookie, role-authorization, and data-migration plan could break sign-in or create two competing identity stores.

## Decision

Do not create a separate Auth API or Auth database while MVC Identity remains the user and role source of truth. Keep the authenticated MVC cookie flow and mint a 10-minute JWT server-side in a delegating handler for typed service-API requests; never return the service token to browser code. APIs validate its issuer, audience, signature, lifetime, subject, and role claims. Internal service writes use a distinct `X-Service-Key` scheme. The signing key and service key are environment-provided and must each be at least 32 bytes. This is a transition boundary, not a claim that symmetric-key deployment is production-ready.

## Consequences

- Existing M1 login and role-protected screens remain the login experience.
- User and role records remain in the legacy M1 database until an explicit auth migration or federation decision.
- Citizen ownership, officer department/assignment membership, and commissioner access are checked in service APIs. Gateway routes omit internal-only status writes and assignment synchronization.
- MVC has a feature-gated typed client for service-backed catalog lookup and grievance create/read; M1-backed routes remain the default until the service APIs are enabled and available.
- Production still requires managed key rotation/storage, issuer/audience deployment configuration, rate limiting, audit policy, token revocation strategy, hardened M1 password policy, and a migration/federation plan. Do not expose development/demo credentials.
