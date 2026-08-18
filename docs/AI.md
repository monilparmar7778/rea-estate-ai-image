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

A system prompt is an *instruction*, not a *guarantee* - a real LLM can
still deviate from it. Phase 23 (below) adds a second, independent,
deterministic check on the actual output, specifically because prompting
alone isn't provable.

## AI Factuality/Safety (Phase 23) - output-side enforcement

`IContentSafetyValidator` (`Infrastructure/Ai/ContentSafetyValidator.cs`)
runs on every real piece of AI-generated text - the single `Text` for a
simple asset, or every `Item.Content` for a structured one
(Carousel/ContentCalendar) - immediately after generation, before the
asset is ever saved as `Completed`. It is deterministic (no second AI
call) and checks three concrete things:

1. **Unsupplied-fact leakage.** `PropertyContentContext` structurally has
   no field for school/hospital/metro/mall/highway/airport proximity -
   there's nowhere for that information to have come from. Any mention of
   one of those terms (English, Gujarati, or Hindi) is therefore provably
   invented, not merely suspicious.
2. **Unverifiable legal/financial claims.** Phrases like "guaranteed
   return", "bank loan approved", or "Vastu compliant" - the kind of
   claim Indian real-estate advertising rules (the RERA Act's
   restrictions on misleading ads, ASCI's real-estate code) specifically
   flag as needing a documented, verified basis, which generated copy
   never has.
3. **RERA number mismatch or invention.** If the generated text quotes an
   RERA-shaped registration number, it must exactly match
   `context.ReraNumber` - and if no RERA number was supplied at all,
   quoting *any* RERA-shaped number is itself a violation. (A real bug
   was caught and fixed here during development: an early version of the
   matching regex anchored on the literal word "RERA", which broke on a
   real RERA number that itself contains "RERA" as a substring, e.g.
   `GJ/RERA/AHD/1234` - it only captured the tail `/AHD/1234`, producing
   a false mismatch against Mock's own correctly-quoted number. Fixed by
   matching the whole slash-delimited token and filtering for one that
   contains "RERA", not anchoring the match there.)

A violation fails the asset exactly like any other generation failure -
`Failed` status, a safe validator-provided `ErrorMessage` (never the raw
unsafe text), and a full credit refund via the same
`RefundIfReservedAsync` path every other failure uses. Nothing unsafe is
ever silently shown to the agent or billed for.

Tested at two levels: `ContentSafetyValidatorTests` (13 unit tests, pure
rule logic) and `ContentSafetyTests` (one end-to-end integration test,
`UnsafeAiWebApplicationFactory` swapping in an `IAiContentService` whose
"successful" response deliberately violates the rules, proving the real
generate endpoint rejects it, refunds credits, and leaves the
independent Poster/Carousel/Brochure/Reel renderers - which never call
`IAiContentService` - unaffected).

**Known limitation, honestly scoped:** no external content-moderation API
(e.g. a hosted profanity/toxicity classifier) is integrated - this
environment has no such credential, and marketing copy from an LLM
following a professional system prompt is a low-risk surface for that
specific concern relative to the factuality/legal-claim risks above,
which is where this phase focused its real engineering effort instead of
adding a token/theatrical blocklist.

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

- **"Market This Property" generates 37 assets per property**: 12 asset
  types × 3 languages (36, including Phase 9's `Poster`, Phase 10's
  `CarouselImages`, Phase 11's `Brochure`, and Phase 12's `ReelVideo`) + 1
  English-only `ContentCalendar`. A 30-day calendar translated three ways
  over would be 90 near-duplicate rows for a scheduling artifact, not
  customer-facing per-language copy — so it's English-only by design.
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

**A real concurrency bug found via testing, not hypothetical - and fixed
twice, because the first fix wasn't actually sufficient.** The worker
holds one `DbContext` scope for a job's *entire* execution (`StartJobAsync`
→ `UpdateProgressAsync` × N → `CompleteJobAsync`).

Phase 7's first diagnosis: EF Core's identity map caches the tracked
`MarketingJob` entity after the first read within that scope, so a
concurrent `Cancel` request (a *different* request, with its *own*
`DbContext`) writing `Status = Cancelled` was invisible to the worker's
stale in-memory copy - the worker's own final `CompleteJobAsync` write
clobbered the cancellation back to `Completed`. The fix at the time was an
`IApplicationDbContext.ClearTracking()` helper (`ChangeTracker.Clear()`)
called at the start of every worker-facing method to force a fresh read.

