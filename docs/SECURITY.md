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

- **Organization isolation:** every `Property` query filters by the
  caller's `OrganizationId` (from the JWT `orgId` claim via
  `ICurrentUserService`) at a single choke point
  (`PropertyService.FindOwnedAsync`). A property belonging to another
  organization returns `404`, identical to a nonexistent one - it is never
  distinguishable, and never a `403` that would confirm the ID's existence.

## Verified by tests

`RealEstateAI.Tests/Integration/AuthControllerTests.cs` asserts, against a
real database:
- Duplicate registration is rejected (409).
- Wrong password is rejected (401).
- `/auth/me` requires a valid bearer token (401 without one).
- A used refresh token cannot be replayed (401 on second use).
- Logout revokes the refresh token (401 on refresh after logout).

`RealEstateAI.Tests/Integration/PropertiesControllerTests.cs` includes the
critical multi-tenancy test named in the product spec:
`CrossOrganizationAccess_IsAlwaysRejected` creates a property under
Organization B, then asserts Organization A gets `404` on `GET`, `PUT`, and
`DELETE` against it, and that B's property is left untouched afterward.

- **File upload validation:** every property photo upload is checked
  against its real magic bytes (not the client-claimed content type),
  size-limited, and count-limited server-side; storage paths are always
  server-generated, never derived from the client's filename. See
  [STORAGE.md](STORAGE.md).

## Planned / not yet implemented

- Rate limiting, security headers (HSTS, CSP, etc.), audit logging — all
  designed into the phase plan but not yet coded.
