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

## Application Security Hardening (Phase 26)

The three items previously listed here as "planned, not yet implemented"
are now real:

- **Rate limiting** (`Program.cs`, `Microsoft.AspNetCore.RateLimiting`,
  built into .NET 8 - no extra package). Two fixed-window policies,
  configured via `RateLimiting:*` (see `appsettings.json`), both
  partitioned per client IP: a generous global ceiling across the whole
  API (default 300 req/min - protects against a runaway client, not
  meant to be hit by real usage), and a much tighter one
  (`[EnableRateLimiting("auth")]` on `AuthController`, default 20
  req/min) specifically for the unauthenticated auth endpoints
  (register/login/refresh/logout) - the ones a credential-stuffing or
  registration-spam attempt would actually target. Exceeding a limit
  returns a real `429 Too Many Requests`, `QueueLimit = 0` (immediate
  rejection, never a delayed/queued response). Verified directly -
  `RateLimitingTests` constructs the identical limiter shape (same
  `PermitLimit`/`Window`/`QueueLimit`) and proves it permits exactly the
  configured count then rejects the next request, and that two different
  partition keys (client IPs) get independent budgets - done this way
  rather than through the full HTTP pipeline because Program.cs reads
  `RateLimiting:*` eagerly at startup (same timing constraint as
  `JwtSettings`), so exercising a deliberately tiny limit safely would
  need a process-global environment-variable override racing against
  every other test class sharing the same test process - a real risk to
  the rest of the suite's stability, not just an inconvenience.
- **Security headers** (`SecurityHeadersMiddleware`, registered
  unconditionally, early in the pipeline) - `X-Content-Type-Options:
  nosniff`, `X-Frame-Options: DENY`, `Referrer-Policy:
  strict-origin-when-cross-origin`, `Permissions-Policy` (denies
  geolocation/camera/microphone/payment), and a strict
  `Content-Security-Policy: default-src 'none'; frame-ancestors 'none'`
  - safe unconditionally because this API only ever serves JSON and (when
  `Storage:Provider=Local`) static image files, never HTML/JS/CSS of its
  own. `app.UseHsts()` is added for non-Development, non-Testing
  environments (skipped in dev - no real TLS cert; skipped for the
  integration test host - `TestServer` isn't a real HTTPS listener, so
  asserting on that header there would test ASP.NET Core's HSTS
  middleware, not this app). Verified by `SecurityHeadersTests` against
  both a 200 and a 401 response, proving the headers apply regardless of
  outcome.
- **Audit logging** (`AuditLog` entity + `IAdminService.ListAuditLogAsync`,
  `GET /api/admin/audit-log`) - every mutating admin action (suspend/
  unsuspend an organization or user, adjust credits, retry a marketing
  job) writes a real, attributed row: who (`ActorUserId`/`ActorEmail`,
  from `ICurrentUserService` - the same validated-JWT identity source
  used everywhere else in this codebase), what (`Action`), on what
  (`TargetType`/`TargetId`), and any relevant detail (e.g. a credit
  adjustment's delta and reason). Closes the identical gap docs/ADMIN.md
  used to flag. Insert-only, never updated or deleted - see
  [ADMIN.md](ADMIN.md) for the dashboard's "Audit Log" tab. Verified by
  `AuditLogTests`: each of the four mutating actions is asserted to
  produce a real row with the correct actor email and target, and the
  endpoint is confirmed admin-only (401/403) like the rest of Phase 20's
  surface.

## Planned / not yet implemented

- No malware/virus scanning on file uploads - see
  [STORAGE.md](STORAGE.md)'s "File/Media Security" section for what real
  mitigations *are* in place and why this specific gap is honestly
  documented rather than silently thin.
