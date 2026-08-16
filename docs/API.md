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

### Properties (`/api/properties`)

All routes require a Bearer JWT and are scoped to the caller's organization
(from the `orgId` claim) — a property belonging to another organization is
indistinguishable from one that doesn't exist (`404`), never a `403`. See
[SECURITY.md](SECURITY.md).

| Method | Path | Description |
|---|---|---|
| GET | `/properties?page=&pageSize=` | Paginated list (`PagedResult<PropertySummary>`), newest first. `pageSize` clamped to 1–100. |
| GET | `/properties/{id}` | Full property detail, including amenities. |
| POST | `/properties` | Create. Auto-generates a unique slug from title+city. |
| PUT | `/properties/{id}` | Full update (replace). |
| DELETE | `/properties/{id}` | Delete (cascades to its amenities/images). |

Enums (`propertyType`, `transactionType`, `areaUnit`, `furnishing`,
`status`) are serialized as their string names (e.g. `"Apartment"`), not
raw integers — see `Program.cs`'s `JsonStringEnumConverter` registration.

### Property Images (`/api/properties/{propertyId}/images`)

Same auth/org-scoping rules as Properties. See [STORAGE.md](STORAGE.md) for
validation rules (file type, size, count limits).

| Method | Path | Description |
|---|---|---|
| POST | `/properties/{propertyId}/images` | Upload one photo (`multipart/form-data`, field name `file`). First upload becomes the cover automatically. |
| DELETE | `/properties/{propertyId}/images/{imageId}` | Delete a photo. If it was the cover, the next photo by display order is promoted. |
| PUT | `/properties/{propertyId}/images/{imageId}/cover` | Set this photo as the cover (unsets any other). |
| PUT | `/properties/{propertyId}/images/reorder` | Body: JSON array of every image ID for the property, in the desired order. |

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

`/api/properties/{id}/marketing/generate` (+ SignalR `MarketingJobHub` for
progress), public `/property/{slug}`, admin routes, billing/credits routes.
See the product spec's Phase 5+ for the full intended surface.
