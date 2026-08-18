# Analytics (Phase 21)

Real, database-aggregated analytics - organization-scoped for normal
users, platform-wide for admins. Nothing here is estimated, sampled, or
mocked; every number is a live query against real rows.

## What's tracked

Per the spec: properties created, marketing kits generated, assets
generated, downloads, public page views, shares, credits consumed,
revenue, active users. Two different data sources feed these:

- **Derived from existing tables** (no new tracking needed): properties
  created (`Properties.CreatedAt`), marketing kits generated
  (`MarketingJobs` where `Status = Completed`), assets generated
  (`MarketingAssets` where `Status = Completed`), credits consumed
  (`CreditTransactions` where `Type = Usage` and `ReservationStatus =
  Consumed` - deliberately excludes still-`Reserved` and `Refunded` rows,
  so a failed operation's held-then-refunded credits are never counted as
  "consumed"), revenue (`Payments` where `Status = Paid`).
- **A new `AnalyticsEvents` table** for the three things nothing else was
  recording: public page views, downloads, and shares. Insert-only, never
  read back individually - only ever queried in aggregate. See "Event
  recording" below.

## Event recording

`IAnalyticsEventRecorder.RecordAsync(organizationId, propertyId, eventType)`
is called from the exact real places these things already happen - it
never runs anything itself:

- `PublicPropertyService.GetBySlugAsync` records a `PropertyView` on every
  successful (published, found) load of the public `/property/{slug}`
  page. A request for an unpublished or nonexistent slug is never
  counted - it fails before the recorder is reached, so probing random
  slugs can't inflate view counts.
- `ContentController.Download` / `PropertyImagesController.Download`
  record a `Download` after the real file stream is confirmed available
  (Phase 19's download endpoints) - attributed to the specific property
  via `DownloadFileResult.PropertyId`.
- Two Share endpoints record a `Share`: `POST
  /api/public/properties/{slug}/share` (the public landing page's Share
  button - anonymous, same not-found semantics as the page itself) and
  `POST /api/content/{id}/share` (the authenticated Marketing Kit page's
  Share button). Both fire only when the frontend's real
  Web-Share-API-or-clipboard-copy action actually runs (see
  `PropertyLandingComponent.share()` / `MarketingContentComponent.share()`)
  - never fabricated, and recording failure never blocks the share itself.

**Recording a event never breaks the feature it's attached to.**
`AnalyticsEventRecorder.RecordAsync` catches and logs any exception
instead of propagating it - a public page still renders, a download
still succeeds, a share still happens, even if the analytics write fails.

## Querying: real database aggregates, not full table scans

`IAnalyticsService` (`GetOrganizationOverviewAsync` / `GetGlobalOverviewAsync`)
computes every total and every chart series as a `GROUP BY`/`COUNT`/`SUM`
pushed to Postgres - never by loading matching rows into .NET and counting
them there. Bucketing by day/week/month uses Postgres's native
`date_trunc(text, timestamp)` function via a custom EF Core function
mapping (`PostgresFunctions.DateTrunc`, registered in
`ApplicationDbContext.OnModelCreating`) - `Npgsql.EntityFrameworkCore.PostgreSQL`
8.0.10 doesn't ship a built-in `EF.Functions.DateTrunc` translation
(confirmed by reflecting `NpgsqlDbFunctionsExtensions` - it isn't there),
so this uses the officially documented "user-defined function mapping"
pattern instead of raw SQL strings, keeping the query fully composable
LINQ.

The one query that isn't a pure single-row-per-bucket aggregate is
**active users**: it's a real `SELECT DISTINCT` over `(userId, bucket)`
pairs (derived from `RefreshTokens.CreatedAt`, joined through
`OrganizationMembers` for org scoping) - bounded by unique active users x
buckets in the window, never the full `RefreshTokens` table. The final
per-bucket counts and the overall distinct-user total are then cheap
in-memory operations over that already-small, already-distinct result.

Each granularity implies its own lookback window, not a client-chosen
date range - a deliberate V1 simplification:

| Granularity | Bucket width | Lookback |
|---|---|---|
| Daily | 1 day | 30 days |
| Weekly | 1 week | 84 days (12 weeks) |
| Monthly | 1 month | 365 days (12 months) |

## Authorization

- `GET /api/analytics/overview` - any authenticated user, scoped to their
  own organization (same `TryGetOrganizationId` pattern as every other
  org-scoped controller - see [SECURITY.md](SECURITY.md)).
- `GET /api/admin/analytics` - platform-wide, combining every
  organization's data. Lives on `AdminController`, so it's covered by the
  same `[Authorize(Policy = "PlatformAdmin")]` boundary as the rest of
  Phase 20's admin surface - see [ADMIN.md](ADMIN.md). `IAnalyticsService.GetGlobalOverviewAsync`
  takes no `organizationId`, same "the policy is what makes this safe, not
  the interface" pattern as `IAdminService`.

## Frontend

`AnalyticsOverviewComponent` (shared, presentational - an `@Input()`
overview in, a granularity-change `@Output()` out) renders the real stat
tiles and per-metric bar charts. The exact same component is used by both
`AnalyticsDashboardComponent` (`/analytics`, org-scoped, any authenticated
user) and a "Platform Analytics" tab inside `AdminDashboardComponent`
(global, admin-only) - so the chart rendering is written once, not
duplicated. Charts are plain CSS bars (heights computed from each
series' real max value), not a charting library dependency - this app
has none yet and these are simple single-series bar charts, not worth
adding one for.

## Known V1 limitations (honestly scoped, not hidden)

- No custom date-range picker - granularity fixes the lookback window
  (see table above). A future iteration could let the caller pick
  `from`/`to` explicitly; not built for V1.
- Revenue at the organization scope is "how much this org has spent"
  (its own `Payments`), which becomes genuine platform revenue only when
  summed globally on the admin dashboard - both are the same query
  parameterized by `organizationId == null`, so this is a naming
  consequence of the shared DTO, not a separate code path.
- No caching layer - every request re-runs the aggregate queries. Given
  they're indexed `GROUP BY`s over bounded lookback windows (not full
  table scans), this hasn't needed one yet; worth revisiting if the
  dashboard becomes a hot path at real scale.
