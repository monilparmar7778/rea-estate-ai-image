# API

Base URL (dev): `http://localhost:5299/api`. Interactive docs at
`/swagger` when running in the `Development` environment.

## Implemented endpoints

### Auth (`/api/auth`)

Every route here is subject to Phase 26's tight "auth" rate-limit policy
(default 20 requests/minute per client IP - see
[SECURITY.md](SECURITY.md)) - a `429 Too Many Requests` past that limit.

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
[SECURITY.md](SECURITY.md). (`POST` is the one exception to "never a
403" - see below, and it's for an unrelated reason: the caller's own
plan limit, not cross-org access.)

| Method | Path | Description |
|---|---|---|
| GET | `/properties?page=&pageSize=` | Paginated list (`PagedResult<PropertySummary>`), newest first. `pageSize` clamped to 1–100. |
| GET | `/properties/{id}` | Full property detail, including amenities. |
| POST | `/properties` | Create. Auto-generates a unique slug from title+city. `403` if the organization is at its plan's property limit (Phase 17 - see [BILLING.md](BILLING.md)), body `{ "error": "..." }` naming the limit and suggesting an upgrade. |
| PUT | `/properties/{id}` | Full update (replace). |
| POST | `/properties/{id}/publish` | Phase 18: makes the listing visible on its public `/property/{slug}` page. |
| POST | `/properties/{id}/unpublish` | Phase 18: hides it again. |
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
| POST | `/properties/{propertyId}/images/{imageId}/enhance` | Runs (or re-runs) photo auto-enhancement (Phase 8 - see [AI.md](AI.md)). Always `200` if the image exists - a failed enhancement attempt is still a successful API call, reflected in the returned `enhancementStatus`/`enhancementError`, same pattern as per-asset content generation failures. `404` only if the image doesn't exist/isn't owned by the caller. |
| GET | `/properties/{propertyId}/images/{imageId}/download` | Phase 19: a real, authenticated download - `Content-Disposition: attachment` with a safe filename, real bytes. See [DOWNLOADS.md](DOWNLOADS.md). |

A `PropertyImageDto` looks like:

```json
{
  "id": "...", "url": "https://.../enhanced.jpg",
  "thumbnailUrl": null, "processedUrl": "https://.../enhanced.jpg",
  "enhancementStatus": "Completed", "enhancementError": null,
  "displayOrder": 0, "isCover": true
}
```

`url` is always the best available version for display - the enhanced
photo once `enhancementStatus` is `Completed`, the original otherwise.

### Languages (`/api/languages`)

| Method | Path | Auth | Description |
|---|---|---|---|
| GET | `/languages` | none (static reference data) | The 3 supported languages: `{ language, englishName, nativeName, cultureCode }[]`, sourced from `ILanguageService` — see [AI.md](AI.md). |

### Marketing Content (`/api/properties/{propertyId}/content`, `/api/content/{id}`)

Same org-scoping rules as Properties. This endpoint itself still runs
generation synchronously (fine for the Mock provider, or for regenerating
a single asset); "✨ Market This Property" in the UI goes through the
Marketing Jobs API below instead, which doesn't block the request. See
[AI.md](AI.md) for the provider architecture, factuality rules, and why
the calendar is English-only.

| Method | Path | Description |
|---|---|---|
| POST | `/properties/{propertyId}/content/generate` | Generates the marketing kit. Body: `{ "languages": ["English", "Gujarati", "Hindi"], "forceRegenerate": false }` — `languages` omit/`null` defaults to all three (documented default, not a silent fallback — see below). `forceRegenerate` (Phase 13) defaults to `false`: an asset that's already `Completed` is left untouched instead of redundantly re-generated (real time/cost, a real credit charge from Phase 14 onward) - set `true` for an explicit "Regenerate all" action, which always redoes every asset. Returns the full list of `MarketingAsset`s touched by this call (including ones left untouched). |
| GET | `/properties/{propertyId}/content` | Lists every generated asset for the property. |
| GET | `/content/{id}` | A single asset by ID. |
| POST | `/content/{id}/regenerate` | Re-runs generation for just this one asset, in place (same ID). |
| DELETE | `/content/{id}` | Deletes a single asset. |
| GET | `/content/{id}/download?sequence=` | Phase 19: a real, authenticated download - `Content-Disposition: attachment` with a safe filename, real bytes. `sequence` (optional, default `0`) picks a CarouselImages slide. `404` for a text-only asset type (nothing to download) or one that hasn't completed. Records a Phase 21 Download analytics event. See [DOWNLOADS.md](DOWNLOADS.md). |
| POST | `/content/{id}/share` | Phase 21: records a Share analytics event for the Marketing Kit page's real Share action. `204` on success, `404` if the asset doesn't exist/isn't owned by the caller. See [ANALYTICS.md](ANALYTICS.md). |

