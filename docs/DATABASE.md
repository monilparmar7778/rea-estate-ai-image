# Database

PostgreSQL via EF Core Code-First migrations
(`backend/RealEstateAI.Infrastructure/Persistence/Migrations`).

## Current schema (`InitialCreate` migration)

| Table | Purpose | Key columns |
|---|---|---|
| `Organizations` | Tenant workspace (agency) | `Id`, `Name`, `Slug` (unique) |
| `Users` | Login identity | `Id`, `Email` (unique), `PasswordHash` |
| `OrganizationMembers` | User↔Organization join with role | `OrganizationId`, `UserId` (unique together), `Role` |
| `RefreshTokens` | Rotatable JWT refresh tokens | `Token` (unique), `UserId`, `ExpiresAt`, `RevokedAt`, `ReplacedByToken` |

All primary keys are `uuid` (GUID), generated client-side
(`Guid.NewGuid()` in `BaseEntity`). `AuditableEntity` adds `CreatedAt` /
`UpdatedAt` (UTC), with `UpdatedAt` auto-refreshed by
`ApplicationDbContext.SaveChangesAsync` on any modified entity.

## Planned tables (not yet migrated)

`Property`, `PropertyImage`, `PropertyAmenity`, `MarketingJob`,
`MarketingAsset`, `AiGeneration`, `ContentItem`, `CreditTransaction`,
`UsageRecord`, `Plan`, `Subscription`, `Payment`, `Invoice`, `AuditLog` —
per the product spec, every business table beyond the four above will carry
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
