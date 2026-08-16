# Security

## Implemented

- **Password storage:** BCrypt (via `BCrypt.Net-Next`), never plaintext or
  reversible encryption.
- **JWT:** HMAC-SHA256, short-lived access tokens (15 min default),
  validated on issuer, audience, lifetime, and signing key.
- **Refresh token rotation:** every `/auth/refresh` call revokes the token
  used and issues a new one (`RefreshToken.RevokedAt` +
  `ReplacedByToken`), so a stolen-but-unused refresh token becomes
  worthless the moment the legitimate client (or the attacker) uses it
  first — the other party's subsequent attempt is rejected.
- **No secrets committed:** `appsettings.Development.json` holds a
  clearly-labeled dev-only JWT secret and a local-only DB password; anything
  resembling a production secret must come from environment variables /
  a secrets manager, per `.env.example`. `.gitignore` excludes `.env`.
- **CORS:** locked to configured origins (`Cors:AllowedOrigins`), not `*`.
- **Structured error responses:** unhandled exceptions never leak stack
  traces to the client (`ExceptionHandlingMiddleware`).

## Verified by tests

`RealEstateAI.Tests/Integration/AuthControllerTests.cs` asserts, against a
real database:
- Duplicate registration is rejected (409).
- Wrong password is rejected (401).
- `/auth/me` requires a valid bearer token (401 without one).
- A used refresh token cannot be replayed (401 on second use).
- Logout revokes the refresh token (401 on refresh after logout).

## Planned / not yet implemented

- **Organization isolation on business data:** once `Property` and other
  tenant-scoped entities exist, every query touching them MUST filter by
  the caller's `OrganizationId` (from the JWT `orgId` claim via
  `ICurrentUserService`). This is the most important security property of
  the whole system once Phase 3 begins, and needs an explicit
  cross-organization-access test (Org A must never read/write Org B's
  data) before it ships.
- Rate limiting, security headers (HSTS, CSP, etc.), file upload validation
  (MIME/signature/size), audit logging — all designed into the phase plan
  but not yet coded.