### Marketing Jobs (`/api/properties/{propertyId}/marketing-jobs`, `/api/marketing-jobs/{id}`)

Same org-scoping rules as everything else. This is what "✨ Market This
Property" actually calls — the request returns immediately with a
`Queued`/`Processing` job; the frontend polls `GET /marketing-jobs/{id}`
for progress. See [AI.md](AI.md)'s "Marketing Job Engine" section for the
full architecture, progress model, and V1 limitations (in-process queue,
not durable across restarts).

| Method | Path | Description |
|---|---|---|
| POST | `/properties/{propertyId}/marketing-jobs` | Creates and enqueues a job, or returns the already-`Queued`/`Processing` job for this property if one exists (idempotent - see AI.md). Body: `{ "languages": [...], "forceRegenerate": false }`, same shape/semantics as content generation - `forceRegenerate: true` is what the Marketing Kit page's "Regenerate all" button sends. |
| GET | `/properties/{propertyId}/marketing-jobs` | Lists jobs for the property, newest first (capped at 20). |
| GET | `/marketing-jobs/{id}` | A single job's current status/progress. |
| POST | `/marketing-jobs/{id}/cancel` | Cancels a `Queued` or `Processing` job. `404` if it's already in a terminal state. |
| POST | `/marketing-jobs/{id}/retry` | Re-queues a `Failed` job in place (same ID). Capped at 3 retries; a 4th attempt returns a clean error. |

A job response looks like:

```json
{
  "id": "...", "propertyId": "...", "status": "Processing",
  "progressPercentage": 45, "currentStep": "GeneratingContent",
  "requestedLanguages": null,
  "createdAt": "...", "startedAt": "...", "completedAt": null, "failedAt": null,
  "errorMessage": null, "retryCount": 0
}
```

`status` and `currentStep` are always readable strings (`JsonStringEnumConverter`,
same as every other enum in this API), never raw integers. `errorMessage`
is always a safe, generic, pre-sanitized string when present — never a raw
exception message or stack trace.

**Language validation:** `languages` is typed as `ContentLanguage[]`, so an
unrecognized *string* (e.g. `"French"`) is already rejected by ASP.NET
Core's model binding with a `400` before the action runs. A raw
out-of-range *integer* (e.g. `99`) is **not** caught by model binding —
System.Text.Json's enum converter accepts any integer without checking
it's a defined member — so `ContentController.Generate` explicitly checks
`Enum.IsDefined` and returns a clean `400` (`"Unsupported language
value(s): 99. Supported languages: English, Gujarati, Hindi."`) rather
than silently generating with an undefined language value. Covered by
`LanguageApiTests`.

Each `MarketingAsset` has an `assetType` (`Description` \|
`ShortDescription` \| `SeoDescription` \| `InstagramCaption` \|
`FacebookPost` \| `WhatsAppMessage` \| `Carousel` \| `ReelScript` \|
`ContentCalendar` \| `Poster` \| `CarouselImages` \| `Brochure` \|
`ReelVideo`), a `language`, a `status`
(`Queued`\|`Processing`\|`Completed`\|`Failed`), `textContent` for simple
assets, `items` (`[{ sequenceNumber, label, content }]`) for structured
types - `Carousel` (caption text per slide), `ContentCalendar` (days), and
`CarouselImages` (Phase 10 - each item's `content` is a slide **image
URL**, not text) - and `fileUrl` for a single rendered file: `Poster` (an
image, Phase 9), `Brochure` (a PDF, Phase 11), or `ReelVideo` (an MP4,
Phase 12). `Poster`, `CarouselImages`, `Brochure`, and `ReelVideo` are the
four asset types where `textContent` stays empty; see [AI.md](AI.md)'s
"Poster Generator", "Instagram Carousel Generator", "Brochure PDF", and
"Reel Video Generator".

### Credits (`/api/credits`)

Same org-scoping rules as everything else. Read-only for now - see
[BILLING.md](BILLING.md) for the full reserve/consume/refund lifecycle and
what's deliberately not exposed here yet (purchase, admin adjustment).