That fix reduced the failure rate but **did not eliminate it** - Phase 8
surfaced it again as an intermittent full-suite flake
(`Cancel_QueuedOrProcessingJob_SetsCancelledAndStopsProgressing`, roughly
1 in 3 full-suite runs). Diagnosed properly this time with temporary
high-resolution timestamped logging around every read/write rather than
assumed fixed: `StartJobAsync`'s read and `CancelJobAsync`'s read landed
**within 5 microseconds of each other**, both saw `Queued` (neither write
had committed yet), and `StartJobAsync`'s subsequent `Processing` write
landed *after* Cancel's `Cancelled` write had already committed - silently
overwriting it. This is a classic read-then-write lost-update race, and
`ClearTracking()` never actually addressed it: it only prevents a *stale
cached* read within one long-lived `DbContext`; it does nothing when two
*different* `DbContext`s both read the row's current value concurrently,
before either has written.

The real fix: every worker-facing status transition
(`StartJobAsync`/`UpdateProgressAsync`/`CompleteJobAsync`/`FailJobAsync`)
and `CancelJobAsync` now use EF Core's `ExecuteUpdateAsync` - a single
`UPDATE ... WHERE Id = @id AND Status = @expectedStatus` statement Postgres
evaluates against the row's actual current state at execution time, with
no in-memory snapshot to go stale. `StartJobAsync` only transitions
`Queued → Processing` if the row is *still* `Queued`, checking the
affected-row count rather than a previously-read value;
`UpdateProgressAsync`/`CompleteJobAsync`/`FailJobAsync` only write if the
row is not `Cancelled`; `CancelJobAsync` only cancels a row that's still
`Queued`/`Processing`. This is a proper compare-and-swap, not a narrower
timing window - `ClearTracking()` was removed entirely (from both
`MarketingJobService` and `IApplicationDbContext`) since nothing needs it
anymore. Verified with 8 consecutive full-suite runs clean after the fix,
against roughly a 40-50% failure rate on the same runs before it.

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

## Image Enhancement (Phase 8)

**Status: implemented, tested end-to-end.** Every uploaded property photo
can be auto-enhanced; "Market This Property" now does this for all of a
property's photos automatically as part of its `PreparingImages` step
(previously a placeholder - see "Marketing Job Engine" above), and the
photo manager UI also exposes a per-photo Enhance/Retry button for
on-demand use outside a full job run.

### What "enhanced" means here (and why it isn't generative AI)

`IImageEnhancementService` / `AutoEnhanceImageEnhancementService`
(`backend/RealEstateAI.Infrastructure/Images/`) applies classic,
deterministic image-processing operators via SixLabors.ImageSharp -
auto-orient (respects EXIF rotation), a mild contrast/brightness/saturation
lift, and a light sharpen pass. Fixed constants, not learned/tuned per
photo, deliberately conservative so an already well-lit photo doesn't get
visibly over-processed.

This is **not** a generative AI model, and that's a deliberate choice, not
a missing feature: no image-generation AI credentials are available in this
environment, and a generative "enhancement" that can alter what's actually
in the photo would risk misrepresenting the property - the same factuality
principle that governs text content (see "Factuality" above) extends here.
An enhanced photo shows the same room, the same furniture, the same walls,
only better-corrected exposure/contrast/color. A future phase could add a
real generative provider behind the same `IImageEnhancementService`
interface (mirroring `IAiContentService`'s Mock/Gemini provider-selection
pattern) once that tradeoff is explicitly wanted and credentials exist; not
attempted here.

**Library licensing note:** pinned to SixLabors.ImageSharp **2.1.13**, the
final release still under the Apache 2.0 license - 3.x+ moved to a split
license requiring a paid commercial license above a revenue threshold,
which is a real business-model risk for a commercial SaaS product like this
one. 2.1.13 backports the fixes for the two CVEs present in the 2.1.9
baseline (crafted-image DoS issues, relevant since this pipeline decodes
untrusted uploads); `dotnet list package` reports it clean.

### Domain model

