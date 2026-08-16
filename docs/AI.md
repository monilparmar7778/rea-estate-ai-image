# AI Content Engine

**Status: implemented, tested end-to-end.** Both providers are real code -
`MockAiContentService` isn't a stub with hardcoded fixtures, it's a genuine
template-based generator; `GeminiAiContentService` is a complete Gemini
REST API client. Only the latter is unexercised by the automated test
suite, since no Gemini API key is available in this dev environment.

## Provider architecture

`IAiContentService` (`backend/RealEstateAI.Application/Features/Content/IAiContentService.cs`)
is the provider-agnostic contract:

```
GeneratePropertyDescriptionAsync    GenerateFacebookPostAsync         GenerateReelScriptAsync
GenerateShortDescriptionAsync       GenerateWhatsAppMessageAsync      GenerateThirtyDayCalendarAsync
GenerateSeoDescriptionAsync         GenerateCarouselCopyAsync         TranslateContentAsync
GenerateInstagramCaptionAsync
```

Every method (except `TranslateContentAsync`, which translates arbitrary
already-generated text) takes a `PropertyContentContext` — a record
containing **only** the fields that exist on the `Property` entity, nothing
more. This is the factuality enforcement mechanism: a provider physically
cannot mention a school, a metro station, or an invented amenity, because
that information was never passed to it in the first place. See "Factuality"
below.

### Provider selection (`Infrastructure/DependencyInjection.cs`)

The app always works with **zero AI credentials**:

- `Ai:Provider` config (default `Mock`) selects the intended provider.
- Gemini is only actually used when `Ai:Provider=Gemini` **and** an API key
  is present — checked via `Ai:Gemini:ApiKey` in configuration, or the
  plain `GEMINI_API_KEY` environment variable (either works; the plain env
  var is what `.env.example` documents, matching the product spec).
- Any other combination — including `Ai:Provider=Gemini` with no key set,
  a likely misconfiguration — logs a warning and falls back to
  `MockAiContentService` rather than failing to start or throwing at
  request time.
- The Gemini API key is never sent to or readable by the Angular frontend
  — all AI calls happen server-side; the frontend only ever talks to the
  RealEstateAI backend's own `/api/content/*` and `/api/properties/*/content/*`
  endpoints.

### MockAiContentService

