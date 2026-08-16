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
  `MarketingJobsController` follows the identical pattern for jobs -
  `organizationId`/`userId` always come from `ICurrentUserService` (the
  validated JWT), never from the request body/query string, and a job
  belonging to another organization is likewise `404`.
- **Job failure messages are sanitized, never raw exceptions.**
  `MarketingJobWorker` catches every exception from content generation and
  stores/returns a fixed generic string
  ("Marketing content generation failed. Please try again.") - the real
  exception's type, message, and stack trace (which could include internal
  file paths or other implementation detail) never reach the database row
  or the API response. See [AI.md](AI.md)'s "Failure handling and retries".
- **Poster generation failure messages are sanitized too** (Phase 9) -
  same rule, a fixed generic string ("Poster generation failed. Please try
  again."), never the raw ImageSharp/decoder exception. See
  [AI.md](AI.md)'s "Poster Generator".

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
`MarketingJobsControllerTests.CrossOrganizationJobAccess_IsAlwaysRejected`
does the same for jobs: get/cancel/retry/list/create against Organization
B's property or job all `404` for Organization A, and B's job is
confirmed untouched afterward.
`PropertyImagesControllerTests.Enhance_CrossOrganization_IsRejected` does
the same for the Phase 8 enhance endpoint.

- **File upload validation:** every property photo upload is checked
  against its real magic bytes (not the client-claimed content type),
  size-limited, and count-limited server-side; storage paths are always
  server-generated, never derived from the client's filename. See
  [STORAGE.md](STORAGE.md).
- **Image enhancement failure messages are sanitized**, same rule as
  Marketing Job failures: `PropertyImageService` never lets a decoder
  exception's real message/stack trace reach the stored `EnhancementError`
  or the API response - always the fixed string "Image enhancement failed.
  Please try again." See [AI.md](AI.md)'s "Image Enhancement".

## Planned / not yet implemented

- Rate limiting, security headers (HSTS, CSP, etc.), audit logging — all
  designed into the phase plan but not yet coded.