| Method | Path | Description |
|---|---|---|
| GET | `/credits` | The caller's organization's `CreditAccountDto` (`organizationId`, `balance`, ...). Auto-provisions with the configured initial grant on first call if somehow missing. |
| GET | `/credits/transactions?page=&pageSize=` | Paginated ledger, newest first. `pageSize` clamped to 1–100. |

### Billing (`/api/billing`)

Org-scoped and authenticated, except the webhook - see
[BILLING.md](BILLING.md) for the full order → verify/webhook → credit flow
and the signature-verification security properties. Credits are **only**
ever granted after a server-side signature check succeeds, never on a
client-reported success.

| Method | Path | Description |
|---|---|---|
| POST | `/billing/orders` | Body: `{ "creditAmount": 100 }`. Creates a `Payment` + provider order. Returns `{ paymentId, orderId, amountInRupees, currency, keyId, provider }` for the checkout widget. |
| POST | `/billing/verify` | Body: `{ "orderId", "providerPaymentId", "signature" }`. Independently recomputes the signature server-side; grants credits only on a genuine match. Idempotent. |
| POST | `/billing/webhook` | **No auth** - called server-to-server by the provider, authenticated purely by its own HMAC signature (`X-Razorpay-Signature` header over the raw body). Handles `payment.captured`/`payment.failed`. |
| POST | `/billing/{paymentId}/refund` | Body: `{ "reason": "..." }`. Real provider-side refund; best-effort credit clawback (never blocks the refund - see BILLING.md). |

### Plans & Subscriptions (`/api/plans`, `/api/subscriptions`)

`/plans` is public (no auth) - a pricing page needs to be visible before
registration. Everything else is org-scoped. See
[BILLING.md](BILLING.md)'s "Subscription Plans" for renewal/expiry and
how the property-limit entitlement is actually enforced server-side.

| Method | Path | Description |
|---|---|---|
| GET | `/plans` | The active `PlanDto[]` (Free/Starter/Professional/Agency), ordered by `displayOrder`. |
| GET | `/subscriptions/current` | The caller's organization's current `SubscriptionDto` (embeds the full `PlanDto`). Applies any overdue renewal/expiry first (see BILLING.md). |
| POST | `/subscriptions/change-plan` | Body: `{ "planId": "..." }`. Immediate upgrade/downgrade, no proration in V1. |
| POST | `/subscriptions/cancel` | No body. Marks `Cancelled` - entitlements still apply until the current paid period ends. `400` for the Free plan (nothing to cancel). |

### Public Properties (`/api/public/properties`)

No auth, no organization scoping - the one deliberately anonymous
property endpoint in this API. See [PUBLIC_PAGES.md](PUBLIC_PAGES.md).

| Method | Path | Description |
|---|---|---|
| GET | `/public/properties/{slug}` | The published listing's `PublicPropertyDto` - a deliberately different, smaller shape than the authenticated `PropertyDto` (no ids, no `OrganizationId`, no internal `Status`, no exact address). `404` for both an unknown slug and an unpublished one - indistinguishable, by design. Records a Phase 21 PropertyView analytics event on success only - a 404 is never counted, so probing slugs can't inflate view counts. |
| POST | `/public/properties/{slug}/share` | Phase 21: records a Share analytics event for the public page's real Share action. No auth (same as the page itself). Same not-found semantics as the GET above. |

### Admin (`/api/admin`)

All routes require a Bearer JWT carrying the `isPlatformAdmin` claim,
enforced by the `PlatformAdmin` authorization policy — `401` unauthenticated,
`403` for any authenticated non-admin, never accessible to a normal org
user regardless of their `OrganizationRole`. Deliberately not org-scoped —
every route sees data across all organizations. See [ADMIN.md](ADMIN.md).

