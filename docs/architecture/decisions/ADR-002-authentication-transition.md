# ADR-002: Retain M1 Identity in MVC during service extraction

- **Status:** Accepted for Phase 2; revisit before production deployment or user-store migration
- **Date:** 2026-12-01

## Context

M1 uses ASP.NET Core Identity with MVC cookie authentication. Extracting users and roles into a new service without a compatible token/cookie, role-authorization, and data-migration plan could break sign-in or create two competing identity stores.

## Decision

Do not create a separate Auth API or Auth database in Phase 2. Keep the existing Identity store and cookie flow in MVC as the identity source of truth. The authenticated MVC app issues a 15-minute JWT from an antiforgery-protected endpoint; APIs validate its issuer, audience, signature, lifetime, subject, and role claims. Internal service writes use a distinct `X-Service-Key` scheme. The signing key and service key are environment-provided and must each be at least 32 bytes. This is a transition boundary, not a claim that M1's demo password policy or symmetric-key deployment is production-ready.

## Consequences

- Existing M1 login and role-protected screens remain the login experience.
- User and role records remain in the legacy M1 database until an explicit auth migration or federation decision.
- Citizen ownership, officer department/assignment membership, and commissioner access are checked in service APIs. Gateway routes omit internal-only status writes and assignment synchronization.
- Production still requires managed key rotation/storage, issuer/audience deployment configuration, rate limiting, audit policy, token revocation strategy, hardened M1 password policy, and a migration/federation plan. Do not expose development/demo credentials.
