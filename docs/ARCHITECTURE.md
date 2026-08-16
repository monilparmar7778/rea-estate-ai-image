# Architecture

## Overview

RealEstateAI is a multi-tenant SaaS. A **tenant** is an `Organization`
(an agency/brokerage). Every piece of business data (properties, marketing
assets, credits, etc.) is scoped to an `OrganizationId`, and every query
must filter by it — this is the core security invariant of the system (see
[SECURITY.md](SECURITY.md)).

## Backend: Clean Architecture

```
RealEstateAI.Domain          Entities, enums, no dependencies on anything else.
RealEstateAI.Application     Use-case interfaces, DTOs, validators.
                              Depends only on Domain.
RealEstateAI.Infrastructure  EF Core, JWT, external providers.
                              Implements Application's interfaces.
RealEstateAI.Api             Controllers, middleware, DI composition root.
RealEstateAI.Tests           xUnit — unit + integration (WebApplicationFactory
                              against a real Postgres test database).
```

Dependency direction: `Api → Infrastructure → Application → Domain`. Domain
and Application never reference Infrastructure or Api.

### Why a real Postgres database in tests, not EF Core InMemory

`RealEstateAI.Tests/Integration/CustomWebApplicationFactory.cs` boots the
actual Api pipeline against a dedicated `realestateai_test` database rather
than an in-memory provider, so tests exercise real Npgsql behavior (unique
constraints, cascades, etc.) instead of an approximation that can hide bugs
the in-memory provider doesn't reproduce.

## Authentication

- Passwords hashed with BCrypt.
- JWT access tokens (short-lived, default 15 min) carry `sub` (user id),
  `orgId` (primary organization), and a `role` claim.
- Refresh tokens are opaque random values stored in the `RefreshTokens`
  table and **rotated on every use** — the old token is revoked and a new
  one issued, so a leaked/replayed refresh token is a single-use liability,
  not a standing one.
- `MapInboundClaims = false` is set on the JWT bearer handler so `sub` stays
  `sub` instead of being remapped to the legacy `ClaimTypes.NameIdentifier`
  URI by ASP.NET Core's default inbound claim mapping — this tripped up the
  initial implementation (see git history) and is worth knowing if `/me`
  or any `[Authorize]` endpoint starts 401ing unexpectedly after touching
  JWT config.

## Frontend: Angular standalone

- No `NgModule`s — standalone components, lazy-loaded routes.
- `AuthService` holds the session as a signal (`currentUser`); tokens live
  in `localStorage`.
- `authInterceptor` attaches the bearer token and transparently retries a
  request once after a silent refresh on 401.
- `authGuard` (functional `CanActivateFn`) protects authenticated routes.
- Tailwind CSS 3 (not v4) — chosen for stability with the current Angular
  PostCSS build pipeline.

## What's built vs. planned

See the status table in the root [README.md](../README.md). Only Phases
0–2 (repo scaffolding, foundation entities, authentication) are implemented
and verified as of this writing. Property management, image storage, the AI
content/image engines, marketing jobs, posters/carousel/brochure/reel
generation, credits, billing, admin, and analytics are designed into this
document's structure (see the `Domain`/`Application` layering above, which
is meant to hold them) but not yet coded — do not assume their existence.