Deterministic, zero-cost, zero-latency template generator
(`backend/RealEstateAI.Infrastructure/Ai/MockAiContentService.cs` +
`PropertyPhrases.cs`). Generates real English/Gujarati/Hindi sentences by
composing property facts into fixed, grammatically-correct phrase
templates (matching the product spec's own Gujarati/Hindi examples) — not
literal translation, but genuinely readable native-script output, e.g.:

> `અમદાવાદના સેટેલાઇટ વિસ્તારમાં 3 BHK ફ્લેટ વેચાણ માટે ઉપલબ્ધ. કુલ ક્ષેત્રફળ 1650 ચો.ફૂટ...`

This is honestly a simpler instrument than an LLM - it cannot rephrase
creatively or handle every combination as fluently as Gemini would - but it
correctly demonstrates the full pipeline (persistence, API, frontend,
factuality) without needing any credentials. `TranslateContentAsync` is the
one method Mock does *not* attempt to fake: it returns the source content
unchanged, since genuine translation requires an LLM (documented in the
method's own code comment) — the orchestrator doesn't call it anyway (see
below), so this only matters if `TranslateContentAsync` is invoked
directly.

### GeminiAiContentService

Calls Google's Gemini `generateContent` REST API directly via `HttpClient`
(`backend/RealEstateAI.Infrastructure/Ai/GeminiAiContentService.cs`). Every
method builds a real prompt (property facts block + language instruction +
task instruction), sends it with the shared factuality system prompt, and
parses the real response shape (including token usage for cost
estimation). List-returning methods (`GenerateCarouselCopyAsync`,
`GenerateThirtyDayCalendarAsync`) ask Gemini for a specific line-based
format and parse it back into structured items.

## Factuality (non-negotiable)

Every Gemini prompt includes this system instruction verbatim:

> "Use only the property information provided below. Never invent
> amenities, distances, schools, hospitals, metro stations, RERA
> information, prices, measurements, builders, legal status, or any other
> facts that are not explicitly given. If a detail is not supplied, simply
> omit it from your response - never guess, assume, or imply it."

The Mock provider enforces the same rule structurally: it only appends a
sentence/clause for a field (RERA, builder, furnishing, amenities,
possession date) when that field is non-null/non-empty on
`PropertyContentContext`. Pinned down by
`MockAiContentServiceTests.GeneratePropertyDescription_WithMinimalContext_NeverMentionsUnsuppliedFacts`
and `GenerateThirtyDayCalendar_WithNoAmenities_NeverMentionsAmenitySpotlight`.

## Indian real-estate content conventions

Both providers understand and use: BHK, ₹, Lakh, Crore (via the shared
`IndianCurrencyFormatter`, mirrored in Domain/backend and TypeScript/frontend),
Sq.Ft./Sq.Yd., RERA, Semi/Fully Furnished. Target geography defaults to
Ahmedabad/Gujarat per the product spec, driven by whatever the agent enters
per-property — nothing is hardcoded to a specific city beyond example data.

## Languages (Phase 6 — Language Engine)

**Status: implemented, tested end-to-end.**

`ContentLanguage` (`backend/RealEstateAI.Domain/Enums/ContentLanguage.cs`) —
`English | Gujarati | Hindi` — is the **single canonical representation**
of a language everywhere in the system: the database column, the API
contract, and every internal method signature. Nothing else in the
codebase represents a language as `"en"`, `"EN"`, `"english"`, or any other
ad-hoc string; anywhere a language arrives as free text (config, a future
raw-string API input), it goes through `ILanguageService.NormalizeLanguage`
to become one of these three values before anything else touches it.

### ILanguageService

`ILanguageService` / `LanguageService`
(`backend/RealEstateAI.Application/Common/Interfaces/ILanguageService.cs`,
`Infrastructure/Services/LanguageService.cs`) is the reusable lookup layer
other code goes through instead of hand-rolling its own language-name/
culture-code switch statement:

| Method | Purpose |
|---|---|
| `GetSupportedLanguages()` | The 3 languages with English name, native name, culture code — also what `GET /api/languages` returns. |
| `IsSupportedLanguage(string?)` | True if the string normalizes to a known language. |
| `GetLanguageName(ContentLanguage)` | English display name, e.g. `"Gujarati"`. |
| `GetNativeLanguageName(ContentLanguage)` | Native-script name, e.g. `"ગુજરાતી"`. |
| `NormalizeLanguage(string?)` | Parses enum names, ISO codes (`gu`), culture codes (`gu-IN`), or native names (`ગુજરાતી`), case-insensitively, into `ContentLanguage?` — `null` if unrecognized. |
| `GetCultureCode(ContentLanguage)` | `.NET`/BCP-47 culture code: `en-IN` / `gu-IN` / `hi-IN`. |

Registered as a singleton (stateless lookup table) and injected into
`MockAiContentService`, `GeminiAiContentService`, and `ContentController`.
Consumed for real, not just as an unused parameter: both AI providers use
`GetCultureCode` so a possession date renders as **"જૂન 2027"** / **"जून
2027"** in Gujarati/Hindi output instead of always "June 2027" — verified
this actually works (.NET's ICU globalization on Linux supports `gu-IN`/
`hi-IN` natively) before wiring it in, and it was a real bug in the Phase 5
implementation until this phase. `GeminiAiContentService`'s language-name
prompt text and `PropertiesController`'s validation (see [API.md](API.md))
both source names from here instead of duplicating the list.

### Every per-property asset generates natively per language

`Description`, `ShortDescription`, `SeoDescription`, `InstagramCaption`,
`FacebookPost`, `WhatsAppMessage`, `Carousel`, `ReelScript` are generated
**natively** in each language directly from the property facts — not
machine-translated from an English "source of truth" — so each language's
phrasing is authored on its own terms rather than risking translation
artifacts. `ContentCalendar` is the one exception: generated once in
English only (see "Content generation orchestration" below).

### Frontend language architecture

The frontend has **two separate, intentionally-independent** language
concerns — conflating them was a real risk this phase had to design around
explicitly:

1. **UI chrome language** (`frontend/.../core/services/language.service.ts`)
   — which language navigation, buttons, and labels render in. A signal-based
   `LanguageService`, persisted to `localStorage` (`rea_ui_language`),
   exposing `t(key)` for lookups against a flat, typed dictionary
   (`core/i18n/translations.ts`) — `Record<ContentLanguage, Record<TranslationKey, string>>`,
   where `TranslationKey = keyof typeof EN`. That typing means **the
   TypeScript compiler itself rejects a build if the Gujarati or Hindi
   dictionary is missing a key the English one has** — translation
   completeness is enforced at compile time, not by convention. Switching
   this language **never** makes an API call or touches generated content
   — pure client-side state, applied instantly.
2. **Marketing content language** (already existed from Phase 5 —
   `MarketingContentComponent`'s language tabs) — which language of
   *AI-generated* copy is displayed for a property. This is `ContentLanguage`
   data that came from the backend, not UI chrome.

A deliberately lightweight approach (flat key→string maps, no ngx-translate
or Angular's built-in `$localize` compile-time i18n) — justified for a
fixed 3-language V1; see "Adding a future language" below for the cost of
outgrowing it.

`app-header` (`shared/app-header/`) carries the global `app-language-selector`
(`shared/language-selector/`) — native-script buttons (`English` / `ગુજરાતી`
/ `हिन्दी`, never the English words "Gujarati"/"Hindi" as the only label) —
on every authenticated page (Dashboard, Properties list/detail/form).
Login/Register show the bare selector (no session to render a full header
around) so an agent can view the auth pages in their language too.

`core/utils/property-labels.ts` is the parallel fix for a bug this phase's
inspection step found: property enum values (`SemiFurnished`,
`IndependentHouse`, `UnderOffer`) were being interpolated directly into
`property-detail`/`property-list`/`property-form` templates, showing raw
internal casing to users. `formatPropertyType`/`formatTransactionType`/
`formatFurnishing`/`formatPropertyStatus` are the centralized display-name
mappings every template now goes through instead.

### Adding a future language

1. Add the value to `ContentLanguage` (Domain) and `SupportedLanguage`
   (frontend `content.models.ts`) — one canonical enum, both sides.
2. Add its row to `LanguageService.Supported` and its aliases to `Aliases`
   (backend), and a case to `LANGUAGE_LABELS` (frontend).
3. Add the language's object to `TRANSLATIONS` in `translations.ts` — the
   compiler will refuse to build until every `TranslationKey` has a value.
4. Add phrase mappings to `PropertyPhrases.cs` (Mock provider) for the new
   language's property-type/furnishing/etc. vocabulary.
5. No `IAiContentService` interface changes needed — every method already
   takes `ContentLanguage` generically; Gemini in particular needs no code
   changes at all (`LanguageInstruction`/`LanguageName` already read from
   `ILanguageService`).
6. A new EF Core migration is **not** needed — `ContentLanguage` is stored
   as its string name (`HasConversion<string>()`), so a new enum member is
   just a new possible value in an existing column.

## Content generation orchestration

`IPropertyMarketingContentService` / `PropertyMarketingContentService`
(`backend/RealEstateAI.Infrastructure/Services/PropertyMarketingContentService.cs`)
turns `IAiContentService` calls into persisted `MarketingAsset` (+
`ContentItem` for structured Carousel/Calendar assets) rows, logging every
attempt — success or failure — to `AiGeneration`.

- **"Market This Property" generates 25 assets per property**: 8 asset
  types × 3 languages (24) + 1 English-only `ContentCalendar`. A 30-day
  calendar translated three ways over would be 90 near-duplicate rows for
  a scheduling artifact, not customer-facing per-language copy — so it's
  English-only by design.
- **Upsert, not append.** Calling generate again for a property updates
  the existing `MarketingAsset` row per (property, asset type, language)
  rather than creating duplicates — the frontend's "Regenerate all" and
  repeated "Market This Property" clicks stay idempotent.
- **The calendar is generated at most once per property, not once per
  call.** `MarketingJobWorker` (Phase 7 — see below) calls `generate`
  once per language in sequence, so it can report real per-language
  progress; without this guard, the English-only calendar would be
  needlessly regenerated on every call. It now regenerates only when
  English is among the languages requested that call, or when it doesn't
  exist yet.
- **A failure generating one asset never aborts the batch.** Each asset's
  own `Status` (`Queued | Processing | Completed | Failed`) and
  `ErrorMessage` reflect its own outcome; `GenerateAsync` itself still
  returns success with the full set of results. Verified by
  `ContentGenerationFailureTests`, which injects a provider that always
  throws and confirms every asset comes back `Failed` with a message,
  never an unhandled exception. This is a different, narrower kind of
  failure than a `MarketingJob` itself failing - see "Marketing Job
  Engine" below for that distinction.
- **Called directly by the API, and by the background worker.**
  `ContentController`'s `/content/generate` endpoint still calls this
  service directly and synchronously (instant with Mock, so fine for
  manual/API use or regenerating a single asset); `MarketingJobWorker`
  calls the exact same service for the orchestrated "Market This
  Property" flow. No generation logic is duplicated between the two.

## Marketing Job Engine (Phase 7)

**Status: implemented, tested end-to-end.** "✨ Market This Property" no
longer makes the HTTP request wait for generation - it creates a
`MarketingJob`, returns immediately, and a background worker does the
actual work while the frontend polls for progress.

```
HTTP request                 (POST /api/properties/{id}/marketing-jobs)
    ↓
MarketingJobsController      (org-scoped, never trusts a client-supplied org/user id)
    ↓
IMarketingJobService         (create-or-reuse, then enqueue)
    ↓
IMarketingJobQueue           (in-process, bounded)
    ↓
MarketingJobWorker           (BackgroundService, one instance, sequential)
    ↓
IPropertyMarketingContentService   (the exact same Phase 5 service - see above)
    ↓
MarketingAsset / ContentItem / AiGeneration   (persistence, unchanged from Phase 5)
```

### Domain model

`MarketingJob` (`backend/RealEstateAI.Domain/Entities/MarketingJob.cs`):
`Id`, `PropertyId`, `OrganizationId` (both real FKs, cascade-deleted with
the property, same pattern as `MarketingAsset`), `CreatedByUserId` (a bare
Guid, no FK - same "survive deletion" reasoning as `AiGeneration`'s soft
references), `Status` (`MarketingJobStatus`), `CurrentStep`
(`MarketingJobStep?`), `ProgressPercentage`, `RequestedLanguagesCsv`
(comma-separated `ContentLanguage` names; `null` = the default set),
`StartedAt`/`CompletedAt`/`FailedAt`, `ErrorMessage`, `RetryCount`.

`MarketingJobStatus`: `Queued | Processing | Completed | Failed |
Cancelled`. `MarketingJobStep` is a **forward-looking** vocabulary -
`Preparing | GeneratingContent | PreparingImages | GeneratingPoster |
GeneratingCarousel | GeneratingBrochure | GeneratingReel | Finalizing` -
but Phase 7's worker only ever sets `Preparing`, `GeneratingContent`, or
`Finalizing`. The image/poster/carousel/brochure/reel steps exist as enum
members so later phases don't need a breaking API/DB change to add them,
but are never reported as a job's current or completed step until those
phases actually implement the work - a job never claims progress on work
that didn't happen.

### Real progress, not a fake timer

Progress advances only after real work finishes:

| Point | Progress |
|---|---|
| `Queued` | 0% |
| `Preparing` (property loaded, job marked `Processing`) | 10% |
| After each requested language's content is actually generated | `10 + (80/N) × i` for language `i` of `N` |
| `Finalizing` | 90% |
| `Completed` | 100% |

For the default 3 languages that's roughly 10% → 33% → 57% → 80% → 90% →
100%, each step gated on a real `IPropertyMarketingContentService.GenerateAsync`
call actually returning. There is no `setInterval`/timer-based progress
anywhere in this pipeline.

### Duplicate job behavior (idempotency)

`IMarketingJobService.CreateJobAsync` checks for an existing `Queued` or
`Processing` job on the same property first, and returns that job instead
of creating a new one if found - repeated "Market This Property" clicks
(or a slow network causing the user to click twice) never pile up
duplicate jobs. A property with a `Completed`/`Failed`/`Cancelled` most
recent job gets a fresh new job on the next click, as expected. Verified
by `Create_CalledTwiceInQuickSuccession_ReturnsTheSameJob`.

### Queue and worker (in-process, not durable)

`IMarketingJobQueue` / `MarketingJobQueue`
(`backend/RealEstateAI.Infrastructure/Jobs/`) is a `System.Threading.Channels`
bounded channel (capacity 200), **not** RabbitMQ/Kafka/Redis/Hangfire - no
external broker, matching the project's "prefer simple architecture" rule.
`TryEnqueue` never blocks; if the queue is genuinely full it returns
`false` immediately rather than accumulating unbounded memory, and
`CreateJobAsync` surfaces that as a clean `503` rather than a stuck row
(see below).

**Known V1 limitation, deliberately not solved here:** this queue is
in-memory. A `Queued` or `Processing` job does **not** survive an
application restart/deploy - there's no persistence/replay of the channel
across a process boundary. A job stuck mid-flight from a restart has no
automatic recovery; it would need to be manually retried (once retry
support exists for non-`Failed` states) or the user re-clicks "Market This
Property" to get a fresh job. This is an accepted, documented limitation
for V1, not something silently pretended away - a durable queue is real
infrastructure to add later if throughput/reliability needs outgrow it.

`MarketingJobWorker` (`BackgroundService`) is the **single** consumer,
registered exactly once (`AddHostedService<MarketingJobWorker>()`),
processing the queue strictly sequentially in one `await foreach` loop.
That sequential-single-worker design is what actually prevents two workers
racing on the same job - not any locking inside `MarketingJobService`.
Scaling to concurrent job execution later requires either multiple worker
instances *with* real per-job locking added, or a durable queue with lease
semantics; not attempted here.

**A real concurrency bug found via testing, not hypothetical:** the
worker holds one `DbContext` scope for a job's *entire* execution
(`StartJobAsync` → `UpdateProgressAsync` × N → `CompleteJobAsync`). EF
Core's identity map caches the tracked `MarketingJob` entity after the
first read within that scope, so a concurrent `Cancel` request (a
*different* request, with its *own* `DbContext`) writing `Status =
Cancelled` to the database was invisible to the worker's stale in-memory
copy - the worker's own final `CompleteJobAsync` write clobbered the
cancellation back to `Completed`. `IApplicationDbContext.ClearTracking()`
(wraps `ChangeTracker.Clear()`) is called at the start of every
worker-facing method to force a fresh read every time. Caught by
`Cancel_QueuedOrProcessingJob_SetsCancelledAndStopsProgressing` failing
intermittently before the fix, passing consistently after.

### Failure handling and retries

A job-level failure (an actual unhandled exception from
`IPropertyMarketingContentService.GenerateAsync`, or the property having
been deleted mid-flight) is caught at two layers - inside
`ExecuteJobAsync`'s own try/catch, and a second outer catch around the
whole worker loop iteration - so one job's crash can never take the
worker loop down with it (verified by
`Worker_SurvivesAJobCrash_AndStillProcessesTheNextJob`, which crashes one
job and confirms a second job for a different property still gets picked
up and run). The stored/returned `ErrorMessage` is always a fixed, generic
string ("Marketing content generation failed. Please try again.") - the
real exception's type, message, and stack trace never reach the database
or the API response; verified by
`Job_WhenContentServiceThrows_EndsUpFailedWithSafeGenericMessage`
asserting the stored message excludes the real exception text entirely.

Retry (`POST /api/marketing-jobs/{id}/retry`) only applies to a `Failed`
job, resets it to `Queued` in place (same job ID, `RetryCount` incremented),
and re-enqueues it - capped at 3 retries
(`MarketingJobService.MaxRetries`) to avoid an infinite retry loop; a 4th
attempt returns a clean error instead.

### Real-time contract (backend-complete; frontend uses polling in V1)

`MarketingJobHub` (`backend/RealEstateAI.Infrastructure/RealTime/`) is a
real SignalR hub mapped at `/hubs/marketing-jobs`, `[Authorize]`-protected,
with `JoinPropertyGroup`/`LeavePropertyGroup` methods; `IMarketingJobNotifier`
broadcasts a `"JobUpdated"` event (the same `MarketingJobDto` shape the
REST API returns) to a property's group on every status/progress change.
JWT auth for the hub's WebSocket/SSE connection (which can't set an
`Authorization` header) is handled via `?access_token=` query string,
accepted **only** for paths under `/hubs` (see `Program.cs`'s
`OnMessageReceived` handler) - never for regular REST calls.

The Angular frontend does **not** use this SignalR connection yet - it
polls `GET /api/marketing-jobs/{id}` every 1.5s
(`marketing-content.component.ts`'s `pollJob`), a deliberate V1 scope
decision (a job typically finishes in well under a second with the Mock
provider, so polling is simple and sufficient) rather than a limitation of
the backend contract, which is complete and ready for a SignalR client to
attach to whenever a later phase wires it up.

## Cost tracking

Every AI call (success or failure) writes one `AiGeneration` row:
`Provider`, `Model`, `Operation`, `Language`, `Status`, `DurationMs`,
`EstimatedCost`, `ErrorMessage`, linked to the `Property` and
`MarketingAsset` it was for. Mock always reports `EstimatedCost = 0`;
Gemini estimates cost from the response's token usage metadata × a
configurable per-1K-token rate (`Ai:Gemini:EstimatedCostPer1KTokens`) —
approximate, not exact billing. This is the foundation
[BILLING.md](BILLING.md)'s credit system will meter against; it does not
itself enforce or deduct credits yet.

## Environment variables

| Variable | Purpose | Default |
|---|---|---|
| `AI_PROVIDER` (`Ai:Provider`) | `Mock` \| `Gemini` | `Mock` |
| `GEMINI_API_KEY` | Gemini API key. Absence ⇒ Mock is used regardless of `AI_PROVIDER`. | *(empty)* |

See `.env.example` for the full list including `Ai:Gemini:Model`,
`BaseUrl`, `TimeoutSeconds`, and `EstimatedCostPer1KTokens`.
