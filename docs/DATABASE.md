# Database

PostgreSQL via EF Core Code-First migrations
(`backend/RealEstateAI.Infrastructure/Persistence/Migrations`).

## Current schema

| Table | Purpose | Key columns |
|---|---|---|
| `Organizations` | Tenant workspace (agency) | `Id`, `Name`, `Slug` (unique) |
| `Users` | Login identity | `Id`, `Email` (unique), `PasswordHash` |
| `OrganizationMembers` | User↔Organization join with role | `OrganizationId`, `UserId` (unique together), `Role` |
| `RefreshTokens` | Rotatable JWT refresh tokens | `Token` (unique), `UserId`, `ExpiresAt`, `RevokedAt`, `ReplacedByToken` |
| `Properties` | A listing | `OrganizationId` (indexed), `Slug` (unique), `Status` (indexed), `CreatedAt` (indexed) |
| `PropertyAmenities` | Free-text amenities per property | `PropertyId` (indexed), `Name` |
| `PropertyImages` | Uploaded photos | `PropertyId` (indexed), `StorageKey`, `OriginalUrl`, `IsCover` |
| `MarketingAssets` | One generated content asset (asset type + language) | `PropertyId`, `OrganizationId` (both indexed), `AssetType`, `Language`, `Status`, `TextContent`. Unique-ish per `(PropertyId, AssetType, Language)` — see below. |
| `ContentItems` | Line items of a structured `MarketingAsset` (carousel slides / calendar days) | `MarketingAssetId` (indexed), `SequenceNumber`, `Label`, `Content` |
| `AiGenerations` | Audit/cost-tracking row per AI call, success or failure | `OrganizationId`, `PropertyId` (both indexed), `Provider`, `Model`, `Operation`, `Status`, `DurationMs`, `EstimatedCost` |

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

## Planned tables (not yet migrated)

`MarketingJob` (a background-job wrapper around content generation - not
needed yet since generation is currently synchronous, see
[AI.md](AI.md)), `CreditTransaction`, `UsageRecord`, `Plan`, `Subscription`,
`Payment`, `Invoice`, `AuditLog` — per the product spec, every business
table carries an `OrganizationId` foreign key with an index, to enforce and
make cheap the multi-tenant isolation queries.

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
