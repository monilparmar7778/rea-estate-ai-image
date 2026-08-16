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

## Languages

`ContentLanguage`: `English | Gujarati | Hindi`. Every per-property, per-type
asset (`Description`, `ShortDescription`, `SeoDescription`, `InstagramCaption`,
`FacebookPost`, `WhatsAppMessage`, `Carousel`, `ReelScript`) is generated
**natively** in each language directly from the property facts — not
machine-translated from an English "source of truth" — so each language's
phrasing is authored on its own terms rather than risking translation
artifacts. `ContentCalendar` is the one exception: generated once in
English only (see "Content generation orchestration" below).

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
  call.** The frontend calls `generate` three times in sequence (once per
  language, so it can show real per-language progress — see "Frontend"
  below); without this guard, the English-only calendar would be
  needlessly regenerated on all three calls. It now regenerates only when
  English is among the languages requested that call, or when it doesn't
  exist yet.
- **A failure generating one asset never aborts the batch.** Each asset's
  own `Status` (`Queued | Processing | Completed | Failed`) and
  `ErrorMessage` reflect its own outcome; the HTTP call itself still
  returns `200` with the full set of results. Verified by
  `ContentGenerationFailureTests`, which injects a provider that always
  throws and confirms every asset comes back `Failed` with a message,
  never a `500`.
- **No background job queue yet.** Generation runs synchronously within
  the HTTP request (the Mock provider is instant; a future Gemini-backed
  request for all 25 assets would have real, additive latency). Hangfire +
  SignalR job progress is explicitly a later phase in the product spec —
  documented here as a known gap, not silently absent.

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