| Method | Path | Description |
|---|---|---|
| GET | `/admin/organizations?page=&pageSize=` | Every organization with member/property counts, plan name, credit balance, suspended state. |
| GET | `/admin/organizations/{id}` | Full detail for one organization, including its members and marketing job count. |
| POST | `/admin/organizations/{id}/suspend` | Blocks every member of the org from logging in (`401`, generic message). |
| POST | `/admin/organizations/{id}/unsuspend` | Restores login access. |
| POST | `/admin/organizations/{id}/credits/adjust` | Body: `{ "delta": 100, "reason": "..." }`. Real, atomic, auditable credit adjustment via the same `ICreditService` path as every other credit mutation - can't go negative. |
| GET | `/admin/users?page=&pageSize=` | Every user across every organization, with their org memberships and active/admin state. |
| POST | `/admin/users/{id}/suspend` | Blocks login **and** refresh (see ADMIN.md for the refresh-token fix this enforcement uncovered). |
| POST | `/admin/users/{id}/unsuspend` | Restores access. |
| GET | `/admin/marketing-jobs?status=&page=&pageSize=` | Every org's marketing jobs; optional `status` filter (e.g. `Failed`). |
| POST | `/admin/marketing-jobs/{id}/retry` | Delegates to the real `IMarketingJobService.RetryJobAsync` - same retry-cap logic as the org-facing retry action. |
| GET | `/admin/payments?page=&pageSize=` | Every org's payment attempts. |
| GET | `/admin/payments/{id}` | One payment's full detail. |
| GET | `/admin/usage?page=&pageSize=` | Every org's usage/credit-ledger records (the Phase 15 `CreditTransaction` rows), cross-tenant. |
| GET | `/admin/analytics?granularity=Daily\|Weekly\|Monthly` | Phase 21: platform-wide totals + time series, every organization combined. See [ANALYTICS.md](ANALYTICS.md). |
| GET | `/admin/ai/status` | Phase 22: which AI provider is actually active + whether Gemini is independently configured. See [AI.md](AI.md#ai-provider-management-phase-22). |
| GET | `/admin/ai/stats?days=30` | Phase 22: real usage/cost/latency stats per (Provider, Model), from the AiGenerations audit trail. |
| POST | `/admin/ai/test-connection` | Phase 22: a real, live Gemini API call - honestly reports failure if no key is configured or the call doesn't succeed. Never fabricates success. |
| GET | `/admin/audit-log?page=&pageSize=` | Phase 26: every mutating admin action's real, attributed audit trail (who, what, on what, when). See [SECURITY.md](SECURITY.md). |

### Analytics (`/api/analytics`)

Phase 21. Real database-aggregate queries - see [ANALYTICS.md](ANALYTICS.md).
The platform-wide equivalent is `GET /api/admin/analytics` (see the Admin
section above).

| Method | Path | Description |
|---|---|---|
| GET | `/analytics/overview?granularity=Daily\|Weekly\|Monthly` | The caller's organization's real totals + per-metric time series (properties created, marketing kits generated, assets generated, downloads, public page views, shares, credits consumed, revenue, active users). Defaults to `Daily`. |

### SEO (root-level, no `/api` prefix)

Phase 27. Real, dynamically-generated - see [PUBLIC_PAGES.md](PUBLIC_PAGES.md).

| Method | Path | Description |
|---|---|---|
| GET | `/sitemap.xml` | Every currently-published property's real public `/property/{slug}` URL, with `<lastmod>`. Never a static stub. |
| GET | `/robots.txt` | Allows `/property/*` (and `/login`/`/register`); disallows the authenticated app shell; points at the real sitemap. |
| GET | `/property/{slug}` | Phase 29: a real HTML snapshot with genuine Open Graph/Twitter Card tags for social platforms' link-preview crawlers (WhatsApp, Facebook, Twitter/X, ...) - routed here by `infrastructure/docker/nginx.conf` based on user agent; a human visitor gets the Angular SPA instead. `404` for an unknown/unpublished slug. Never records a Phase 21 `PropertyView` (bot re-crawls aren't real human views). See [PUBLIC_PAGES.md](PUBLIC_PAGES.md). |

### System

| Method | Path | Description |
|---|---|---|
| GET | `/health` | Health check, no auth - real, checks the database is actually reachable (Phase 35), not just that the process is up. Returns 200 `{"status":"healthy",...}` or 503 `{"status":"unhealthy",...}`. |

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

Everything through Phase 22 (AI Provider Management) has shipped: admin
routes (Phase 20, see `/admin` above and [ADMIN.md](ADMIN.md)),
analytics routes (Phase 21, see `/analytics` and `/admin/analytics`
above and [ANALYTICS.md](ANALYTICS.md)), AI provider management routes
(Phase 22, see `/admin/ai/*` above and [AI.md](AI.md#ai-provider-management-phase-22)),
credit purchase (Phase 16, see `/billing` above), and the public
`/property/{slug}` page (Phase 18, see `/public/properties` above). (The
SignalR `MarketingJobHub` mentioned in earlier drafts of this doc already
shipped in Phase 7 — see [AI.md](AI.md) — the frontend just polls
instead of using it, a V1 choice, not a missing endpoint.)