`PropertyImage` (extended in Phase 8): `ProcessedUrl` (already existed as a
placeholder field since Phase 4, now actually populated),
`ProcessedStorageKey` (the enhanced file's storage key, for deletion),
`EnhancementStatus` (`Queued | Processing | Completed | Failed` -
`ImageEnhancementStatus`, mirroring `MarketingAssetStatus`'s shape),
`EnhancementError` (always a safe, generic, pre-sanitized string, never a
raw exception/stack trace - same rule as `MarketingJob.ErrorMessage`), and
`EnhancedAt`.

Every `PropertyImageDto.Url` prefers the enhanced version once one exists
(`ProcessedUrl ?? OriginalUrl`) - this was already wired into
`PropertyService`'s DTO mapping back in Phase 4 as a forward-looking
placeholder; Phase 8 is what actually populates it. The property list
page's cover thumbnail selection (`ThumbnailUrl ?? ProcessedUrl ??
OriginalUrl`) was fixed in this phase too - it previously skipped straight
from the (always-null) thumbnail to the original, missing the
now-available enhanced version.

### How it runs

Two entry points share one implementation
(`PropertyImageService.EnhanceCoreAsync`):

- **Per-photo, on-demand:** `POST /api/properties/{propertyId}/images/{imageId}/enhance`
  - a real HTTP round trip a user can trigger directly from the photo
  manager (e.g. to retry a `Failed` photo), synchronous since the work
  itself is fast.
- **Bulk, as part of a marketing job:** `MarketingJobWorker` calls
  `IPropertyImageService.EnhancePropertyImagesAsync` for every photo not
  already `Completed` before it starts generating text content
  (`MarketingJobStep.PreparingImages`, now real - progress moves
  `Preparing(5%) → PreparingImages(15%) → GeneratingContent(15-90%) →
  Finalizing → Completed`, revised from Phase 7's `10% → 90%` range to make
  room for this step). A property with zero photos is a no-op here, not a
  failure - photos are optional, and many properties get marketed before
  any photo upload.

Both paths: open the original file via `IFileStorageService.OpenReadAsync`
(new in Phase 8 - the storage abstraction previously only supported
write/delete, not read-back), run it through `IImageEnhancementService`,
save the result, update the row, then delete the *previous* enhanced file
(if re-enhancing) only after the new one is safely persisted - never delete
before the replacement is confirmed saved.

**Re-enhancing is a fresh attempt, not a cached no-op** - matches
`IPropertyMarketingContentService`'s "regenerate" semantics (always re-does
the work) rather than `MarketingJob`'s "reuse the existing run" semantics,
since this is fast enough that retrying on-demand is reasonable UX. A
photo already `Completed` is skipped by the *bulk* worker path though (so
repeated "Market This Property" clicks don't redundantly reprocess
successfully-enhanced photos) - only the on-demand endpoint always re-runs.

### Failure handling

One photo failing decode/processing never aborts the batch - each photo's
own `EnhancementStatus`/`EnhancementError` reflects its own outcome, same
"a failure generating one asset never aborts the batch" rule as content
generation. The real exception (ImageSharp decoder internals, file paths)
never reaches the stored/returned error - always the fixed string "Image
enhancement failed. Please try again." Verified by
`Enhance_ForCorruptImageData_ReturnsFailedStatusWithSafeGenericMessage`,
which uploads bytes with a real JPEG signature (passes upload's
magic-byte check) but an undecodable body.

WEBP uploads are re-encoded as PNG for their enhanced variant (2.1.x's
Apache-licensed line has no WEBP encoder) - the caller always uses the
`ContentType` `IImageEnhancementService.EnhanceAsync` actually returns, not
an assumption that it matches the input.

## Poster Generator (Phase 9)

**Status: implemented, tested end-to-end.** "Market This Property" now
also renders a real poster image per language - the property's cover
photo (or a plain gradient if none exists yet) with a price/BHK/location
text overlay - not the text-only copy Phase 5 covered.

### Why classic rendering, not a generative model

Same reasoning as Phase 8's image enhancement: no image-generation AI
credentials are available in this environment, and a generative poster
could misrepresent the property (invent a view, change the room, alter
what's actually there) - the same factuality principle governing AI text
content. `IPosterRenderingService` composites a real photo with real
property facts via classic image drawing (SixLabors.ImageSharp.Drawing) -
every value on the poster comes from `PropertyContentContext`, the same
factuality-enforcing context type `IAiContentService` uses. A future phase
could add a generative provider behind the same interface once that
tradeoff is explicitly wanted; not attempted here.

### Rendering `IPosterRenderingService` / `PosterRenderingService`
(`backend/RealEstateAI.Infrastructure/Images/PosterRenderingService.cs`)

A 1080x1350 (4:5, Instagram-portrait-friendly) JPEG: the property's cover
photo - preferring the Phase 8 enhanced version, same "prefer processed"
rule as everywhere else it's used - resized/cropped to fill the frame, a
bottom gradient overlay for text legibility, an orange transaction badge
("For Sale"/"For Rent"/"For Lease", localized), and a text block
(BHK + property type, price, locality/city + area). A property with no
photo uploaded yet still gets a real, complete poster - a rendered
gradient background, never a fake placeholder photo or a failure just for
lacking one.

Every Gujarati/Hindi phrase on the poster (property type, transaction
verb, area unit) comes from `PropertyPhrases` - the exact same per-language
vocabulary `MockAiContentService` uses for its templated text - not a
second, divergent translation source. Price uses `IndianCurrencyFormatter`
unchanged in every language (₹95 Lakh stays Latin-script/digits, matching
how "BHK" itself stays untranslated even inside Gujarati/Hindi sentences
elsewhere in the product - see the Mock provider's own example output
above).

**Font rendering - a real environment constraint, checked before
building on it, not assumed.** This VPS has no system fonts with
Gujarati/Devanagari glyphs (`fc-list` found none - not even `fc-list`
itself was installed). Three Noto fonts (Latin, Gujarati, Devanagari - SIL
Open Font License, free to embed commercially) are bundled in
`Infrastructure/Assets/Fonts/` and copied to the build output, loaded once
in `PosterRenderingService`'s static constructor. Verified empirically
(not assumed) that `SixLabors.Fonts` can load and correctly shape these
*variable* fonts (including Devanagari conjunct ligatures) before adopting
this approach - see the git history's font-rendering experiment.

**Library licensing note**, same reasoning as Phase 8: `SixLabors.
ImageSharp.Drawing` and `SixLabors.Fonts` are pinned to **1.0.0** - not a
later 2.x/3.x release, which depend on ImageSharp core 3.x+ (the
split-licensed line); 1.0.0 is the newest release of each still compatible
with the Apache-2.0-licensed ImageSharp core 2.1.13 this project already
depends on.

### Orchestration - folded into the existing content pipeline, not a
parallel one

`Poster` was added to `MarketingAssetType` and to
`PropertyMarketingContentService`'s existing `PerLanguageAssetTypes` list -
it's just a 9th per-language asset type now, generated/regenerated/listed/
deleted through the exact same `MarketingAsset` rows and
`/api/properties/{id}/content/*` / `/api/content/{id}` endpoints as every
other asset type, with `FileUrl` populated instead of `TextContent`
(`FileUrl` existed as an unused placeholder field since Phase 5, same
pattern as `ProcessedUrl` before Phase 8). This means "Market This
Property" now produces **28 assets per property** (9 types × 3 languages +
1 English-only calendar), up from Phase 7's 25 - and required no new API
endpoints, no `MarketingJobWorker` changes, and no separate orchestration
service: it rides along inside the same per-language
`IPropertyMarketingContentService.GenerateAsync` call the worker's
`GeneratingContent` step already makes.

Posters don't call `IAiContentService` at all, so an AI provider outage
has zero effect on them - verified by
`ContentGenerationFailureTests.Generate_WhenAiProviderThrows_...`, which
confirms every AI-text asset fails while the Poster for the same call
still completes normally. For the same reason, no `AiGeneration` audit row
is logged for a poster (that table is specifically the AI-provider cost/
audit trail; a deterministic renderer has no provider or cost to track).

### Failure handling

One photo/poster failing never aborts the batch - the same "a failure
generating one asset never aborts the batch" rule as everything else in
this service. Failure messages are sanitized (a fixed generic string,
never the raw exception) - stricter than the AI text path's `ex.Message`
truncation above it, since image decode/render errors are more likely to
leak internal detail (file paths, codec internals) than an AI provider's
error text. Verified by
`Generate_WithCorruptCoverPhoto_FailsOnlyThePosterWithASafeGenericMessage`.

## Instagram Carousel Generator (Phase 10)

**Status: implemented, tested end-to-end.** "Market This Property" also
renders a real 5-slide Instagram carousel per language - `ICarouselRenderingService`
/ `CarouselRenderingService` (`backend/RealEstateAI.Infrastructure/Images/`),
sharing `PosterFonts` (the same bundled Noto fonts) and the same "classic
rendering, not generative AI" reasoning as the Poster Generator above.

### Why a new asset type, not a change to the existing `Carousel`

`MarketingAssetType.Carousel` already existed (Phase 5) - it's the slide
**caption text** (`GenerateCarouselCopyAsync`), stored as `ContentItem`
rows with `Content` holding each slide's copy. Phase 10 needed real
**images**, not more text, so it's a separate type,
`CarouselImages` (`MarketingAssetType.CarouselImages`), rather than
repurposing or breaking the existing one - the frontend's "Carousel
Captions" (text) and "Instagram Carousel" (rendered slides) are shown as
two distinct assets, which is also how an agent would actually use them
(captions go in the post text, images go in the post itself).

### Slide layout (fixed at 5 slides, square 1080x1080)

1. Hero - transaction badge + BHK/property-type headline, first available
   photo as background.
2. Price + area, second available photo.
3. Locality/city, third available photo.
4. Amenities (if any) or the headline again, fourth available photo.
5. A closing CTA slide ("Contact us today to schedule a site visit." +
   price) - deliberately always a solid gradient background, never a
   photo, for a clean consistent close (matches how real carousel posts
   end).

Each slide falls back to a real rendered gradient background (same
technique as Poster's no-cover-photo fallback) whenever a photo isn't
available for that slot - a property with 0-1 photos still gets a
complete, real 5-slide carousel, never a partial or fake result.

**A slide-specific resilience beyond Poster's:** a single photo failing to
decode degrades *only that slide* to its gradient fallback -
`CarouselRenderingService` catches the decode exception per-photo
internally - rather than failing the whole `CarouselImages` asset the way
one bad cover photo fails the single-image `Poster`. Verified by
`Generate_WithCorruptCoverPhoto_FailsOnlyThePosterWithASafeGenericMessage`,
which (despite its name, kept for the original Poster-specific assertion)
now also asserts `CarouselImages` completes normally with all 5 slides
despite the same corrupt cover photo Poster fails on.

**A real layout bug found via live rendering, not caught by any unit
test:** the closing CTA slide's longer localized sentence can wrap to two
lines; a first version positioned the price text at a fixed offset below
the headline, which visually overlapped the second wrapped line. Fixed by
measuring the headline's actual rendered height (`TextMeasurer.MeasureSize`
with the same wrapping options) and positioning the price relative to
that, not a guessed fixed gap - this is why the poster smoke-tests in this
project's history include visually inspecting the actual rendered output,
not just asserting the HTTP call succeeded.

### Storage: multiple files on one asset, via `ContentItem`, not a new table

Each slide is saved via `IFileStorageService.SaveAsync` and stored as a
`ContentItem` (`SequenceNumber` = slide index 0-4, `Content` = the slide's
file URL) - the same structural reuse `ContentItem` already provides for
Carousel's caption text and the content calendar's days, rather than a
parallel "multiple files per asset" schema. `MarketingAssetDto.fileUrl`
stays null for `CarouselImages` (unlike `Poster`, which is a single file);
the slide URLs live in `items` instead.

### Orchestration and failure handling

Folded into `PropertyMarketingContentService`'s existing
`PerLanguageAssetTypes` list exactly like `Poster` - a 10th per-language
asset type, no new API endpoints, no `MarketingJobWorker` changes.
"Market This Property" now produces 31 assets per property (10 types ×
3 languages + 1 English-only calendar), up from Phase 9's 28 - see Phase
11 below for the further update to 34 with `Brochure` added.
Doesn't call `IAiContentService`, so an AI provider outage has no effect
on it (same as Poster); failure messages are sanitized (a fixed generic
string, never the raw exception).

## Brochure PDF (Phase 11)

**Status: implemented, tested end-to-end.** "Market This Property" also
renders a real, downloadable 2-page A4 brochure PDF per language - a cover
page (photo + headline + price) and a details page (property facts,
amenities, description, contact) - not an HTML file with a `.pdf`
extension pretending to be one; verified via `pdftotext`/`pdftoppm`
against the actual rendered output, and every test that checks a brochure
downloads it and asserts the real `%PDF-` magic bytes.

### Library choice and why

`PDFsharp` (MIT licensed - no revenue-tier restriction, unlike the
SixLabors split license governing the image renderers above), native
.NET 8 target. Verified before adopting it that it can embed the bundled
Noto fonts (via a custom `IFontResolver`) and draw JPEG images.

### A real, two-layer bug found via live rendering (not caught by any unit test)

1. **Complex-script (Indic) shaping.** `XGraphics.DrawString` maps each
   Unicode codepoint to a glyph without applying the font's GSUB/GPOS
   reordering rules Devanagari/Gujarati require (e.g. a pre-base vowel
   sign must render *before* its consonant, even though it's encoded
   *after* it). The PDF's extractable text layer was always correct
   (verified with `pdftotext`), but the *rendered glyphs* were visibly
   wrong for affected words. **Fix:** Gujarati/Hindi text is rasterized
   via the same ImageSharp/SixLabors.Fonts renderer already verified
   correct for Poster/CarouselImages, and embedded into the PDF as a PNG,
   instead of drawn as native PDF text (`BrochureRenderingService.DrawText`).
   English text still uses native PDF text (Latin has no reordering
   issue, confirmed correct), so English brochures keep selectable/
   searchable text; Gujarati/Hindi brochures trade that property for
   correct rendering - a deliberate, documented tradeoff.
2. **Known remaining limitation, disclosed rather than chased indefinitely:**
   even after the fix above, some specific Devanagari conjunct/ligature
   clusters formed with a virama (् - e.g. "र्" + a following consonant,
   as in "प्रॉपर्टी") don't always shape perfectly under
   `SixLabors.Fonts` 1.0.0 - a narrower, less severe residual issue than
   the pervasive vowel-reordering bug the fix above resolves, verified via
   `pdftoppm`-rendered output during development. Achieving full
   HarfBuzz-quality Indic shaping would require either a newer
   `SixLabors.Fonts` release (which pulls in the split-licensed
   ImageSharp 3.x core, the exact tradeoff already rejected for Poster/
   CarouselImages) or a different text-shaping stack entirely - out of
   proportion to fix further for V1. Most Devanagari/Gujarati text renders
   correctly; this is a disclosed, narrower gap, not a silently-accepted
   broken feature.

### Content and layout

Cover page: cover photo (preferring the Phase 8 enhanced version) resized
to fill, or a real rendered gradient if none exists yet (same fallback
rule as Poster/CarouselImages) - transaction badge, BHK/property-type
headline, price (`IndianCurrencyFormatter`, Latin/digits regardless of
language, same rule as everywhere else), locality/city. Details page:
labeled property facts (area, BHK, furnishing, possession, RERA, builder -
each only shown when the underlying field is actually set, never
invented), amenities, and `Property.Description` - the agent's own
free-text field, not the AI-generated `MarketingAsset` text, so this
renderer has no ordering dependency on another asset having already been
generated this call (self-contained, like every other renderer here) -
and a footer: "Listed by {Organization.Name}", the caller's real,
authenticated organization, never a fabricated agent.

### Resilience and failure handling

A cover photo that fails to decode falls back to the gradient cover page
rather than failing the whole brochure (`NormalizeToJpegAsync` catches the
decode exception and returns null) - the same per-photo resilience
`CarouselImages` has, stronger than `Poster`'s hard failure on a bad cover.
Verified by the corrupt-cover-photo test asserting Brochure still
completes while Poster fails. Failure messages are sanitized (a fixed
generic string, never the raw exception).

### A second real bug found via testing: file storage path resolution

`LocalFileStorageService` resolved a relative `Storage:LocalBasePath`
against the *process's current working directory*, while
`Program.cs`'s `app.UseStaticFiles` (which serves those files back out at
`/uploads`) correctly resolves it against `IHostEnvironment.ContentRootPath`.
Those only coincided by chance when the API happens to be launched with
its CWD set to its own project directory (true for `dotnet run` from
`RealEstateAI.Api/`, false for the integration test host, whose CWD is
`RealEstateAI.Tests/bin/.../` - and potentially false for other real
deployment setups too, e.g. a systemd unit or container `ENTRYPOINT`
that doesn't set `WorkingDirectory`). No earlier test had actually
round-tripped a file through `GET /uploads/...` to catch this - Phase 11's
brochure test was the first to fetch a stored file back and assert on the
response, immediately surfacing a 404. Fixed by rooting
`LocalFileStorageService` against `ContentRootPath` too, matching
`Program.cs` exactly - a real production correctness fix, not brochure-
specific, that happened to only be caught now. See
[STORAGE.md](STORAGE.md).

### Orchestration

Folded into the same `PerLanguageAssetTypes` list - an 11th per-language
asset type. "Market This Property" now produces 34 assets per property
(11 types × 3 languages + 1 English-only calendar), up from Phase 10's 31
- see Phase 12 below for the further update to 37 with `ReelVideo` added.

## Reel Video Generator (Phase 12)

**Status: implemented, tested end-to-end.** "Market This Property" also
renders a real, downloadable short vertical (1080x1920, Instagram-Reels-
friendly) MP4 per language - a photo slideshow with crossfade transitions
and a price/BHK/location text overlay - not a fake video or a renamed
image; verified via `ffprobe` against the actual rendered output (real
H.264 video + AAC audio streams, correct dimensions/duration) and every
test that checks a reel downloads it and confirms the real `ftyp` box
every MP4 container starts with.

### Why `ffmpeg` as an external CLI dependency, not a bundled .NET library

Video encoding is a fundamentally different kind of problem than the
image/PDF rendering above - there's no equivalent of "a pure-managed,
Apache/MIT-licensed .NET library" for real H.264/AAC encoding.
`ReelRenderingService` shells out to the system `ffmpeg` binary via
`System.Diagnostics.Process` instead. This is a real, deliberate
production dependency, not a workaround: `ffmpeg` must be installed on
whatever host runs the Api process (`apt-get install ffmpeg` on this dev
VPS - see [DEVELOPMENT.md](DEVELOPMENT.md) and [DEPLOYMENT.md](DEPLOYMENT.md)
for the corresponding gap in the not-yet-updated Docker image). Invoking
`ffmpeg` as a separate CLI process (rather than linking against its
libav* libraries from a compiled binary) is the standard approach exactly
because it doesn't create the GPL-linking obligations that statically or
dynamically linking against `ffmpeg`'s libraries would.

### What actually gets rendered

Up to 5 of the property's photos (best-available/enhanced preferred, in
display order), each shown for 3.5s with a 0.5s crossfade into the next -
resized/cropped to fill the frame, same "cover" fit as every other
renderer. A property with 0 usable photos still gets a real, complete
single-scene video (a rendered gradient background), never a failure just
for lacking photos - the exact same fallback rule as Poster/CarouselImages/
Brochure. The text overlay (BHK/property-type headline, price, locality/
city) is composited on top of the whole video via ffmpeg's `overlay`
filter, silent audio is added via ffmpeg's `anullsrc` (some platforms
expect an audio stream to be present) via `-c:a aac`.

**A real bug found and fixed via live rendering, not assumed correct:**
an early version added a Ken Burns zoom effect (`zoompan`) to each scene,
which produced a video with the wrong total duration (frames were being
dropped) - `zoompan`'s frame-count semantics interact badly with a looped
static-image input in a way that isn't obvious from the filter's
documentation alone. Verified via `ffprobe`, not assumed; the zoom effect
was dropped in favor of a plain scale/crop/crossfade pipeline, which
reliably produces the exact requested duration every time - a clean,
correct video without gratuitous zoom is a better outcome than a subtly
broken one with it.

### Text overlay reuses the already-solved shaping problem, doesn't repeat it

ffmpeg's own `drawtext` filter has the same lack-of-complex-script-shaping
problem `PDFsharp`'s `DrawString` had (see "Brochure PDF" above) - it maps
codepoints to glyphs without applying Devanagari/Gujarati GSUB/GPOS
reordering rules. Rather than rediscovering that bug in a new context,
the text overlay is rendered as a transparent PNG via the same
ImageSharp/SixLabors.Fonts pipeline already verified correct for
Poster/CarouselImages/Brochure, then composited onto the video via
ffmpeg's `overlay` filter - `drawtext` is never used.

### Safe temporary file handling

Every ffmpeg input (photos, the gradient fallback, the overlay PNG) and
output live in their own per-call, GUID-named directory under the OS temp
path (`Path.GetTempPath()`), always deleted in a `finally` block whether
rendering succeeds or fails - never left behind, never shared across
concurrent calls (the single-worker sequential design means there's no
concurrency to share across anyway, but the isolation holds regardless).

### Resilience, timeouts, and failure handling

A single bad photo is skipped (not decoded, simply not included as a
scene) rather than failing the whole video - if *every* provided photo is
unusable, the renderer falls back to the same single gradient-scene
video the zero-photo case produces, rather than failing. The `ffmpeg`
process is given a 90-second timeout (`Process.WaitForExitAsync` against
a linked, timeout-bound `CancellationTokenSource`); a process that
exceeds it is killed (`Process.Kill(entireProcessTree: true)`) and the
job/asset fails cleanly rather than hanging the worker indefinitely.
`ffmpeg`'s own stderr is included in the exception used internally for
logging, but - same rule as every other renderer - never reaches the
stored/returned `MarketingAsset.ErrorMessage`, which is always the fixed
generic string. Doesn't call `IAiContentService`, so an AI provider
outage has no effect on it.

### Orchestration

Folded into the same `PerLanguageAssetTypes` list - a 12th per-language
asset type, no new API endpoints, no `MarketingJobWorker` changes.
"Market This Property" now produces **37 assets per property** (12 types
× 3 languages + 1 English-only calendar), up from Phase 11's 34.

## Unified Marketing Kit (Phase 13)

Phases 5-12 already produce all 12 per-language asset types plus the
30-day calendar; Phase 13 is about the *product surface* around that -
the Marketing Kit page (`marketing-content.component`) is the actual
"one button, complete kit" experience: overview, real generation
status/progress (Phase 7), the asset grid, per-asset copy/download,
per-asset regenerate, and now per-asset share.

**Idempotency - don't regenerate unnecessarily.** Before this phase,
every "Market This Property" click re-ran every asset type
unconditionally, even ones already `Completed` from an earlier run - real
wasted time and AI-provider cost today, and a real wasted credit charge
once Phase 14 lands. `IPropertyMarketingContentService.GenerateAsync` now
takes a `forceRegenerate` flag (default `false`): for each per-language
asset, if it already exists and is `Completed`, generation is skipped
entirely (the asset is still returned in the response, just untouched).
A brand-new asset is `Queued` (its persisted default) at that point, so
this only ever skips a genuinely already-done one - it never causes a
property's first "Market This Property" click to skip anything.

The flag threads all the way through: `GenerateContentRequest`
(synchronous `/content/generate` endpoint) and `CreateMarketingJobRequest`
(`/marketing-jobs`, what "Market This Property" actually calls) both
accept it; `MarketingJob` persists it (`ForceRegenerate` column, migration
`AddMarketingJobForceRegenerate`) so the worker can read it back via
`MarketingJobExecutionContext` when it later dequeues and executes the
job. The Marketing Kit page's initial "Market This Property" click always
sends `false`; its separate "Regenerate all" action sends `true`.
Single-asset regeneration (`POST /content/{id}/regenerate`) is unaffected
- that endpoint's entire purpose is "redo this one asset now", so it
always forces regardless of this flag.

One real subtlety surfaced while testing this: the Mock AI provider is
deterministic, so force-regenerating a text asset (e.g. `Description`)
with the exact same property facts produces byte-identical text. EF
Core's change tracker compares the new value against its own snapshot and
correctly declines to write an `UPDATE` when nothing actually changed -
so `UpdatedAt` doesn't always advance on a forced text-asset regeneration,
even though the AI was genuinely called again (a fresh `AiGeneration`
audit row is still written either way). This is correct database
behavior, not a bug, but it makes `UpdatedAt` an unreliable "did this
actually re-run" signal in tests. The render-based assets (Poster,
CarouselImages, Brochure, ReelVideo) don't have this ambiguity -
`IFileStorageService.SaveAsync` always names the stored file after a
fresh GUID, so `FileUrl` reliably differs after a real re-render and
reliably stays identical when skipped. The Phase 13 tests
(`ContentControllerTests`, `MarketingJobsControllerTests`) assert on
`Poster.FileUrl` for exactly this reason.

**Share.** There's no WhatsApp/Instagram *API* integration behind this -
building one would need those platforms' own app review/approval, out of
V1 scope and honestly not attempted. Instead, `share()` on the Marketing
Kit page uses the real browser Web Share API where it's available (most
mobile browsers): it hands the OS the asset's real file URL (or caption
text for a text asset), which opens the actual native share sheet - the
same one every installed app (WhatsApp, Instagram, email, ...) registers
into, so the agent picks where it actually goes. Where Web Share isn't
available (most desktop browsers), it falls back to copying that same
link/text to the clipboard - labeled "Link copied", never a claim that a
share happened, since nothing was actually sent anywhere.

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

## AI Provider Management (Phase 22)

An admin-only view (`/api/admin/ai/*`, gated by the same "PlatformAdmin"
policy as the rest of Phase 20's admin surface - see [ADMIN.md](ADMIN.md))
into which provider is actually running and how it's actually performing
- no new AI provider, no new generation capability, purely operational
visibility over the two providers described above.

- **`GET /admin/ai/status`** - reads the real, already-resolved
  `IAiContentService` (whichever DI picked at startup per the fallback
  logic above) and reports its `ProviderName`/`ModelName` directly, plus
  whether a Gemini API key is independently configured (so an admin can
  tell "Gemini is configured but Provider is still set to Mock" apart
  from "no key at all"). No duplicated decision logic - this can never
  drift from what's actually running because it reads the same resolved
  instance every request handles content generation with.
- **`GET /admin/ai/stats?days=30`** - real `GROUP BY` over the
  `AiGenerations` audit trail (see "Cost tracking" above), one row per
  distinct `(Provider, Model)` pair actually used in the window: total
  calls, success/failure counts, success rate, average duration, and
  total estimated cost. Cross-organization, same as every other admin
  aggregate.
- **`POST /admin/ai/test-connection`** - makes one real, minimal Gemini
  API call ("reply with exactly the word: OK") using its own dedicated
  `HttpClient`, registered unconditionally in `DependencyInjection.cs` so
  this works even when Mock is the currently-active provider (e.g. to
  verify a newly-added key before flipping `Ai:Provider` to `"Gemini"`).
  **Never fabricates success**: with no API key configured it returns a
  clear failure immediately without attempting a call at all
  (`durationMs: null`); a non-2xx response, an empty response body, or a
  network/timeout failure all return an honest `success: false` with an
  explanatory message. This is directly tested -
  `AiProviderManagementTests.TestConnection_WithNoGeminiKeyConfigured_HonestlyReportsFailure_NeverFakesSuccess`
  exercises the real endpoint in an environment with no Gemini
  credentials and asserts the failure is reported honestly, not masked.

Frontend: a "AI Providers" tab on the admin dashboard (`/admin`) shows
the live status badge, a "Test Gemini connection" button that displays
the real result text (success or failure, never a spinner that silently
resolves to a fake checkmark), and the 30-day stats table.

## Environment variables

| Variable | Purpose | Default |
|---|---|---|
| `AI_PROVIDER` (`Ai:Provider`) | `Mock` \| `Gemini` | `Mock` |
| `GEMINI_API_KEY` | Gemini API key. Absence ⇒ Mock is used regardless of `AI_PROVIDER`. | *(empty)* |

See `.env.example` for the full list including `Ai:Gemini:Model`,
`BaseUrl`, `TimeoutSeconds`, and `EstimatedCostPer1KTokens`.
