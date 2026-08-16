# API

Base URL (dev): `http://localhost:5299/api`. Interactive docs at
`/swagger` when running in the `Development` environment.

## Implemented endpoints

### Auth (`/api/auth`)

| Method | Path | Auth | Description |
|---|---|---|---|
| POST | `/auth/register` | none | Creates a `User` + `Organization` (role `AgencyOwner`) + membership. Returns tokens. |
| POST | `/auth/login` | none | Returns access + refresh tokens. |
| POST | `/auth/refresh` | none (body: `refreshToken`) | Rotates the refresh token; old one is revoked. |
| POST | `/auth/logout` | none (body: `refreshToken`) | Revokes the refresh token. |
| GET | `/auth/me` | Bearer JWT | Returns the current user + their organization memberships. |

### System

| Method | Path | Description |
|---|---|---|
| GET | `/health` | Liveness check, no auth. |

## Error shape

Validation failures (FluentValidation via `[ApiController]`'s automatic
model validation, or the `ValidationException` caught by
`ExceptionHandlingMiddleware`) return `400` with an RFC 9110 problem-details
body. Business-rule failures (e.g. duplicate email) return a plain
`{ "error": "..." }` body with the appropriate status code (`409`, `401`,
`404`). Unhandled exceptions are caught and logged server-side and return a
generic `500 { "error": "An unexpected error occurred." }` — never a raw
stack trace.

## Planned endpoints (not yet implemented)

`/api/properties` (CRUD), `/api/properties/{id}/images`,
`/api/properties/{id}/marketing/generate` (+ SignalR `MarketingJobHub` for
progress), public `/property/{slug}`, admin routes, billing/credits routes.
See the product spec's Phase 3+ for the full intended surface.
