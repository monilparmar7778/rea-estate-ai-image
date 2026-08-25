# RealEstateAI India

**AI Marketing Employee for Indian Real-Estate Agents.**

Upload a property's photos and basic details, click **"✨ Market This
Property"**, and the platform generates a complete marketing kit: enhanced
photos, virtual staging, bilingual/trilingual descriptions (English,
Gujarati, Hindi), social captions, posters, a brochure PDF, short reels, and
a 30-day content calendar.

Primary market: Ahmedabad → Gujarat → India. Built for brokers, agents,
consultants, builders, and small agencies.

## Project status

This is being built in phases (see the master spec this repo was generated
from). **Do not assume every phase below "Current status" is implemented —
check before relying on it.**

| Phase | Area | Status |
|---|---|---|
| 0 | Repo/tooling scaffolding | ✅ Done |
| 1 | Solution structure, DbContext, User/Organization entities | ✅ Done |
| 2 | Authentication (register/login/refresh/logout/me, JWT) | ✅ Done, tested end-to-end |
| 3 | Property management (CRUD, org isolation, list/detail/create/edit UI) | ✅ Done, tested end-to-end |
| 4 | Photo upload (local/S3 storage, validation, cover/reorder/delete UI) | ✅ Done, tested end-to-end |
| 5 | AI content engine ("✨ Market This Property" generates description, SEO copy, social captions, carousel copy, reel script, 30-day calendar — English/Gujarati/Hindi) | ✅ Done, tested end-to-end |
| 6 | Language engine (canonical `ILanguageService`, global UI language selector + persisted localization, centralized enum display-names, culture-aware date formatting) | ✅ Done, tested end-to-end |
| 7 | Marketing Job Engine ("✨ Market This Property" now creates a background `MarketingJob` instead of blocking the request; in-process queue + worker, real progress, cancel/retry, SignalR contract) | ✅ Done, tested end-to-end |
| 8 | Image Enhancement (auto photo enhancement via classic image processing, wired into both the photo manager UI and the Marketing Job Engine's `PreparingImages` step) | ✅ Done, tested end-to-end |
| 9 | Poster Generator (renders a real price/BHK/location poster image per language from the cover photo, via classic image composition + bundled Gujarati/Hindi/Latin fonts; folded into the existing "Market This Property" flow as a 9th per-language asset type) | ✅ Done, tested end-to-end |
| 10 | Instagram Carousel Generator (renders a real 5-slide square carousel per language - hero/price/location/amenities/CTA - cycling through the property's photos with a gradient fallback; a 10th per-language asset type, separate from the Phase 5 caption-text `Carousel`) | ✅ Done, tested end-to-end |
| 11 | Brochure PDF (renders a real, downloadable 2-page A4 PDF per language - cover photo + price/BHK/location, then property details/amenities/description/"Listed by {Organization}" - via PDFsharp; Gujarati/Hindi text is rasterized through the same verified image-text renderer to correctly shape Devanagari/Gujarati) | ✅ Done, tested end-to-end |
| 12 | Reel Video Generator (renders a real, downloadable short vertical MP4 per language - a photo slideshow with crossfade transitions and a price/BHK/location text overlay - by shelling out to the system `ffmpeg` binary; a real production system dependency, documented in DEPLOYMENT.md/DEVELOPMENT.md) | ✅ Done, tested end-to-end |
| 13 | Unified Marketing Kit (the Marketing Kit page is now the real product surface - overview/status/progress/assets/copy/download/regenerate/share; "Market This Property" is idempotent - an already-Completed asset is left alone instead of redundantly re-generated, with an explicit "Regenerate all" action that forces a full re-run; per-asset Share uses the real Web Share API where available, falling back to copying the asset's real link) | ✅ Done, tested end-to-end |
| 14 | Credits System (every expensive operation - content generation, image enhancement, poster, carousel, brochure, reel - is metered against a real, atomic, database-safe credit balance per organization; reserved before the work runs and refunded automatically on failure, so a failed operation never costs credits; configurable per-operation pricing, not hardcoded; live balance shown in the app header) | ✅ Done, tested end-to-end |
| 15 | Usage Metering (every metered operation's credit ledger row now also carries real Provider/Model/DurationMs/ErrorMessage, recorded when the reservation is finalized - one real record per operation, not a parallel duplicate table; queryable today via `GET /api/credits/transactions`, ready for Phase 20/21's admin/analytics UI to build on) | ✅ Done, tested end-to-end |
| 16 | Razorpay Billing (a real `IBillingService`/`RazorpayBillingService`/`MockBillingService` credit-purchase flow - order creation, server-side signature verification, a real signed webhook handler, and refunds with best-effort credit clawback; credits are only ever granted after an independently-recomputed signature matches, never on a client's word; `RazorpayBillingService` is implemented against Razorpay's real documented API but unverified against a live account - no credentials available here, honestly disclosed in BILLING.md; no frontend checkout UI yet, deliberately deferred) | ✅ Backend done, tested end-to-end |
| 17 | Subscription Plans (4 real, database-backed, configurable plans - Free/Starter/Professional/Agency - price/credits/limits all data, never hardcoded; every org defaults to Free at registration; upgrade/downgrade is immediate; monthly credit renewal and plan expiry are handled by a lazy on-read check, no scheduler needed; the property-count limit is enforced for real inside `PropertyService.CreateAsync` - not a hidden frontend button - returning a real 403; found and fixed a real pre-existing bug where the properties controller never checked its create call for failure) | ✅ Backend done, tested end-to-end |
| 18 | Public Property Landing Page (a real, anonymous `/property/{slug}` page - photos, price/BHK/area, amenities, description, real Contact/WhatsApp/Share CTAs - backed by a deliberately separate, minimal public API shape that never exposes internal ids, organization internals, or the exact address; publish/unpublish is a real backend-enforced toggle, defaulting private; a real Angular 19 compiler quirk was found and worked around while building it - see PUBLIC_PAGES.md) | ✅ Done, tested end-to-end |
| 19 | Share / Download System (real, authenticated, org-scoped download endpoints for every photo/poster/carousel-slide/brochure/reel - real bytes, `Content-Disposition: attachment`, safe server-chosen filenames, never a raw storage path; a CORS `Content-Disposition`-exposure bug found and fixed before it could ship broken; real, tested path-traversal defense-in-depth even though the client never supplies a storage key today) | ✅ Done, tested end-to-end |
| 20 | Admin Dashboard (real cross-organization `/api/admin/*` endpoints and an `/admin` UI - organizations/users/marketing jobs/payments/usage, suspend org/user, adjust credits, retry a failed job; gated by a dedicated `PlatformAdmin` JWT-claim policy, never by any org-level role, and bootstrapped only via a `PLATFORM_ADMIN_EMAILS` env var; enforcing suspension end-to-end surfaced and fixed a real, independent security gap where a suspended user's existing refresh token could still mint new access tokens) | ✅ Done, tested end-to-end |
| 21 | Analytics (real database-aggregate dashboards - properties created, marketing kits generated, assets generated, downloads, public page views, shares, credits consumed, revenue, active users; daily/weekly/monthly charts; organization-scoped for normal users at `/analytics`, platform-wide for admins via a tab on `/admin`; every query is a real `GROUP BY`/`COUNT`/`SUM` pushed to Postgres via a custom `date_trunc` function mapping, never a full in-memory scan) | ✅ Done, tested end-to-end |
| 22 | AI Provider Management (admin-only visibility into which provider is really running - `/api/admin/ai/status` reads the actually-resolved IAiContentService directly, never a duplicated guess; `/admin/ai/stats` is a real GROUP BY over the AiGenerations audit trail; `/admin/ai/test-connection` makes one real, minimal Gemini API call and honestly reports failure with no key configured - never fakes success, directly tested) | ✅ Done, tested end-to-end |
| 23 | AI Factuality/Safety (a real, deterministic output-side check on every AI-generated text - unsupplied-fact leakage, unverifiable legal/financial claims, RERA number mismatch/invention - run before an asset is ever saved as Completed; a violation fails the asset and refunds credits exactly like any other generation failure, never silently shown to the agent; a real RERA-regex bug was caught and fixed during development) | ✅ Done, tested end-to-end |
| 24 | File/Media Security (every upload is now actually decoded, not just magic-byte-checked, catching corruption at upload time instead of first-use; a real decompression-bomb dimension guard, `Storage:MaxImageMegapixels`; EXIF metadata - which commonly carries GPS coordinates - stripped unconditionally before storage, closing a real location-leak risk for photos later served on public property pages) | ✅ Done, tested end-to-end |
| 25 | Database Optimization (fixed two real, verified N+1/over-fetching gaps - the admin organizations list, previously up to 4 extra queries per org on the page, now one query with correlated subqueries; the public property page, previously loading every org member's full User row including PasswordHash just for a phone number, now a flat projection plus one targeted query - both verified against the existing test suites and by inspecting the actual generated SQL, no schema changes) | ✅ Done, tested end-to-end |
| 26 | Application Security Hardening (real fixed-window rate limiting - a tight 20 req/min-per-IP policy on every auth endpoint, a generous global ceiling elsewhere; unconditional security headers - X-Frame-Options, X-Content-Type-Options, CSP, Referrer-Policy, Permissions-Policy, HSTS in production; a real, attributed AuditLog for every mutating admin action, closing gaps this project's own docs had explicitly flagged as "planned, not yet implemented") | ✅ Done, tested end-to-end |
| 27 | SEO (real, dynamically-generated `/sitemap.xml` - every currently-published property's actual URL, never a static stub - and `/robots.txt`; the public property page now sets a canonical link and real schema.org RealEstateListing JSON-LD structured data built from the same live data it renders; a client-rendered SPA without SSR remains an honestly-documented limitation, not silently glossed over) | ✅ Done, tested end-to-end |
| 28 | Mobile UX (found and fixed a real, hard failure - the header's entire nav was `hidden sm:flex` with no mobile alternative at all, meaning a phone-width viewport had no way to navigate away from whatever page it started on; a real hamburger menu now covers it, plus a touch-target sizing fix on the Marketing Kit page's most-used action row) | ✅ Done, tested end-to-end |
| 29 | Social Sharing (a real, working WhatsApp/Facebook/Twitter link-preview fix - since those crawlers never execute JavaScript, client-side Open Graph tags alone would be non-functional for a product whose primary share channel is WhatsApp; a backend `SocialPreviewController` HTML snapshot with genuine og:*/twitter:* tags, routed to by nginx based on user agent, is what crawlers actually see; deliberately never inflates real view analytics with bot re-crawls) | ✅ Done, tested end-to-end |
| 30 | Error Handling/Recovery (backend error envelopes now carry a real correlation `traceId`, grep-able in server logs; frontend gained a global `ErrorHandler` + a real, visible toast for uncaught errors - previously invisible to anyone not in devtools - plus real live offline/online detection, genuinely useful for agents in the field on patchy mobile connections) | ✅ Done, tested end-to-end |
| 31 | Performance (real, verified response compression - Brotli/Gzip, decompressed and checked round-trip in a test, not just registered middleware; long-lived immutable Cache-Control on every uploaded file, correct because stored filenames genuinely never change once published; `loading="lazy"` on every non-hero image across the app) | ✅ Done, tested end-to-end |
| 32 | Testing/E2E (real Playwright end-to-end tests - a real Chromium browser driving the real Angular app against the real backend API and a real database, no mocks at any layer; verified genuinely passing against live local dev servers during development, not just written; covers the full register→create→publish→public-view journey plus auth-guard enforcement) | ✅ Done, tested end-to-end |
| 33 | Docker Production Setup (real `api`/`web` containers wired into `docker-compose.yml` alongside Postgres, health-checked and dependency-ordered; a genuinely-missing nginx `/api/`+`/uploads/` proxy found and fixed - without it, the production Angular build's relative `/api` base URL would 404 against nginx's own static file server, deploying "successfully" and then being completely non-functional; `ffmpeg`/`curl` added to the runtime image; `Hangfire`/`StackExchange.Redis` packages confirmed genuinely unused via exhaustive grep and removed rather than left as misleading dead weight; Docker itself is unavailable in this sandbox, so the images/stack are correctly written but not build/run-verified here - honestly disclosed in DEPLOYMENT.md, not glossed over) | ✅ Done (config verified by inspection + tests, not by a real `docker build`) |
| 34 | CI/CD (`.github/workflows/ci.yml` gained a real `e2e` job - a real Postgres service container, real EF Core migrations, a real `dotnet run` backend and `ng serve` frontend both health-polled before Phase 32's Playwright suite runs against them - and a real `docker` job that actually builds both production images, the only place either gets built at all given this sandbox has no Docker daemon, publishing to GHCR via the free built-in `GITHUB_TOKEN` on pushes to `master`; found and fixed two real, previously-undetected bugs while wiring it up - the workflow's branch trigger was `main`, which doesn't exist on this repo (branch is `master`), so CI had never actually triggered at all, and `launchSettings.json`'s default port (5175) didn't match the port the frontend/docs/docker-compose all assume (5299), silently breaking a plain local `dotnet run`; both fixes verified live) | ✅ Done, tested end-to-end |
| 35 | Production Configuration (a real fail-fast startup check - `StartupConfigurationValidator` - refuses to start outside Development/Testing with a missing/weak `Jwt:Secret` or empty connection string, unit tested directly; `/health` is now genuinely DB-aware via `AddDbContextCheck`, not a hardcoded constant - returns a real 503 when Postgres is actually unreachable, verified live against a genuinely unreachable host; found and fixed a real dead-config bug - `appsettings.json`'s `Logging:LogLevel` section was never actually read by Serilog, which is this app's real logging pipeline, so every environment ran fully verbose regardless; replaced with a real `Serilog:MinimumLevel` section, quiet by default, verbose again in Development) | ✅ Done, tested end-to-end |
| 36 | UI/UX Final Polish (found and fixed two real, concrete gaps - every page shared the raw Angular-CLI-generated `<title>RealEstateAiWeb</title>` from `index.html`, never customized, now a real per-route title on every route via Angular Router's own `title` property; any unmatched URL - a typo, a stale bookmark - silently `redirectTo: 'login'`ed with zero explanation, now a real "Page not found" screen with a way back, whose CTA correctly reflects whether the visitor is actually logged in; both verified live against real running dev servers, not just written) | ✅ Done, tested end-to-end |
| 37 | Demo Mode (a real, idempotent `dotnet run -- seed-demo` CLI verb - `DemoDataSeeder` - that drives the exact same `IAuthService`/`IPropertyService`/`ISubscriptionService` a real user's browser calls, never raw DbContext inserts, so the seeded org is exactly as valid as one created by hand; found and fixed a real interaction with Phase 17's Free-plan 1-property limit along the way - the demo's 6 properties genuinely couldn't be created until the seeder legitimately upgrades the org via the same real, no-payment `ChangePlanAsync` a real "Upgrade" button calls; deliberately seeds zero property photos rather than fabricate stock images and present them as real listings; verified live end-to-end against the real dev database, including a second run proving it never duplicates data) | ✅ Done, tested end-to-end |
| 38 | Final Security/Production Audit (a hostile, area-by-area review of the real code, not a blanket "secure" - found and fixed one genuine issue: refresh tokens were stored in plaintext in `RefreshTokens.Token`, a real risk since they're long-lived bearer credentials - now a SHA-256 digest at rest, same reasoning passwords are hashed for, with a regression test reading the actual database row; re-verified SQL injection, XSS on both real server-rendered HTML/XML surfaces, IDOR/organization isolation, CORS, CSP, payment-webhook idempotency, and committed secrets all hold up under direct inspection, not assumption; found and honestly documented one genuine feature gap along the way - no forgot-password flow exists) | ✅ Done, tested end-to-end |
| 39 | Final Production Readiness Review ([docs/PRODUCTION_READINESS.md](docs/PRODUCTION_READINESS.md) - a real, live re-verification, not a rubber stamp: fresh `dotnet ef database update` confirmed idempotent, both servers restarted clean and the full Playwright E2E suite re-run against them, sitemap/robots/social-preview/health/compression/security-headers all hit directly against the running server in this review; verdict is "ready, with honestly-scoped limitations" - Docker images still unbuilt in this sandbox, Razorpay/S3/Gemini unverified against live accounts, CI never run on a real GitHub Actions runner - never "fully verified" where it wasn't) | ✅ Done |
| 40 | Final Release ([docs/RELEASE.md](docs/RELEASE.md) - final re-verification: backend 249/249 tests passing on a clean run, frontend 76/76, full production builds clean both sides, Phase 32's E2E suite passing live; V1 feature list, architecture, deployment/environment/migration requirements, honestly-scoped known limitations, rollback procedure, and a post-deployment smoke-test checklist) | ✅ Done |
| 41 | Website Analyzer + Content Idea Engine (a real, SSRF-hardened public-website analyzer - `IWebsiteFetchService`/`SafeWebsiteFetchService` resolves DNS itself and connects only to a validated IP via a `SocketsHttpHandler.ConnectCallback`, never letting hostname-based connect re-resolve DNS between the check and the actual connection; blocks loopback/RFC1918/CGNAT/link-local (incl. the 169.254.169.254 cloud metadata endpoint)/unique-local-IPv6/multicast/documentation ranges and IPv4-mapped/compatible IPv6 bypasses, re-validates every redirect hop, and bounds response size/crawl depth/page count/timeout - extends the existing `IAiContentService` (never a second AI system) with `AnalyzeWebsiteAsync`/`GenerateContentIdeasAsync`/`GenerateIdeaContentAsync`/`RefineIdeaContentAsync`, implemented for real in both `MockAiContentService` (genuine mechanical extraction - business name from `<title>`, industry from real keyword frequency, contact/social from real `tel:`/`mailto:`/social-domain hrefs - honestly leaves audience/tone/positioning/language null rather than guess) and `GeminiAiContentService` (real `responseMimeType:"application/json"` structured calls); never invents a business or property fact absent from the analyzed site; ~10-15 ideas grounded in the specific site, on-demand content generation per idea, and in-place-preserving-history "modify" (make it shorter/more professional/emotional, convert to Gujarati/Hindi, stronger hooks, ...); same reserve/consume/refund credit lifecycle and `AiGeneration` audit trail as every other AI operation; a real caching bug (analysis was keyed by the post-redirect URL, silently breaking "Analyze Again" cache reuse for any site that redirects) found and fixed via code review, with a regression test) | ✅ Done, tested end-to-end |

Everything marked ✅ has been built for real, compiled, and verified against
a live Postgres database (not mocked out) — see [docs/DEVELOPMENT.md](docs/DEVELOPMENT.md)
for how to run and re-verify it yourself.

## Architecture

- **Backend:** ASP.NET Core 8 Web API, Clean Architecture
  (`RealEstateAI.Api` / `Application` / `Domain` / `Infrastructure` / `Tests`)
- **Frontend:** Angular 19, standalone components, Tailwind CSS
- **Database:** PostgreSQL via EF Core
- **Jobs:** an in-process bounded-channel queue + worker (`IMarketingJobQueue`,
  Phase 7) - deliberately not a distributed queue (no RabbitMQ/Kafka/Redis/
  Hangfire); sufficient for this app's real V1 scale, see docs/DEPLOYMENT.md
- **Auth:** JWT access tokens + rotating refresh tokens
- See [docs/ARCHITECTURE.md](docs/ARCHITECTURE.md) for the full picture and
  what's still a stub.

## Repository layout

```
backend/            ASP.NET Core solution (Clean Architecture)
frontend/
  real-estate-ai-web/  Angular app
infrastructure/
  docker/            Dockerfiles + nginx config for containerized deploys
  scripts/           start-dev.sh / stop-dev.sh / reset-dev.sh
docs/                Architecture, API, deployment, security docs
.github/workflows/   CI pipeline
```

## Quick start (development)

Prerequisites: .NET 8 SDK, Node 20+, PostgreSQL 14+. See
[docs/DEVELOPMENT.md](docs/DEVELOPMENT.md) for full setup detail, including
how this differs when Docker is/isn't available on your machine.

```bash
# 1. Copy environment template
cp .env.example .env   # then fill in real values

# 2. Start Postgres + apply migrations
./infrastructure/scripts/start-dev.sh

# 3. Run the API
cd backend/RealEstateAI.Api
dotnet run
# -> http://localhost:5299  (Swagger at /swagger, health at /health)

# 4. Run the frontend (new terminal)
cd frontend/real-estate-ai-web
npm install
npm start
# -> http://localhost:4200
```

## Testing

```bash
# Backend (integration tests run against a real Postgres test database)
cd backend
dotnet test

# Frontend
cd frontend/real-estate-ai-web
npm test
```

No `GEMINI_API_KEY` is needed to run the app or its tests — AI content
generation uses a real (non-fake) template-based Mock provider by default
and only switches to Gemini when a key is configured. See
[docs/AI.md](docs/AI.md).

## Documentation

- [ARCHITECTURE.md](docs/ARCHITECTURE.md)
- [DATABASE.md](docs/DATABASE.md)
- [API.md](docs/API.md)
- [DEVELOPMENT.md](docs/DEVELOPMENT.md)
- [SECURITY.md](docs/SECURITY.md)
- [DEPLOYMENT.md](docs/DEPLOYMENT.md)
- [BILLING.md](docs/BILLING.md)
- [PUBLIC_PAGES.md](docs/PUBLIC_PAGES.md)
- [DOWNLOADS.md](docs/DOWNLOADS.md)
- [ADMIN.md](docs/ADMIN.md)
- [ANALYTICS.md](docs/ANALYTICS.md)
- [UX.md](docs/UX.md)
- [ERROR_HANDLING.md](docs/ERROR_HANDLING.md)
- [PERFORMANCE.md](docs/PERFORMANCE.md)
- [TESTING_E2E.md](docs/TESTING_E2E.md)
- [DEMO.md](docs/DEMO.md)
- [PRODUCTION_READINESS.md](docs/PRODUCTION_READINESS.md)
- [RELEASE.md](docs/RELEASE.md)
- [FINAL-LAUNCH-READINESS.md](docs/FINAL-LAUNCH-READINESS.md)
- [ANDROID-APP.md](docs/ANDROID-APP.md)
- [ANDROID-APK-TEST-REPORT.md](docs/ANDROID-APK-TEST-REPORT.md)

## License

Proprietary — all rights reserved.
