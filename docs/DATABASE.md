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
| `PropertyImages` | Uploaded photos (schema only - upload service not yet built) | `PropertyId` (indexed), `OriginalUrl`, `IsCover` |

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

## Planned tables (not yet migrated)

`MarketingJob`, `MarketingAsset`, `AiGeneration`, `ContentItem`,
`CreditTransaction`, `UsageRecord`, `Plan`, `Subscription`, `Payment`,
`Invoice`, `AuditLog` — per the product spec, every business table carries
an `OrganizationId` foreign key with an index, to enforce and make cheap
the multi-tenant isolation queries.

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
