# Database

PostgreSQL via EF Core Code-First migrations
(`backend/RealEstateAI.Infrastructure/Persistence/Migrations`).

## Current schema

| Table | Purpose | Key columns |
|---|---|---|
| `Organizations` | Tenant workspace (agency) | `Id`, `Name`, `Slug` (unique), `IsSuspended` (Phase 20 - default `false`, blocks every member's login while `true` - see ADMIN.md) |
| `Users` | Login identity | `Id`, `Email` (unique), `PasswordHash`, `IsPlatformAdmin` (Phase 20 - default `false`, re-derived from `PLATFORM_ADMIN_EMAILS` on every login/register/refresh, never settable via any public API - see ADMIN.md) |
| `OrganizationMembers` | User↔Organization join with role | `OrganizationId`, `UserId` (unique together), `Role` |
| `RefreshTokens` | Rotatable JWT refresh tokens | `Token` (unique), `UserId`, `ExpiresAt`, `RevokedAt`, `ReplacedByToken` |
| `Properties` | A listing | `OrganizationId` (indexed), `Slug` (unique), `Status` (indexed), `CreatedAt` (indexed), `IsPublished` (Phase 18 - default `false`, gates the public `/property/{slug}` page - see PUBLIC_PAGES.md) |
| `PropertyAmenities` | Free-text amenities per property | `PropertyId` (indexed), `Name` |
| `PropertyImages` | Uploaded photos + their enhanced variant (Phase 8) | `PropertyId` (indexed), `StorageKey`, `OriginalUrl`, `IsCover`, `ProcessedStorageKey`, `EnhancementStatus`, `EnhancementError` |
| `MarketingAssets` | One generated content asset (asset type + language) | `PropertyId`, `OrganizationId` (both indexed), `AssetType`, `Language`, `Status`, `TextContent` (AI text types) or `FileUrl` (a single rendered file - Phase 9's `Poster` image, Phase 11's `Brochure` PDF, or Phase 12's `ReelVideo` MP4) or child `ContentItem` rows whose `Content` is a file URL (Phase 10's `CarouselImages` - multiple slide images; same `ContentItem` table Carousel/ContentCalendar already use for text). `FileStorageKey` (Phase 19 - the real storage key behind `FileUrl`, used by the download endpoint, never serialized in any API response - see DOWNLOADS.md). Unique-ish per `(PropertyId, AssetType, Language)` — see below. |
| `ContentItems` | Line items of a structured `MarketingAsset` (carousel slides / calendar days) | `MarketingAssetId` (indexed), `SequenceNumber`, `Label`, `Content`, `StorageKey` (Phase 19 - a CarouselImages slide's real storage key, same rule as `MarketingAssets.FileStorageKey`) |
| `AiGenerations` | Audit/cost-tracking row per AI call, success or failure | `OrganizationId`, `PropertyId` (both indexed), `Provider`, `Model`, `Operation`, `Status`, `DurationMs`, `EstimatedCost` |
| `MarketingJobs` | One "Market This Property" background run | `OrganizationId`+`PropertyId` (composite index), `OrganizationId`+`Status` (composite index), `CreatedAt` (indexed), `Status`, `CurrentStep`, `ProgressPercentage`, `RetryCount`, `ForceRegenerate` (Phase 13 - default `false`, see AI.md's "Unified Marketing Kit") |
| `CreditAccounts` | One organization's spendable credit balance (Phase 14) | `OrganizationId` (unique index - exactly one account per org), `Balance` |
| `CreditTransactions` | Auditable credit ledger entry - every balance change, ever (Phase 14); also the usage-metering record (Phase 15) | `OrganizationId` (indexed), `Type`, `Amount`, `BalanceAfter`, `ReservationKey`+`ReservationStatus` (a Usage row's reserve/consume/refund lifecycle), `Provider`/`Model`/`DurationMs`/`ErrorMessage` (set when a reservation is finalized - see BILLING.md), `(OrganizationId, ReservationKey)` unique where `ReservationKey IS NOT NULL` |
| `Payments` | One credit-purchase attempt, order creation through verification/webhook to an optional refund (Phase 16) | `OrganizationId` (indexed), `Provider` (Mock/Razorpay), `OrderId` (unique), `ProviderPaymentId`, `Status` (Created/Paid/Failed/Refunded), `CreditAmount`, `AmountInRupees`, `CreditTransactionId` (links to the CreditTransaction that granted the credits) - see BILLING.md |
| `Plans` | A configurable subscription tier (Phase 17) - seeded with 4 rows (Free/Starter/Professional/Agency), not final prices | `Slug` (unique), `Name`, `PriceRupeesPerMonth`, `CreditsPerMonth`, `MaxProperties` (`-1` = unlimited), `IsActive`, `DisplayOrder` - see BILLING.md |
| `Subscriptions` | One organization's current plan (Phase 17) - exactly one row per org | `OrganizationId` (unique), `PlanId` (FK, `Restrict` delete), `Status` (Active/Cancelled/Expired), `StartedAt`, `CurrentPeriodEnd`, `CancelledAt` - see BILLING.md |
| `AnalyticsEvents` | Insert-only trackable event (Phase 21) - PropertyView/Download/Share, never read back individually, only aggregated | `OrganizationId` (indexed with `EventType`+`CreatedAt`, and again alone with `EventType`+`CreatedAt` for admin's global queries), `PropertyId` (indexed, no FK - same "survive the property's deletion" reasoning as `AiGenerations`), `EventType`, `CreatedAt` - see ANALYTICS.md |
| `AuditLogs` | Insert-only, real, attributed record of every mutating admin action (Phase 26) - who/what/on what/when | `ActorUserId` (indexed, no FK - same denormalized reasoning as `AiGenerations`), `ActorEmail`, `Action`, `TargetType`+`TargetId` (indexed together), `Detail`, `CreatedAt` (indexed) - see SECURITY.md |

All primary keys are `uuid` (GUID), generated client-side
(`Guid.NewGuid()` in `BaseEntity`). `AuditableEntity` adds `CreatedAt` /
`UpdatedAt` (UTC), with `UpdatedAt` auto-refreshed by
`ApplicationDbContext.SaveChangesAsync` on any modified entity.

`ApplicationDbContext.OnModelCreating` explicitly sets `ValueGenerated.Never`
on every entity's `Id` property. Without this, EF Core's default convention
for Guid keys is `ValueGeneratedOnAdd`, which misreads a *new* child entity
added to an already-tracked parent's collection (e.g. adding an amenity to a
loaded `Property`) as an existing row being modified instead of inserted -
producing a 0-row `UPDATE` and a `DbUpdateConcurrencyException`. This was
caught by `PropertiesControllerTests.Update_ThenGet_ReflectsChanges` during
development; worth knowing before adding another entity with a child
collection.

`MarketingAssets` has a non-unique composite index on
`(PropertyId, AssetType, Language)` (not a unique constraint) — uniqueness
per combination is enforced at the application layer instead
(`PropertyMarketingContentService.FindOrCreateAssetAsync` upserts rather
than inserts), so a duplicate could only arise from a bug bypassing that
service, not from concurrent requests hitting a missing DB constraint
silently.

`AiGenerations` deliberately has no foreign key to `Property` or
`MarketingAsset` (only a plain `Guid` column) - it's an audit trail that
should survive deletion of the property/asset it was about, so historical
cost/usage data isn't silently lost when a property is deleted.

`MarketingJobs.CreatedByUserId` is similarly a bare `Guid` with no FK to
`Users` - job history should survive the creating user being removed
later. `PropertyId`/`OrganizationId` on it, unlike `AiGenerations`, ARE
real cascading FKs (matching `MarketingAssets`' pattern) - a job with no
property left to market has no reason to be kept around.

`PropertyImages.EnhancementStatus` (Phase 8) explicitly defaults to
`'Queued'` at the database level (`HasDefaultValue` in
`PropertyImageConfiguration`, not left to migration-generator convention) -
without an explicit default, EF Core's migration generator backfills a new
`NOT NULL` string-converted enum column with an empty string, which isn't
a parseable `ImageEnhancementStatus` member and would throw the first time
an existing row was read back. Caught before ever reaching a shared
database, not in production - worth knowing before adding another
`NOT NULL` enum column to an existing table.

No new/unique constraint enforces "at most one active job per property" at
the database level - that's an application-layer invariant
(`MarketingJobService.CreateJobAsync` checks for an existing
`Queued`/`Processing` job before creating a new one; see
[AI.md](AI.md)'s "Duplicate job behavior"), not a DB constraint, since
"active" depends on `Status`, which a unique index can't conditionally
filter on portably.

## Custom SQL function mapping

`ApplicationDbContext.OnModelCreating` registers one user-defined EF Core
function mapping: `PostgresFunctions.DateTrunc` → Postgres's native
`date_trunc(text, timestamp)`, used by Phase 21's `AnalyticsService` to
bucket rows by day/week/month with a database-side `GROUP BY` instead of
pulling rows into memory to bucket them in .NET.
`Npgsql.EntityFrameworkCore.PostgreSQL` 8.0.10 doesn't ship a built-in
`EF.Functions.DateTrunc` translation (confirmed by reflecting
`NpgsqlDbFunctionsExtensions` at development time - it isn't there), so
this uses the officially documented EF Core "user-defined function
mapping" pattern instead. See [ANALYTICS.md](ANALYTICS.md).

## Database Optimization (Phase 25)

Two real, verified N+1/over-fetching fixes - not schema changes, so no
new migration:

- **`AdminService.ListOrganizationsAsync`** (Phase 20's admin dashboard)
  previously ran up to 4 extra queries *per organization on the page*
  (member count, property count, credit balance, plan name) - a known,
  deliberately-deferred gap, documented at the time in
  [ADMIN.md](ADMIN.md). Rewritten as a single query whose projection uses
  correlated scalar subqueries for each of those four values - EF Core
  translates the whole thing to one round trip (verified by inspecting
  the actual generated SQL during development: one `COUNT` for the total,
  one `SELECT` with four subqueries for the page, regardless of page
  size, replacing what was previously 1 + up to 4×N queries).
- **`PublicPropertyService.GetBySlugAsync`** (Phase 18's public property
  page - a hot, unauthenticated, high-traffic path) previously used
  `Include(Organization).ThenInclude(Members).ThenInclude(User)` just to
  read one owner's phone number - loading every member of the
  organization, full `User` rows (`PasswordHash` included) and all,
  into memory on every public page view. Rewritten as a flat, no-tracking
  projection for the property itself, plus one small, separate,
  specifically-scoped query (`OrganizationMembers` joined to `Users`,
  selecting only `Phone`, ordered to prefer the `AgencyOwner`) - never
  loads a password hash or any other member's data for a request that
  only ever needed one phone number.

Both changes were verified against the real, existing integration test
suites for their respective areas (`AdminControllerTests`,
`PublicPropertiesControllerTests`) - same behavior, same DTOs, fewer
queries - not just asserted safe by inspection.

## Planned tables (not yet migrated)

`Invoice` — per the product spec, every business table carries an
`OrganizationId` foreign key with an index, to enforce and make cheap the
multi-tenant isolation queries. (`CreditAccount`/`CreditTransaction`/
`Payment`/`Plan`/`Subscription` were on this list too — Phases 14/16/17
migrated them, see the table above and [BILLING.md](BILLING.md);
`AuditLog` was too — Phase 26 migrated it, see the table above and
[SECURITY.md](SECURITY.md). It deliberately has no `OrganizationId`
column — an admin action isn't scoped to one organization the way every
other business table's rows are.)

## Running migrations

```bash
export PATH="$PATH:$HOME/.dotnet/tools"   # dotnet-ef must be installed
cd backend
dotnet ef migrations add <Name> --project RealEstateAI.Infrastructure --startup-project RealEstateAI.Api
dotnet ef database update --project RealEstateAI.Infrastructure --startup-project RealEstateAI.Api
```

## Local databases

Two databases are used locally, both owned by a dedicated `realestateai`
Postgres role (created separately from any other project's role/database on
a shared host — see [DEVELOPMENT.md](DEVELOPMENT.md)):

- `realestateai_dev` — used by `dotnet run`.
- `realestateai_test` — used by the integration test suite
  (`CustomWebApplicationFactory`), migrated automatically on first test run.
